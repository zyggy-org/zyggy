using System.Collections.Concurrent;

using Zyggy.Core.Envelope;
using Zyggy.Core.Models;

namespace Zyggy.Core.Jobs;

/// <summary>What a run's progress record needs besides its stream: the start, the limits, the blocked-calls file and the awake time used.</summary>
/// <param name="Started">When the run started.</param>
/// <param name="LimitMinutes">The awake minutes the run may use.</param>
/// <param name="MaxTurns">The run's <c>--max-turns</c>.</param>
/// <param name="BlockedFile">The run's blocked-calls file, one line per refused call; <see langword="null"/> for none.</param>
/// <param name="Awake">The awake time the run has used so far.</param>
internal sealed record RunLimits(DateTimeOffset Started, int LimitMinutes, int MaxTurns, string? BlockedFile, Func<TimeSpan> Awake);

/// <summary>A progress record that is due for a live run: its job and the fields to publish.</summary>
internal sealed record DueRecord(EnvelopeId Job, ProgressFields Fields);

/// <summary>
/// The live runs' observed facts and the rate of their progress records (deliverable 65, BR-3). The job runner registers a model run with
/// <see cref="Start"/> and hands it the stream's facts through <see cref="Observe"/>; the node's pass asks <see cref="Due"/> which records to
/// publish and confirms each one written with <see cref="Published"/>. Nothing here reads model text, and nothing here can stop a run.
/// </summary>
/// <remarks>
/// A run's first record is due once it has a stream line. After that one is due when <c>progressMinutes</c> passed since the last record
/// and a fact moved (last activity, turns, the tool in flight or its start, the blocked count), or when 10 minutes passed whatever moved.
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
    private readonly ConcurrentDictionary<string, LiveRun> _runs = new(StringComparer.Ordinal);

    /// <summary>Creates the per-node state.</summary>
    /// <param name="clock">The clock of the rate.</param>
    /// <param name="enabled"><c>supervision.enabled</c>: <see langword="false"/> publishes nothing.</param>
    /// <param name="progressMinutes"><c>supervision.progressMinutes</c>, 1–10.</param>
    public RunProgress(TimeProvider clock, bool enabled = true, int progressMinutes = 2)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        ArgumentOutOfRangeException.ThrowIfLessThan(progressMinutes, 1);
        _enabled = enabled;
        _every = TimeSpan.FromMinutes(progressMinutes);
    }

    /// <summary>Registers a model run; disposing the handle forgets it (its record is no longer due).</summary>
    /// <param name="job">The job the run answers.</param>
    /// <param name="limits">The run's start, limits, blocked-calls file and awake time.</param>
    /// <returns>The handle that ends the registration.</returns>
    public IDisposable Start(EnvelopeId job, RunLimits limits)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(limits);
        _runs[job.Value] = new LiveRun(job, limits);
        return new Registration(this, job.Value);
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

    /// <summary>The records due now, one per live run at most, in no particular order.</summary>
    /// <returns>The due records; empty when supervision is disabled.</returns>
    public IReadOnlyList<DueRecord> Due()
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

            ProgressFields fields = Fields(run, facts, run.LastFields?.Seq + 1 ?? 1);
            if (run.LastFields is not { } last || run.LastAt is not { } at
                || now - at >= SilentEvery
                || (now - at >= _every && Moved(last, fields)))
            {
                due.Add(new DueRecord(run.Job, fields));
            }
        }

        return due;
    }

    /// <summary>Notes that the record <paramref name="fields"/> of <paramref name="job"/> was written; the rate counts from now.</summary>
    /// <param name="job">The job.</param>
    /// <param name="fields">The fields written.</param>
    public void Published(EnvelopeId job, ProgressFields fields)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (_runs.TryGetValue(job.Value, out LiveRun? run))
        {
            run.LastFields = fields;
            run.LastAt = _clock.GetUtcNow();
        }
    }

    // BR-3: the facts whose move makes a record due before the silent interval; elapsed minutes alone never do.
    private static bool Moved(ProgressFields last, ProgressFields now) =>
        last.LastActivity != now.LastActivity
        || last.Turns != now.Turns
        || !string.Equals(last.Tool, now.Tool, StringComparison.Ordinal)
        || last.ToolSince != now.ToolSince
        || last.Blocked != now.Blocked;

    private static ProgressFields Fields(LiveRun run, StreamFacts facts, int seq) =>
        new(
            seq,
            run.Limits.Started,
            (int)run.Limits.Awake().TotalMinutes,
            run.Limits.LimitMinutes,
            facts.Turns,
            run.Limits.MaxTurns,
            facts.LastActivity,
            Blocked(run.Limits.BlockedFile),
            Tool: facts.Tool,
            ToolSince: facts.ToolSince);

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

    private sealed class LiveRun(EnvelopeId job, RunLimits limits)
    {
        public EnvelopeId Job { get; } = job;

        public RunLimits Limits { get; } = limits;

        public StreamFacts? Facts { get; set; }

        public ProgressFields? LastFields { get; set; }

        public DateTimeOffset? LastAt { get; set; }
    }

    private sealed class Registration(RunProgress owner, string job) : IDisposable
    {
        public void Dispose() => owner._runs.TryRemove(job, out _);
    }
}
