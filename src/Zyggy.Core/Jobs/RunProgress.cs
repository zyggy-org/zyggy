using System.Collections.Concurrent;

using Zyggy.Core.Envelope;
using Zyggy.Core.Memory;
using Zyggy.Core.Models;

namespace Zyggy.Core.Jobs;

/// <summary>What a run's progress record needs besides its stream: the start, the limits, the blocked-calls file and the awake time used.</summary>
/// <param name="Started">When the run started.</param>
/// <param name="LimitMinutes">The awake minutes the run may use.</param>
/// <param name="MaxTurns">The run's <c>--max-turns</c>.</param>
/// <param name="BlockedFile">The run's blocked-calls file, one line per refused call; <see langword="null"/> for none.</param>
/// <param name="Awake">The awake time the run has used so far.</param>
/// <param name="MailJob">Whether the run is a mail job (it gets the work-mail marker): then none of its lines is kept (slice 3).</param>
internal sealed record RunLimits(DateTimeOffset Started, int LimitMinutes, int MaxTurns, string? BlockedFile, Func<TimeSpan> Awake, bool MailJob = false)
{
    /// <summary>Gets a worktree job's folder (spec 67 BR-4), whose commits and files are counted; <see langword="null"/> for another job.</summary>
    public string? Worktree { get; init; }

    /// <summary>Gets the commit the worktree job's branch started from; with <see cref="Worktree"/> or the counts are left out.</summary>
    public string? StartPoint { get; init; }
}

/// <summary>A progress record that is due for a live run: its job, the fields and the body (the job's kept lines, or empty) to publish.</summary>
internal sealed record DueRecord(EnvelopeId Job, ProgressFields Fields, string Body = "");

/// <summary>
/// The live runs' observed facts and the rate of their progress records (deliverable 65, BR-3). The job runner registers a model run with
/// <see cref="Start"/> and hands it the stream's facts through <see cref="Observe"/>; the node's pass asks <see cref="Due"/> which records to
/// publish and confirms each one written with <see cref="Published"/>. Nothing here reads model text, and nothing here can stop a run.
/// </summary>
/// <remarks>
/// A run's first record is due once it has a stream line. After that one is due when <c>progressMinutes</c> passed since the last record
/// and a fact moved (last activity, turns, the tool in flight or its start, the blocked count, the kept lines, the withheld count), or
/// when 10 minutes passed whatever moved.
/// A record that was not written stays due, so a failed publish is tried again at the next pass (BR-5). With supervision disabled nothing
/// is ever due.
/// </remarks>
internal sealed class RunProgress
{
    /// <summary>BR-3: a silent run's record goes out this long after the last one, so Central sees it is silent.</summary>
    internal static readonly TimeSpan SilentEvery = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _clock;
    private readonly bool _enabled;
    private readonly TimeSpan _every;
    private readonly Func<string, bool> _isSecret;
    private readonly Git.GitClient? _git;
    private readonly ConcurrentDictionary<string, LiveRun> _runs = new(StringComparer.Ordinal);

    /// <summary>Creates the per-node state.</summary>
    /// <param name="clock">The clock of the rate and of the lines' times.</param>
    /// <param name="enabled"><c>supervision.enabled</c>: <see langword="false"/> publishes nothing.</param>
    /// <param name="progressMinutes"><c>supervision.progressMinutes</c>, 1–10.</param>
    /// <param name="patterns">
    /// The node's secret patterns, which every line passes before it is kept (slice 3); <see langword="null"/> when the node has none
    /// loaded, and then no line is kept at all (fail closed): each counts as withheld.
    /// </param>
    /// <param name="git">Spec 67 BR-4: the git client that counts a worktree job's commits and files; <see langword="null"/> counts nothing.</param>
    public RunProgress(TimeProvider clock, bool enabled = true, int progressMinutes = 2, SecretPatterns? patterns = null, Git.GitClient? git = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _git = git;
        ArgumentOutOfRangeException.ThrowIfLessThan(progressMinutes, 1);
        _enabled = enabled;
        _every = TimeSpan.FromMinutes(progressMinutes);
        _isSecret = patterns is null ? _ => true : text => patterns.TryMatch(text, out _);
    }

    /// <summary>Registers a model run; disposing the handle forgets it (its record is no longer due).</summary>
    /// <param name="job">The job the run answers.</param>
    /// <param name="limits">The run's start, limits, blocked-calls file, awake time and whether it is a mail job.</param>
    /// <returns>The handle that ends the registration.</returns>
    public IDisposable Start(EnvelopeId job, RunLimits limits)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(limits);
        _runs[job.Value] = new LiveRun(job, limits, new ProgressLines(_isSecret, limits.MailJob));
        return new Registration(this, job.Value);
    }

    /// <summary>
    /// Takes one text block of an assistant event of a registered run (slice 3): its <c>ZYGGY-STEP:</c> and <c>ZYGGY-DECIDED:</c> lines are
    /// kept through <see cref="ProgressLines"/>, stamped with this clock's time. Never a tool result, a tool input or thinking.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="text">The text block.</param>
    public void Say(EnvelopeId job, string text)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(text);
        if (_runs.TryGetValue(job.Value, out LiveRun? run))
        {
            lock (run.Lines)
            {
                run.Lines.Accept(text, _clock.GetUtcNow());
            }
        }
    }

    /// <summary>Takes the stream's facts of a registered run as they change.</summary>
    /// <param name="job">The job.</param>
    /// <param name="facts">The facts so far.</param>
    public void Observe(EnvelopeId job, StreamFacts facts)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (_runs.TryGetValue(job.Value, out LiveRun? run))
        {
            run.Facts = facts;
        }
    }

    /// <summary>The jobs with a live model run on this node, registered or not yet observed; their records survive the prune of BR-2.</summary>
    /// <returns>The jobs' ids.</returns>
    public IReadOnlyCollection<EnvelopeId> Live() => [.. _runs.Values.Select(r => r.Job)];

    /// <summary>The records due now, one per live run at most, in no particular order; a worktree run's commits and files are not counted.</summary>
    /// <returns>The due records; empty when supervision is disabled.</returns>
    public IReadOnlyList<DueRecord> Due() => Collect(static _ => null);

    /// <summary>
    /// The records due now (spec 67 BR-4): first each live worktree run's commits and files are counted with git, taking no lock; a git
    /// failure leaves the two counts out of that record and delays nothing.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The due records; empty when supervision is disabled.</returns>
    public async Task<IReadOnlyList<DueRecord>> DueAsync(CancellationToken ct)
    {
        if (!_enabled)
        {
            return [];
        }

        var counts = new Dictionary<string, (int, int)?>(StringComparer.Ordinal);
        foreach (LiveRun run in _runs.Values)
        {
            if (run.Facts is not null && _git is not null && run.Limits is { Worktree: { } worktree, StartPoint: { } start })
            {
                counts[run.Job.Value] = await CountAsync(_git, worktree, start, ct).ConfigureAwait(false);
            }
        }

        return Collect(run => counts.GetValueOrDefault(run.Job.Value));
    }

    // Spec 67 BR-4: commits on the branch since its start point, and the files committed, changed or new (ignored ones left out), each
    // git call with --no-optional-locks so the job's own commit never meets a lock this count holds. Any failure gives no counts.
    internal static async Task<(int Commits, int Files)?> CountAsync(Git.GitClient git, string worktree, string start, CancellationToken ct)
    {
        try
        {
            Git.GitResult commits = await git.RunAsync(worktree, ["--no-optional-locks", "rev-list", "--count", start + "..HEAD"], null, ct).ConfigureAwait(false);
            Git.GitResult changed = await git.RunAsync(worktree, ["--no-optional-locks", "diff", "--name-only", "-z", "--no-renames", start], null, ct).ConfigureAwait(false);
            Git.GitResult added = await git.RunAsync(worktree, ["--no-optional-locks", "ls-files", "-z", "--others", "--exclude-standard"], null, ct).ConfigureAwait(false);
            if (!commits.Succeeded || !changed.Succeeded || !added.Succeeded
                || !int.TryParse(commits.Stdout.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int count))
            {
                return null;
            }

            int files = changed.Stdout.TrimEnd('\r', '\n').Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Concat(added.Stdout.TrimEnd('\r', '\n').Split('\0', StringSplitOptions.RemoveEmptyEntries))
                .Distinct(StringComparer.Ordinal)
                .Count();
            return (count, files);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private List<DueRecord> Collect(Func<LiveRun, (int Commits, int Files)?> counted)
    {
        if (!_enabled)
        {
            return [];
        }

        DateTimeOffset now = _clock.GetUtcNow();
        var due = new List<DueRecord>();
        foreach (LiveRun run in _runs.Values)
        {
            if (run.Facts is not { } facts)
            {
                continue;
            }

            int decidedTotal;
            int withheld;
            string body;
            (int Passed, int Failed)? tests;
            lock (run.Lines)
            {
                decidedTotal = run.Lines.DecidedTotal;
                withheld = run.Lines.Withheld;
                body = run.Lines.Body;
                tests = run.Lines.Tests;
            }

            (int Commits, int Files)? count = counted(run);
            ProgressFields fields = Fields(run, facts, run.LastFields?.Seq + 1 ?? 1, decidedTotal, withheld) with
            {
                Commits = count?.Commits,
                FilesTouched = count?.Files,
                TestsPassed = tests?.Passed,
                TestsFailed = tests?.Failed,
            };
            if (run.LastFields is not { } last || run.LastAt is not { } at
                || now - at >= SilentEvery
                || (now - at >= _every && (Moved(last, fields) || !string.Equals(run.LastBody, body, StringComparison.Ordinal))))
            {
                due.Add(new DueRecord(run.Job, fields, body));
            }
        }

        return due;
    }

    /// <summary>Notes that the record <paramref name="fields"/> of <paramref name="job"/> was written; the rate counts from now.</summary>
    /// <param name="job">The job.</param>
    /// <param name="fields">The fields written.</param>
    /// <param name="body">The body written: the job's kept lines, or empty.</param>
    public void Published(EnvelopeId job, ProgressFields fields, string body = "")
    {
        ArgumentNullException.ThrowIfNull(job);
        if (_runs.TryGetValue(job.Value, out LiveRun? run))
        {
            run.LastFields = fields;
            run.LastBody = body;
            run.LastAt = _clock.GetUtcNow();
        }
    }

    // BR-3: the facts whose move makes a record due before the silent interval (the kept lines are compared by the caller); elapsed
    // minutes alone never do.
    private static bool Moved(ProgressFields last, ProgressFields now) =>
        last.LastActivity != now.LastActivity
        || last.Turns != now.Turns
        || !string.Equals(last.Tool, now.Tool, StringComparison.Ordinal)
        || last.ToolSince != now.ToolSince
        || last.Blocked != now.Blocked
        || last.DecidedTotal != now.DecidedTotal
        || last.LinesWithheld != now.LinesWithheld
        || last.Commits != now.Commits
        || last.FilesTouched != now.FilesTouched
        || last.TestsPassed != now.TestsPassed
        || last.TestsFailed != now.TestsFailed;

    private static ProgressFields Fields(LiveRun run, StreamFacts facts, int seq, int decidedTotal, int withheld) =>
        new(
            seq,
            run.Limits.Started,
            (int)run.Limits.Awake().TotalMinutes,
            run.Limits.LimitMinutes,
            facts.Turns,
            run.Limits.MaxTurns,
            facts.LastActivity,
            Blocked(run.Limits.BlockedFile),
            decidedTotal,
            facts.Tool,
            facts.ToolSince,
            withheld > 0 ? withheld : null);

    // The job hook appends one line per refused call; a file that cannot be read counts what was last known as none.
    private static int Blocked(string? file)
    {
        try
        {
            return file is not null && File.Exists(file) ? File.ReadAllLines(file).Count(l => l.Length > 0) : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private sealed class LiveRun(EnvelopeId job, RunLimits limits, ProgressLines lines)
    {
        public EnvelopeId Job { get; } = job;

        public RunLimits Limits { get; } = limits;

        public ProgressLines Lines { get; } = lines;

        public StreamFacts? Facts { get; set; }

        public ProgressFields? LastFields { get; set; }

        public string LastBody { get; set; } = string.Empty;

        public DateTimeOffset? LastAt { get; set; }
    }

    private sealed class Registration(RunProgress owner, string job) : IDisposable
    {
        public void Dispose() => owner._runs.TryRemove(job, out _);
    }
}
