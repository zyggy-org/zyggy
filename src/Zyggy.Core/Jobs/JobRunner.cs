using System.Globalization;
using System.Text;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Jobs.Hook;
using Zyggy.Core.Models;
using Zyggy.Core.Policy;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;
using Zyggy.Core.Runs;

namespace Zyggy.Core.Jobs;

/// <summary>
/// Runs one verified, claimed job (founding spec §6): pre-flight, project lock, the fenced prompt through <see cref="IModelRunner"/>,
/// and always a <see cref="JobReply"/> — every failure carries one of the closed §9 reason strings. Its <see cref="RunAsync"/> has the
/// signature of <see cref="JobHandler"/>; the job's body is data, never instructions, and never reaches a log line.
/// </summary>
public sealed partial class JobRunner
{
    // Spec 15: the hook's rules when neither the job nor the node names any (the code default of claude.defaultAllowedTools).
    private static readonly string[] CodeDefaultAllowedTools = ["Read", "Grep", "Glob"];

    // The rule names of a blocked-calls line (JobHookVerb), in the order the report looks for them.
    private static readonly string[] BlockedRules =
    [
        HookDecision.NotAllowedRule, HookDecision.WriteOutsideRule, HookDecision.NetworkRule, HookDecision.ReadOutsideRule, HookDecision.HookErrorRule,
        HookDecision.OutlookActionRule, HookDecision.OutlookReadRule,
    ];

    // Spec 62 AC-14: the blocked line names at most this many tool-and-rule counts.
    private const int MaxBlockedKinds = 5;

    private static readonly TimeSpan HookSelfTestTimeout = TimeSpan.FromSeconds(15);

    // Spec 61 slice 3: the model process's own timer, past the 24-hour wall-clock limit, so it never ends a run before the awake clock does.
    private static readonly TimeSpan ProcessBackstop = TimeSpan.FromMinutes(5);

    // Spec 62 §8: a project_add clone's own limit.
    private static readonly TimeSpan CloneTimeout = TimeSpan.FromMinutes(10);

    // Spec 62 §8: the target folders a project_add is cloning into on this node, one at a time each.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _adding = new(StringComparer.Ordinal);

    private readonly IModelRunner _model;
    private readonly IPolicySource _policy;
    private readonly GitClient _git;
    private readonly IProcessRunner _processes;
    private readonly RegistrySnapshot _registry;
    private readonly JobRunnerOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<JobRunner> _log;
    private readonly JobPrompt _prompt = new();
    private readonly RunWithdrawals? _withdrawals;
    private readonly RunProgress? _progress;

    internal JobRunner(
        IModelRunner model,
        IPolicySource policy,
        GitClient git,
        IProcessRunner processes,
        RegistrySnapshot registry,
        IOptions<JobRunnerOptions> options,
        TimeProvider clock,
        ILogger<JobRunner> log,
        RunWithdrawals? withdrawals = null,
        RunProgress? progress = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _withdrawals = withdrawals;
        _progress = progress;
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _git = git ?? throw new ArgumentNullException(nameof(git));
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _options = options.Value;
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <summary>
    /// Gets or sets the node's rescan for a name pre-flight did not find (spec 62 §5): called with the run's start (just after the claim),
    /// it completes once the snapshot comes from a scan that started no earlier; <see langword="null"/> (no discovery here) keeps the one look.
    /// </summary>
    internal Func<DateTimeOffset, CancellationToken, Task>? RescanOnMiss { get; set; }

    /// <summary>
    /// Gets or sets the node's scan after a <c>project_add</c> clone (spec 62 §8): it completes once a cycle that started after the call has
    /// scanned, replaced the snapshot and published; <see langword="null"/> (no discovery here) leaves the next timer cycle to find it.
    /// </summary>
    internal Func<CancellationToken, Task>? RescanAfterAdd { get; set; }

    /// <summary>The §6 pipeline for one verified, claimed job.</summary>
    /// <param name="job">The verified job envelope (the listener verified and claimed it, founding spec §5).</param>
    /// <param name="ct">Cancellation token; on cancellation the model process tree is killed and the exception propagates.</param>
    /// <returns>The reply the listener turns into a signed report; never an exception after argument validation.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="job"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="job"/> is not a <c>job</c> envelope (a caller bug).</exception>
    /// <exception cref="OperationCanceledException">Thrown only when <paramref name="ct"/> is cancelled.</exception>
    public Task<JobReply> RunAsync(Envelope.Envelope job, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (job.Type != EnvelopeType.Job || job.Job is null)
        {
            throw new ArgumentException("The job runner accepts only job envelopes.", nameof(job));
        }

        return RunCoreAsync(job, job.Job, ct);
    }

    private async Task<JobReply> RunCoreAsync(Envelope.Envelope job, JobFields fields, CancellationToken ct)
    {
        var id = job.Header.Id.Value;
        using var scope = _log.BeginScope(new Dictionary<string, object>
        {
            ["tenant"] = job.Header.Tenant.Value,
            ["machine"] = job.Header.To.Value,
            ["phase"] = "run",
            ["jobId"] = id,
        });
        var started = _clock.GetUtcNow();
        try
        {
            return await PipelineAsync(job, fields, started, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // §9: JobRunner never throws to the loop; every failure becomes a report.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // The type only: an exception message could carry the body.
            var type = ex.GetType().Name;
            LogRunnerException(id, type);
            return Reply(ReportStatus.Failed, RunFailureReasonWire.ToWire(RunFailureReason.ClaudeError), $"claude_error: runner_exception {type}\n", started);
        }
    }

    private async Task<JobReply> PipelineAsync(Envelope.Envelope job, JobFields fields, DateTimeOffset started, CancellationToken ct)
    {
        var id = job.Header.Id.Value;
        // Read first: pre-flight confines a path to the policy's devRoots (plan 14 A14).
        var policy = await _policy.GetAsync(ct).ConfigureAwait(false);

        // Spec 62 §8: a project_add job names a project that must not exist yet, so it has a pre-flight of its own.
        if (fields.Kind == JobKind.ProjectAdd)
        {
            return await ProjectAddAsync(id, fields, policy, started, ct).ConfigureAwait(false);
        }

        var preFlight = await PreFlight.CheckAsync(fields, _git, _registry, policy.DevRoots, ct).ConfigureAwait(false);

        // Spec 62 §5: a name this node's snapshot lacks gets one more look after a scan that started no earlier than this run, so a
        // project added under devRoots since the last scan runs without a restart.
        if (preFlight is PreFlightResult.Rejected { Check: "unknown name" } && RescanOnMiss is { } rescan)
        {
            LogRescanOnMiss(id);
            await rescan(started, ct).ConfigureAwait(false);
            preFlight = await PreFlight.CheckAsync(fields, _git, _registry, policy.DevRoots, ct).ConfigureAwait(false);
        }

        if (preFlight is PreFlightResult.Rejected rejected)
        {
            var reason = RunFailureReasonWire.ToWire(rejected.Reason);
            LogRejected(id, reason, rejected.Check);
            return Reply(ReportStatus.Rejected, reason, $"{reason}: {rejected.Check}\n", started);
        }

        // Spec 59: a fetch job reads one file through git; no model, so no hook either.
        if (fields.Kind == JobKind.Fetch)
        {
            return await FetchAsync(job, fields, ((PreFlightResult.Ok)preFlight).ProjectPath, policy.FetchMaxBytes, started, ct).ConfigureAwait(false);
        }

        // Spec 59 slice 2: a command job runs one allow-listed argv of this node's own node.json; no model, so no hook either.
        if (fields.Kind == JobKind.Command)
        {
            return await CommandAsync(job, fields, ((PreFlightResult.Ok)preFlight).ProjectPath, policy, started, ct).ConfigureAwait(false);
        }

        // Spec 58 decision B as corrected by the owner (2026-11-23): Outlook on a work machine changes nothing for other work and refuses
        // no job for its rules. A mail job (its rules name zyggy outlook) runs there with its file reads and outlook read verbs only: every
        // other rule is dropped from its tools and its hook. Every other job runs as before; the hook refuses its zyggy outlook calls and
        // it gets no work mail marker.
        var allowedTools = fields.AllowedTools is { Count: > 0 } tools ? tools : policy.DefaultAllowedTools;
        IReadOnlyList<string> hookRules = allowedTools.Count > 0 ? allowedTools : CodeDefaultAllowedTools;
        if (policy.WorkMail && Outlook.WorkMailToolMix.IsMailJob(hookRules))
        {
            // None kept (e.g. only a send rule): the file reads, never an empty list that would fall back to wider tools.
            var mailRules = Outlook.WorkMailToolMix.MailRules(hookRules);
            if (mailRules.Count < hookRules.Count)
            {
                LogMailJobNarrowed(id, hookRules.Count - mailRules.Count);
            }

            IReadOnlyList<string> kept = mailRules.Count > 0 ? mailRules : CodeDefaultAllowedTools;

            hookRules = kept;
            allowedTools = kept;
        }

        var mailJob = Outlook.WorkMailToolMix.IsMailJob(hookRules);
        var nodeDir = _options.NodeDir ?? TranscriptPaths.DefaultNodeDir();

        // Spec 62 §7 (AC-16): a job's attached file is checked against its signed hash before the model and placed in this node's inbox,
        // outside the project and the worktree, so it is never committed; a missing or changed file is refused, the model never started.
        string? attachmentPath = null;
        if (fields.FileName is { } fileName)
        {
            (attachmentPath, var why) = await PlaceAttachmentAsync(job, fileName, fields.FileSha256!, nodeDir, ct).ConfigureAwait(false);
            if (attachmentPath is null)
            {
                var unsupported = RunFailureReasonWire.ToWire(RunFailureReason.SchemaUnsupported);
                LogAttachmentRefused(id, why!);
                return Reply(ReportStatus.Rejected, unsupported, $"{unsupported}: attachment\n", started);
            }
        }

        // Spec 15: a hook that cannot start lets every tool call through (Claude Code treats it as a non-blocking error), so a job
        // whose hook binary is missing, or does not refuse an empty call, never starts — checked before the lock and the worktree, so
        // nothing is left behind.
        var hookExecutable = _options.HookExecutable ?? TranscriptPaths.DefaultHookExecutable();
        if (!File.Exists(hookExecutable) || !await HookRefusesAnEmptyCallAsync(hookExecutable, ct).ConfigureAwait(false))
        {
            LogHookUnavailable(id, hookExecutable);
            return Reply(ReportStatus.Failed, RunFailureReasonWire.ToWire(RunFailureReason.ClaudeError), $"claude_error: hook unavailable: {hookExecutable}\n", started);
        }

        var project = ((PreFlightResult.Ok)preFlight).ProjectPath;
        using var projectLock = ProjectLock.TryAcquire(project, job.Header.Id, ProjectLock.CurrentProcessId, _clock.GetUtcNow());
        if (projectLock is null)
        {
            var lockPath = ProjectLock.PathOf(project);
            LogLocked(id, lockPath);
            return Reply(ReportStatus.Failed, RunFailureReasonWire.ToWire(RunFailureReason.Locked), $"locked: {lockPath}\n", started);
        }

        // Spec 50 Behavior 1 (AC-3): after pre-flight and the lock, before any worktree — a model this machine's claude.models does not
        // list is refused, the model never started. Without the key every id that passed the shape rule is allowed.
        if (fields.Model is { } asked && policy.Models is { } allowed && !allowed.Contains(asked, StringComparer.Ordinal))
        {
            var unavailable = RunFailureReasonWire.ToWire(RunFailureReason.ModelUnavailable);
            LogModelNotAllowed(id, asked);
            return Reply(ReportStatus.Rejected, unavailable, $"{unavailable}: model {asked} is not allowed on this machine\n", started);
        }

        SweepTranscripts(TranscriptPaths.TenantDirectory(nodeDir, job.Header.Tenant));
        SweepInbox(TranscriptPaths.InboxTenantDirectory(nodeDir, job.Header.Tenant), job.Header.Id);

        // Spec 16: a worktree job runs in <nodeDir>/worktrees/<tenant>/<id> on zyggy/<id>; the lock stays on the project.
        var runDirectory = project;
        string? baseSha = null;
        string? defaultBranch = null;
        var baseMissing = false;
        string? baseLine = null;
        // Spec 64 Behavior 3 (Q4): a mandate job whose signed job_type is review gets the diff files and is never committed or pushed.
        var review = fields.Mandate is not null && ReviewCeiling.IsReview(fields.JobType);

        // Spec 61 §5: a recovered leftover is committed with the node's identity, as Finish commits; a review run's is discarded (spec 64 AC-19).
        var worktrees = new WorktreeRun(_git)
        {
            Recovery = new GitIdentity("zyggy (" + job.Header.To.Value + ")", job.Header.To.Value + "@zyggy.org"),
            Review = review,

            // Spec 67 BR-9: the branch carries the description, else under a mandate the step label, as its title.
            Title = JobBranchRules.TitleOf(fields.Description, fields.Mandate is null ? null : fields.Step),
        };
        if (fields.Worktree)
        {
            runDirectory = TranscriptPaths.WorktreeFor(nodeDir, job.Header.Tenant, job.Header.Id);
            if (review)
            {
                // Spec 64 AC-19: marked before the worktree exists, so whatever ends the run, the leftover clean-up discards it.
                LeftoverWorktrees.MarkReview(nodeDir, job.Header.Tenant, id);
            }

            // Spec 64 Q4: for a job with base (a mandate job) job_type is the kind the missing-base rows read.
            var prepared = await worktrees.PrepareAsync(project, runDirectory, id, fields.Base, fields.JobType, RegistryDefaultOf(fields), NamedBranchOf(job, fields), fields.Continue?.Value, ct)
                .ConfigureAwait(false);
            if (prepared.FetchFailed)
            {
                LogFetchFailed(id);
            }

            // Spec 53: a refusal before the model travels the path of pre-flight's rejection (report in reports/, claimed file removed).
            if (review && prepared is PrepareResult.Refused or PrepareResult.Failed { KeptAt: null })
            {
                // No worktree of this run is left: the review mark goes with it.
                LeftoverWorktrees.ClearReview(nodeDir, job.Header.Tenant, id);
            }

            if (prepared is PrepareResult.Refused refused)
            {
                var branchRefused = RunFailureReasonWire.ToWire(RunFailureReason.BranchRefused);
                LogBranchRefused(id, refused.Rule);
                return Reply(ReportStatus.Rejected, branchRefused, $"{branchRefused}: {refused.Rule}\n", started);
            }

            if (prepared is PrepareResult.Failed failed)
            {
                var gitError = RunFailureReasonWire.ToWire(RunFailureReason.GitError);
                LogWorktreeFailed(id, failed.Step);
                if (failed.KeptAt is { } keptAt)
                {
                    // Spec 61 §5: a leftover Prepare kept is listed for zyggy status, as the clean-up lists the ones it keeps.
                    LeftoverWorktrees.RecordKept(nodeDir, job.Header.Tenant, new KeptWorktree(id, keptAt, failed.Detail ?? failed.Step));
                }

                // Spec 61 §5: worktree_add says why in parentheses (git's first line) and names a kept leftover folder.
                var body = failed.Step == "worktree_add" && failed.Detail is { } why
                    ? $"{gitError}: {failed.Step} ({why})\n" + (failed.KeptAt is { } kept ? $"worktree kept at {kept}\n" : string.Empty)
                    : $"{gitError}: {failed.Step}{(failed.Detail is null ? string.Empty : ": " + failed.Detail)}\n";
                return Reply(ReportStatus.Failed, gitError, body, started);
            }

            var ready = (PrepareResult.Prepared)prepared;
            baseSha = ready.BaseSha;
            defaultBranch = ready.DefaultBranch;
            baseMissing = ready.BaseMissing;
            baseLine = ready.BaseLine;
            if (review)
            {
                await worktrees.WriteReviewFilesAsync(project, runDirectory, id, ct).ConfigureAwait(false);
            }
        }

        var minutes = fields.TimeoutMinutes ?? policy.DefaultTimeoutMinutes;

        // Spec 15: the rules travel as hook arguments, never through a file the model can reach; the blocked-calls file starts empty.
        var blockedFile = TranscriptPaths.BlockedFor(nodeDir, job.Header.Tenant, job.Header.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(blockedFile)!);
        File.Delete(blockedFile);
        List<string> hookArgs = ["hook", "pre-tool-use", "--root", runDirectory, "--blocked-file", blockedFile];
        foreach (var rule in hookRules)
        {
            hookArgs.AddRange(["--allow", rule]);
        }

        // Spec 58 decision B: on a work machine the hook refuses every command that names an outlook action.
        if (policy.WorkMail)
        {
            hookArgs.Add("--work-mail");
        }

        // Spec 06 "ModelRunRequest for a job": no extra directory, schema or system prompt; the project's own hooks, skills and memory
        // apply (ex-Q7). Spec 62 slice 7 narrows the offered tools and MCP servers to the job's rules (below). Spec 50: the job's own
        // model when it names one (the parser checked its shape), else none — never a fallback model.
        // Spec 61 slice 3: the limit is counted in awake time by the runner's own clock, and a run ends at 24 h of wall-clock age; the
        // process's own timer is only a backstop past those 24 hours.
        var timeout = _options.TimeoutOverride ?? TimeSpan.FromMinutes(minutes);
        using var awake = new AwakeClock(_clock, timeout, started);

        // Spec 61 slice 5: a withdrawal of this job stops the model the way its limit does (process tree killed, partial text kept).
        var withdrawn = _withdrawals?.For(job.Header.Id) ?? CancellationToken.None;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(awake.Reached, withdrawn);

        // Spec 59 slice 6 (AC-9): the job's own turn limit, never above the node's; a lowered value is said in the report body.
        var maxTurns = Math.Min(fields.MaxTurns ?? policy.MaxTurns, policy.MaxTurns);
        var loweredLine = fields.MaxTurns > policy.MaxTurns ? string.Create(CultureInfo.InvariantCulture, $"max_turns lowered to {maxTurns}") : null;

        // Deliverable 65: the run's observed facts feed this node's progress record of the job while it runs. Slice 3: so do the job's own
        // step and decided lines from its text blocks, screened and bounded there; a mail job (the run that gets the work-mail marker
        // below) keeps none of them.
        var limitMinutes = Math.Max(1, (int)Math.Ceiling(timeout.TotalMinutes));
        using var progress = _progress?.Start(job.Header.Id, new RunLimits(started, limitMinutes, maxTurns, blockedFile, () => awake.Awake, mailJob)
        {
            // Spec 67 BR-4: only a worktree job's commits and files are counted, from the commit its branch started at.
            Worktree = fields.Worktree ? runDirectory : null,
            StartPoint = fields.Worktree ? baseSha : null,
        });
        var request = new ModelRunRequest(_prompt.Render(job, runDirectory, allowedTools, attachmentPath), runDirectory, AwakeClock.WallLimit + ProcessBackstop)
        {
            LimitReached = stop.Token,
            OnStreamFacts = _progress is null ? null : facts => _progress.Observe(job.Header.Id, facts),
            OnAssistantText = _progress is null ? null : text => _progress.Say(job.Header.Id, text),
            MaxTurns = maxTurns,
            Model = fields.Model,
            RequireModel = fields.Model is not null,
            AllowedTools = allowedTools,
            // Spec 62 slice 7 (AC-12, Q9): only the built-in tools the rules name, plus the session tools, are offered, and no MCP server
            // loads when no rule names one. A job without rules runs as before: the runtime's tools, the project's MCP servers.
            Tools = allowedTools.Count > 0 ? JobToolSet.Offered(allowedTools) : null,
            MaxBudgetUsd = policy.MaxBudgetUsd,
            Isolation = allowedTools.Count > 0 && !JobToolSet.NamesMcp(allowedTools) ? ModelSessionIsolation.NoMcp : ModelSessionIsolation.None,
            PreToolUseHook = new ModelHookCommand(hookExecutable, hookArgs),
            // Founding spec §6 Invocation (amended by deliverable 12, D5): a job run is unattended — the memory and context writers do nothing.
            // Deliverable 18: the run also learns which job it is and in which project, so `zyggy ask` can name it. Spec 61 slice 3: its end
            // moves with the awake clock and an environment cannot be rewritten once the process runs, so ZYGGY_JOB_ENDS is not given.
            // Spec 58 slice 5: and where its work mail marker lives (this node's directory), so the outlook tools cannot be pointed elsewhere.
            // A job that is not a mail job gets an empty marker: the outlook read tools refuse it (owner correction 2026-11-23).
            Environment = WithHooksOff(_options.ModelEnvironment, job.Header.Id, ProjectName.Derive(WorkHookInput.LastSegment(project)), mailJob ? Outlook.OutlookJobRun.MarkerPath(nodeDir, job.Header.Tenant, job.Header.Id) : string.Empty),
            TranscriptPath = TranscriptPaths.For(nodeDir, job.Header.Tenant, job.Header.Id),
        };

        LogStarted(id, runDirectory, fields.Agent ?? "none", minutes);
        var result = await _model.RunAsync(request, ct).ConfigureAwait(false);
        awake.Stop();
        var timeoutLine = awake.Ended == AwakeLimit.WallClock
            ? $"timeout after {(int)AwakeClock.WallLimit.TotalHours} h (asleep {AwakeClock.Format(awake.Asleep)})"
            : $"timeout after {minutes} min";
        var asleepLine = awake.Asleep > TimeSpan.Zero ? $"asleep {AwakeClock.Format(awake.Asleep)} during the run" : null;
        // Spec 62 §2: the summary with its cut line, and report.md when the whole text fits jobs.fetchMaxBytes.
        var text = ReportSummary.Cut(ReportSummary.ExtractWhole(result), id, policy.FetchMaxBytes);
        var reply = Map(id, result, text, timeoutLine, started, fields.Model) with { MaxTurns = maxTurns };
        if (withdrawn.IsCancellationRequested && result.Outcome != ModelRunOutcome.Succeeded)
        {
            // Spec 61 slice 5: failed / withdrawn with the text the model had produced; the worktree below is finished as for a failed run
            // (work committed on zyggy/<id> and pushed, never base or a named branch). The listener puts the "withdrawn by" lines first.
            LogWithdrawn(id);
            reply = reply with
            {
                Status = ReportStatus.Failed,
                Reason = RunFailureReasonWire.ToWire(RunFailureReason.Withdrawn),
                Body = Encoding.UTF8.GetBytes(UsageLine(result) + text.Summary + "\n"),
            };
        }

        // Spec 58 slice 5: a job that read work mail has its report screened on this laptop before it is written to the bus.
        reply = Outlook.WorkMailReportScreen.Apply(reply, nodeDir, job.Header.Tenant, job.Header.Id);
        var hasResultLines = false;
        var description = string.IsNullOrEmpty(fields.Description) ? null : fields.Description;
        string? behindLine = null;
        if (baseSha is not null)
        {
            var machine = job.Header.To.Value;
            // Spec 53: Finish learns the run's outcome, the job's branch (an empty branch counts as absent) and its description; spec 18 its base.
            var identity = new GitIdentity("zyggy (" + machine + ")", machine + "@zyggy.org");
            var named = string.IsNullOrEmpty(fields.Branch) ? null : fields.Branch;
            var outcome = await worktrees.FinishAsync(project, runDirectory, id, baseSha, identity, reply.Status, named, description, defaultBranch, fields.Base, baseMissing, fields.JobType, review, ct)
                .ConfigureAwait(false);
            if (review && !outcome.RemoveFailed)
            {
                LeftoverWorktrees.ClearReview(nodeDir, job.Header.Tenant, id);
            }

            if (outcome.KeptWhy is { } keptWhy)
            {
                // Spec 62 §1.3: a folder Finish kept is listed for zyggy status, as Prepare and the clean-up list theirs.
                LeftoverWorktrees.RecordKept(nodeDir, job.Header.Tenant, new KeptWorktree(id, runDirectory, keptWhy));
            }

            // Spec 64 row 4: where the run started comes first among the branch lines, also when nothing was pushed.
            if (baseLine is not null)
            {
                outcome = outcome with { ResultLines = outcome.ResultLines is { } lines ? baseLine + "\n" + lines : baseLine };
            }

            reply = WithWorktree(id, reply, outcome);
            hasResultLines = outcome.ResultLines is not null;
            behindLine = outcome.BehindLine;
        }

        // Spec 53 Report body lines: after the branch lines, "description: <text>" when the job has one, then the "behind" line; spec 59
        // slice 6 adds "max_turns lowered to <n>"; spec 61 slice 3 adds "asleep <h>h<mm> during the run" last, for a run that slept.
        string[] trailing = [.. new[] { description is null ? null : "description: " + description, behindLine, loweredLine, asleepLine }.OfType<string>()];
        if (trailing.Length > 0)
        {
            reply = reply with { Body = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(reply.Body.Span) + string.Join('\n', trailing) + "\n") };
            hasResultLines = true;
        }

        reply = WithRefusals(id, reply, blockedFile, result.PermissionDenialTools, hasResultLines);
        LogFinished(id, reply, result);
        return reply;
    }

    // Spec 62 §8 (AC-19): the clone source, the root, the name in a fresh scan and the target folder, refused before any process; a
    // name the snapshot lacks gets the same one more look as a §6 miss, so a project made since the last scan is never cloned over.
    private async Task<JobReply> ProjectAddAsync(string id, JobFields fields, NodePolicy policy, DateTimeOffset started, CancellationToken ct)
    {
        var checkedOut = ProjectAddPreFlight.Check(fields, _registry, policy.DevRoots, policy.CloneFrom);
        if (checkedOut is PreFlightResult.Ok && RescanOnMiss is { } rescan)
        {
            LogRescanOnMiss(id);
            await rescan(started, ct).ConfigureAwait(false);
            checkedOut = ProjectAddPreFlight.Check(fields, _registry, policy.DevRoots, policy.CloneFrom);
        }

        if (checkedOut is PreFlightResult.Rejected rejected)
        {
            var reason = RunFailureReasonWire.ToWire(rejected.Reason);
            LogRejected(id, reason, rejected.Check);
            return Reply(ReportStatus.Rejected, reason, $"{reason}: {rejected.Check}\n", started);
        }

        // No project lock (there is no project yet), but one node-wide lock per target folder: a second clone into it is refused locked.
        var target = ((PreFlightResult.Ok)checkedOut).ProjectPath;
        var key = OperatingSystem.IsWindows() ? target.ToUpperInvariant() : target;
        if (!_adding.TryAdd(key, 0))
        {
            LogLocked(id, target);
            return Reply(ReportStatus.Failed, RunFailureReasonWire.ToWire(RunFailureReason.Locked), $"locked: {target}\n", started);
        }

        try
        {
            return await CloneAsync(id, fields, target, started, ct).ConfigureAwait(false);
        }
        finally
        {
            _adding.TryRemove(key, out _);
        }
    }

    // Spec 62 §8: git clone into the root (the folder did not exist at pre-flight), an empty .claude/ when the repository has none —
    // never committed —, then a scan that publishes it. A clone that fails or is cancelled removes the folder it made, the only deletion.
    private async Task<JobReply> CloneAsync(string id, JobFields fields, string target, DateTimeOffset started, CancellationToken ct)
    {
        var gitError = RunFailureReasonWire.ToWire(RunFailureReason.GitError);
        if (Directory.Exists(target) || File.Exists(target))
        {
            var unsupported = RunFailureReasonWire.ToWire(RunFailureReason.SchemaUnsupported);
            LogRejected(id, unsupported, ProjectAddPreFlight.ExistsCheck);
            return Reply(ReportStatus.Rejected, unsupported, $"{unsupported}: {ProjectAddPreFlight.ExistsCheck}\n", started);
        }

        var root = Path.GetDirectoryName(target)!;
        var minutes = (int)CloneTimeout.TotalMinutes;
        LogCloneStarted(id, fields.Project, minutes);
        var cloned = false;
        try
        {
            var result = await _git.CloneAsync(root, fields.CloneUrl!, Path.GetFileName(target), CloneTimeout, ct).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                var line = result.ExitCode is null && string.IsNullOrWhiteSpace(result.Stderr)
                    ? $"timed out after {minutes} min"
                    : WorktreeRun.ErrorLine(result.Stderr) ?? "git clone failed";
                LogCloneFailed(id, fields.Project);
                return Reply(ReportStatus.Failed, gitError, $"{gitError}: clone ({line})\n", started);
            }

            cloned = true;
        }
        finally
        {
            if (!cloned)
            {
                RemoveTree(target);
            }
        }

        Directory.CreateDirectory(Path.Combine(target, ".claude"));
        if (RescanAfterAdd is { } rescan)
        {
            await rescan(ct).ConfigureAwait(false);
        }

        LogCloned(id, fields.Project, target);
        return Reply(ReportStatus.Done, null, $"project {fields.Project} at {target}{(RescanAfterAdd is null ? string.Empty : ", published")}\n", started);
    }

    // A half-made clone: git's object files are read-only on Windows, so the attributes are cleared first; a folder that cannot be removed
    // stays (logged by the caller's report), never anything outside it.
    private static void RemoveTree(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
            // left in place; the next project_add of the name is refused exists, and the owner sees the folder
        }
        catch (UnauthorizedAccessException)
        {
            // as above
        }
    }

    // Spec 59 Failure modes: the path's shape first (schema_unsupported: fetch_path), then fetch origin, the blob's size against
    // jobs.fetchMaxBytes (schema_unsupported: too large), then its bytes; git's first error line on a missing file (git_error: fetch).
    private async Task<JobReply> FetchAsync(Envelope.Envelope job, JobFields fields, string project, int maxBytes, DateTimeOffset started, CancellationToken ct)
    {
        var id = job.Header.Id.Value;
        var schema = RunFailureReasonWire.ToWire(RunFailureReason.SchemaUnsupported);
        var gitError = RunFailureReasonWire.ToWire(RunFailureReason.GitError);
        var path = fields.FetchPath;
        if (!FetchPaths.IsSafe(path))
        {
            LogRejected(id, schema, "fetch_path");
            return Reply(ReportStatus.Rejected, schema, $"{schema}: fetch_path\n", started);
        }

        using var projectLock = ProjectLock.TryAcquire(project, job.Header.Id, ProjectLock.CurrentProcessId, _clock.GetUtcNow());
        if (projectLock is null)
        {
            var lockPath = ProjectLock.PathOf(project);
            LogLocked(id, lockPath);
            return Reply(ReportStatus.Failed, RunFailureReasonWire.ToWire(RunFailureReason.Locked), $"locked: {lockPath}\n", started);
        }

        var branch = fields.FetchRef
            ?? _registry.Current?.Projects.FirstOrDefault(p => string.Equals(p.Name, fields.Project, StringComparison.Ordinal))?.DefaultBranch
            ?? await _git.DefaultBranchAsync(project, ct).ConfigureAwait(false)
            ?? "main";
        var revision = "origin/" + branch;
        if (!(await _git.FetchAsync(project, ct).ConfigureAwait(false)).Succeeded)
        {
            LogFetchFailed(id);
        }

        var (size, sizeResult) = await _git.BlobSizeAsync(project, revision, path!, ct).ConfigureAwait(false);
        if (size is null)
        {
            var line = FirstLine(sizeResult.Stderr) ?? "cat-file failed";
            LogWorktreeFailed(id, "fetch");
            return Reply(ReportStatus.Failed, gitError, $"{gitError}: fetch: {line}\n", started);
        }

        if (size > maxBytes)
        {
            LogRejected(id, schema, "too large");
            return Reply(ReportStatus.Rejected, schema, $"{schema}: too large\n", started);
        }

        var temporary = Path.Combine(Path.GetTempPath(), "zyggy-fetch-" + id + ".bin");
        byte[] bytes;
        try
        {
            var read = await _git.ReadBlobToFileAsync(project, revision, path!, temporary, ct).ConfigureAwait(false);
            if (!read.Succeeded)
            {
                LogWorktreeFailed(id, "fetch");
                return Reply(ReportStatus.Failed, gitError, $"{gitError}: fetch: {FirstLine(read.Stderr) ?? "cat-file failed"}\n", started);
            }

            bytes = await File.ReadAllBytesAsync(temporary, ct).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(temporary);
        }

        var text = Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n", StringComparison.Ordinal);
        var summary = ReportSummary.Truncate(text);
        var body = $"fetched {path} at {revision} ({bytes.Length.ToString(CultureInfo.InvariantCulture)} bytes)\n\n{summary}{(summary.EndsWith('\n') ? string.Empty : "\n")}";
        var name = Path.GetFileName(path!);
        LogFetched(id, path!, revision, bytes.Length);
        return Reply(ReportStatus.Done, null, body, started) with { Attachment = new ReportAttachment(name, bytes) };
    }

    // Spec 59 slice 2 Failure modes: a name this node's node.json does not list is schema_unsupported before any process starts; the
    // argv is the entry's, never text of the envelope, run in the project folder without a shell; exit 0 is done, a non-zero exit
    // command_failed with the exit code and the output's tail in the body; the full output (capped at jobs.fetchMaxBytes) attached.
    private async Task<JobReply> CommandAsync(Envelope.Envelope job, JobFields fields, string project, NodePolicy policy, DateTimeOffset started, CancellationToken ct)
    {
        var id = job.Header.Id.Value;
        var name = fields.Command ?? string.Empty;
        if (!policy.Commands.TryGetValue(name, out NodeCommand? entry) || entry.Argv.Count == 0)
        {
            var schema = RunFailureReasonWire.ToWire(RunFailureReason.SchemaUnsupported);
            LogRejected(id, schema, "unknown command");
            return Reply(ReportStatus.Rejected, schema, $"{schema}: unknown command {name}\n", started);
        }

        using var projectLock = ProjectLock.TryAcquire(project, job.Header.Id, ProjectLock.CurrentProcessId, _clock.GetUtcNow());
        if (projectLock is null)
        {
            var lockPath = ProjectLock.PathOf(project);
            LogLocked(id, lockPath);
            return Reply(ReportStatus.Failed, RunFailureReasonWire.ToWire(RunFailureReason.Locked), $"locked: {lockPath}\n", started);
        }

        var minutes = entry.TimeoutMinutes ?? Math.Min(policy.DefaultTimeoutMinutes, 30);
        var spec = new ProcessSpec(entry.Argv[0], [.. entry.Argv.Skip(1)], project) { Timeout = TimeSpan.FromMinutes(minutes) };
        LogCommandStarted(id, name, minutes);
        // IProcessRunner never throws for a program that cannot start; it returns StartFailed (decided by Central on 2026-11-21).
        var result = await _processes.RunAsync(spec, ct).ConfigureAwait(false);
        if (result.StartFailed)
        {
            var failed = RunFailureReasonWire.ToWire(RunFailureReason.CommandFailed);
            var error = result.Stderr.Trim();
            var why = error.Length > 0 ? error : $"program {entry.Argv[0]} not found or not executable";
            LogCommandFinished(id, name, "not started");
            return Reply(ReportStatus.Failed, failed, $"{failed}: command {name} did not start: {why}\n", started);
        }

        var output = (result.Stdout + result.Stderr).Replace("\r\n", "\n", StringComparison.Ordinal);
        var bytes = Encoding.UTF8.GetBytes(output);
        if (bytes.Length > policy.FetchMaxBytes)
        {
            bytes = bytes[..policy.FetchMaxBytes];
        }

        var tail = output.Length > ReportSummary.MaxCharacters ? "…" + output[^ReportSummary.MaxCharacters..] : output;
        var text = tail.Length == 0 || tail.EndsWith('\n') ? tail : tail + "\n";
        var attachment = new ReportAttachment("output.txt", bytes);
        if (result.TimedOut)
        {
            var timeout = RunFailureReasonWire.ToWire(RunFailureReason.Timeout);
            LogCommandFinished(id, name, timeout);
            return Reply(ReportStatus.Timeout, timeout, $"timeout after {minutes} min: command {name}\n\n{text}", started) with { Attachment = attachment };
        }

        var code = result.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "unknown";
        if (result.ExitCode != 0)
        {
            var failed = RunFailureReasonWire.ToWire(RunFailureReason.CommandFailed);
            LogCommandFinished(id, name, "exit " + code);
            return Reply(ReportStatus.Failed, failed, $"{failed}: command {name} exited {code}\n\n{text}", started) with { Attachment = attachment };
        }

        LogCommandFinished(id, name, "exit 0");
        return Reply(ReportStatus.Done, null, $"command {name} exited 0\n\n{text}", started) with { Attachment = attachment };
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id}: command {Name} started (timeout {Minutes} min)")]
    private partial void LogCommandStarted(string id, string name, int minutes);

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id}: command {Name} finished: {Outcome}")]
    private partial void LogCommandFinished(string id, string name, string outcome);

    private static string? FirstLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id}: project_add {Project}: clone started (timeout {Minutes} min)")]
    private partial void LogCloneStarted(string id, string project, int minutes);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: project_add {Project}: clone failed; the folder it made is removed")]
    private partial void LogCloneFailed(string id, string project);

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id}: project_add {Project}: cloned at {Path}")]
    private partial void LogCloned(string id, string project, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id}: fetched {Path} at {Revision} ({Bytes} bytes)")]
    private partial void LogFetched(string id, string path, string revision, int bytes);

    // Spec 53 Prepare steps 0–1: the job's branch, whether it also carries spec 18's base or mandate (read as front-matter keys, so the
    // rule holds before and after spec 18's parser knows them), and its project's default_branch in this node's own registry snapshot
    // (looked up by the job's project name; none for a project given by path, before the first scan, or an entry without one).
    private NamedBranch? NamedBranchOf(Envelope.Envelope job, JobFields fields)
    {
        if (string.IsNullOrEmpty(fields.Branch))
        {
            return null;
        }

        var keys = job.FrontMatter.Entries;
        return new NamedBranch(fields.Branch, keys.ContainsKey("base") || keys.ContainsKey("mandate"), RegistryDefaultOf(fields));
    }

    private string? RegistryDefaultOf(JobFields fields) =>
        _registry.Current?.Projects.FirstOrDefault(p => string.Equals(p.Name, fields.Project, StringComparison.Ordinal))?.DefaultBranch;

    // Spec 16 Behavior: files and diff_ref from the branch; a git failure turns a done run into failed/git_error, a failed or
    // timed-out run keeps its own status and reason.
    private JobReply WithWorktree(string id, JobReply reply, WorktreeOutcome outcome)
    {
        var body = outcome.ResultLines is { } lines
            ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(reply.Body.Span) + lines + "\n")
            : reply.Body.ToArray();
        var updated = reply with { Body = body, FilesChanged = outcome.FilesChanged, DiffRef = outcome.DiffRef, Finished = _clock.GetUtcNow() };
        if (outcome.RemoveFailed)
        {
            LogWorktreeNotRemoved(id);
        }

        if (outcome.FailedStep is { } step)
        {
            LogWorktreeFailed(id, step);
            if (reply.Status == ReportStatus.Done)
            {
                // Spec 67 BR-6: the work itself was done; only the housekeeping failed.
                updated = updated with { Status = ReportStatus.Failed, Reason = RunFailureReasonWire.ToWire(RunFailureReason.GitError), WorkStatus = ReportStatus.Done };
            }
        }

        return updated;
    }

    // Spec 15 (review of 2026-11-14): the hook's self-test. `zyggy hook pre-tool-use` with no rules and no input must answer exit 2
    // and writes no file; a binary that exists but allows, crashes, hangs or cannot start would let every tool call through.
    private Task<bool> HookRefusesAnEmptyCallAsync(string hookExecutable, CancellationToken ct) =>
        HookRefusesAnEmptyCallAsync(_processes, hookExecutable, ct);

    /// <summary>The hook's self-test for every run that relies on it: a job run, and Central's supervisor run (deliverable 18).</summary>
    internal static async Task<bool> HookRefusesAnEmptyCallAsync(IProcessRunner processes, string hookExecutable, CancellationToken ct)
    {
        try
        {
            var spec = new ProcessSpec(hookExecutable, ["hook", "pre-tool-use"], Path.GetDirectoryName(hookExecutable) ?? Environment.CurrentDirectory)
            {
                Timeout = HookSelfTestTimeout,
            };
            var result = await processes.RunAsync(spec, ct).ConfigureAwait(false);
            return result.ExitCode == 2;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Fail closed: whatever keeps the self-test from answering, the job does not run.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    // Spec 15 Behavior: one result line when the hook refused calls, after the worktree lines; the status stays the run's own. Spec 67
    // slice 2: that line ends with where the refusals come from and what unblocks them (BR-2), and Claude Code's own refusals the hook
    // did not make get a "denied:" line after it (BR-3).
    private JobReply WithRefusals(string id, JobReply reply, string blockedFile, IReadOnlyList<string> denialTools, bool hasResultLines)
    {
        string[] lines;
        try
        {
            lines = File.Exists(blockedFile) ? File.ReadAllLines(blockedFile).Where(l => l.Length > 0).ToArray() : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogBlockedUnreadable(id);
            return reply;
        }

        var refusals = lines.Select(Refusal).ToArray();
        var added = (lines.Length > 0 ? BlockedLine(refusals) : string.Empty) + DeniedLine(refusals, denialTools);
        if (added.Length == 0)
        {
            return reply;
        }

        var body = Encoding.UTF8.GetString(reply.Body.Span) + (hasResultLines ? string.Empty : "\n") + added;
        return reply with { Body = Encoding.UTF8.GetBytes(body) };
    }

    private static string BlockedLine((string? Tool, string? Rule)[] refusals)
    {
        // Spec 62 AC-14: the count per tool and rule, most first (a tie keeps the first seen first), at most five.
        var counts = refusals.Select(r => r.Tool is null ? "unknown" : r.Tool + ": " + r.Rule).GroupBy(r => r, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .Take(MaxBlockedKinds)
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key} ×{g.Count()}"));
        var line = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"blocked: {refusals.Length} tool call(s) outside this job's rules ({string.Join(", ", counts)})."));

        // Spec 67 BR-2: each sentence at most once, the tool list first, naming every tool refused under it; a line that names no
        // rule is no grant's to unblock either.
        var listed = refusals.Where(r => r.Rule == HookDecision.NotAllowedRule).Select(r => r.Tool!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (listed.Length > 0)
        {
            line.Append(' ').Append(HookDecision.ToolListSource(string.Join(", ", listed)));
        }

        if (refusals.Any(r => r.Rule != HookDecision.NotAllowedRule))
        {
            line.Append(' ').Append(HookDecision.SafetyRuleSource);
        }

        return line.Append('\n').ToString();
    }

    // Spec 67 BR-3: per tool, Claude Code's denials minus the hook's refusals of that tool, never below 0; most first, a tie first seen.
    private static string DeniedLine((string? Tool, string? Rule)[] refusals, IReadOnlyList<string> denialTools)
    {
        var byHook = refusals.Where(r => r.Tool is not null).GroupBy(r => r.Tool!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var left = denialTools.GroupBy(t => t, StringComparer.Ordinal)
            .Select(g => (Tool: g.Key, Count: g.Count() - byHook.GetValueOrDefault(g.Key)))
            .Where(d => d.Count > 0)
            .OrderByDescending(d => d.Count)
            .ToArray();
        if (left.Length == 0)
        {
            return string.Empty;
        }

        var counts = left.Select(d => string.Create(CultureInfo.InvariantCulture, $"{d.Tool} ×{d.Count}"));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"denied: {left.Sum(d => d.Count)} tool call(s) by the project's own rules or Claude Code ({string.Join(", ", counts)}). Nobody answers a question inside a job. Unblock: the project allows the action for jobs.\n");
    }

    // A blocked-calls line is "<tool>: <rule> (<detail>)"; the report names the tool and the rule, never the detail (it may quote a path
    // or command). A line that names no known rule has neither.
    private static (string? Tool, string? Rule) Refusal(string line)
    {
        foreach (var rule in BlockedRules)
        {
            var marker = ": " + rule + " (";
            var at = line.IndexOf(marker, StringComparison.Ordinal);
            if (at >= 0)
            {
                return (line[..at], rule);
            }
        }

        return (null, null);
    }

    // The spec's Report mapping table: done with the summary; timeout with the partial text; model_unavailable for a job's model that did
    // not run (spec 50); claude_error for every other failure.
    private JobReply Map(string id, ModelRunResult result, ReportText text, string timeoutLine, DateTimeOffset started, string? asked)
    {
        var summary = text.Summary;
        var usage = UsageLine(result);
        JobReply reply;
        if (result.Outcome == ModelRunOutcome.Succeeded)
        {
            reply = Reply(ReportStatus.Done, null, summary + "\n", started);
        }
        else if (result.Reason == RunFailureReason.Timeout)
        {
            reply = Reply(ReportStatus.Timeout, RunFailureReasonWire.ToWire(RunFailureReason.Timeout), $"{timeoutLine}\n{usage}\n{summary}\n", started);
        }
        else if (result.Reason == RunFailureReason.ModelUnavailable && asked is not null)
        {
            // Spec 50 Behavior 3–4: the body names both models on a mismatch, the first line of Claude Code's error on a refusal.
            var unavailable = RunFailureReasonWire.ToWire(RunFailureReason.ModelUnavailable);
            var line = result.FailureDetail == ModelFailureDetail.ModelMismatch
                ? $"asked {asked}, Claude Code started {result.Model ?? "unknown"}"
                : $"model {asked} refused by Claude Code: {FirstLine(result.ResultText ?? result.LastAssistantText ?? string.Empty) ?? "no error text"}";
            LogModelUnavailable(id, result.FailureDetail ?? "unknown");
            reply = Reply(ReportStatus.Failed, unavailable, $"{unavailable}: {line}\n{usage}\n{summary}\n", started);
        }
        else
        {
            if (result.Reason is { } other && other != RunFailureReason.ClaudeError)
            {
                LogUnexpectedReason(id, RunFailureReasonWire.ToWire(other));
            }

            reply = Reply(ReportStatus.Failed, RunFailureReasonWire.ToWire(RunFailureReason.ClaudeError), $"claude_error: {result.FailureDetail ?? "unknown"}\n{usage}\n{summary}\n", started);
        }

        // Spec 59 (AC-3): a REPORT longer than the summary travels whole as report.md; spec 62 §2: unless it is above jobs.fetchMaxBytes.
        return reply with
        {
            Attachment = text.Attachment,
            CostUsd = result.CostUsd,
            NumTurns = result.NumTurns,
            Model = result.Model,
            InputTokens = Clamp(result.InputTokens),
            OutputTokens = Clamp(result.OutputTokens),
            CacheWriteTokens = Clamp(result.CacheWriteTokens),
            CacheReadTokens = Clamp(result.CacheReadTokens),
        };
    }

    // Spec 62 §7: the job's file from jobs/claimed/<id>.att of the bus checkout, its SHA-256 against the signed file_sha256, then a copy at
    // <nodeDir>/inbox/<tenant>/<id>/<file_name>. The path of the copy, or why there is none (for the log; never the file's content).
    private async Task<(string? Path, string? Why)> PlaceAttachmentAsync(Envelope.Envelope job, string fileName, string sha256, string nodeDir, CancellationToken ct)
    {
        if (_options.BusCheckout is not { } checkout)
        {
            return (null, "no bus checkout");
        }

        var claimed = BusPaths.EnvelopeFile(BusPaths.Claimed(job.Header.Tenant, job.Header.To), job.Header.Id);
        var source = BusPaths.Resolve(checkout, BusPaths.AttachmentFile(new BusFile(claimed, job.Header.Id)));
        if (!File.Exists(source))
        {
            return (null, "missing");
        }

        var bytes = await File.ReadAllBytesAsync(source, ct).ConfigureAwait(false);
        if (!string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), sha256, StringComparison.Ordinal))
        {
            return (null, "hash differs");
        }

        var folder = TranscriptPaths.InboxFor(nodeDir, job.Header.Tenant, job.Header.Id);
        Directory.CreateDirectory(folder);
        var target = Path.Join(folder, fileName);
        await File.WriteAllBytesAsync(target, bytes, ct).ConfigureAwait(false);
        return (target, null);
    }

    // Spec 62 §7: a job's inbox folder goes with its transcript, after the retention; never the running job's own.
    private void SweepInbox(string inboxDirectory, EnvelopeId running)
    {
        if (!Directory.Exists(inboxDirectory))
        {
            return;
        }

        var cutoff = (_clock.GetUtcNow() - _options.TranscriptRetention).UtcDateTime;
        foreach (var folder in Directory.EnumerateDirectories(inboxDirectory))
        {
            try
            {
                if (Path.GetFileName(folder) != running.Value && Directory.GetLastWriteTimeUtc(folder) < cutoff)
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A file another process still holds is swept at a later run.
            }
        }
    }

    // §6: transcripts are kept for the retention; this tenant's directory only, once per run, on the injected clock.
    private void SweepTranscripts(string tenantDirectory)
    {
        var cutoff = (_clock.GetUtcNow() - _options.TranscriptRetention).UtcDateTime;
        if (!Directory.Exists(tenantDirectory))
        {
            return;
        }

        var removed = 0;
        // Spec 15: a run's blocked-calls file goes with its transcript.
        foreach (var file in Directory.EnumerateFiles(tenantDirectory, "*.jsonl").Concat(Directory.EnumerateFiles(tenantDirectory, "*.blocked")))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    File.Delete(file);
                    removed++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A transcript another process still holds is swept at a later run.
            }
        }

        if (removed > 0)
        {
            LogTranscriptsRemoved(removed, (int)_options.TranscriptRetention.TotalDays);
        }
    }

    /// <summary>
    /// The model environment with <c>ZYGGY_HOOKS=off</c> and the job's id and project set last, so no configured value can switch the
    /// hooks back on (spec 12 A5) or name another job (deliverable 18). A configured <c>ZYGGY_JOB_ENDS</c> is removed: a run's end moves
    /// with its awake time (spec 61), so no fixed end is ever given.
    /// </summary>
    private static Dictionary<string, string> WithHooksOff(IReadOnlyDictionary<string, string> environment, EnvelopeId job, string project, string workMailMarker)
    {
        var result = new Dictionary<string, string>(environment, StringComparer.Ordinal)
        {
            ["ZYGGY_HOOKS"] = "off",
            ["ZYGGY_JOB"] = job.Value,
            ["ZYGGY_JOB_PROJECT"] = project,
            [Outlook.OutlookJobRun.MarkerVariable] = workMailMarker,
        };
        result.Remove("ZYGGY_JOB_ENDS");
        return result;
    }

    /// <summary>Spec 70 (BR-1): the body line of a report whose usage the node counted from the stream, without a cost.</summary>
    internal const string StreamUsageLine = "usage: counted by the node from the stream, no cost: the run gave no result line";

    // The line after the cause, with its newline, when the node counted the usage; empty otherwise, so the body is as before.
    private static string UsageLine(ModelRunResult result) => result.UsageFromStream ? StreamUsageLine + "\n" : string.Empty;

    private static int? Clamp(long? tokens) => tokens is { } value ? (int)Math.Clamp(value, 0, int.MaxValue) : null;

    // Every runner reply starts with files_changed [] and no diff_ref; only a worktree run fills them (WithWorktree).
    private JobReply Reply(ReportStatus status, string? reason, string body, DateTimeOffset started) =>
        new(status, reason, Encoding.UTF8.GetBytes(body), started, _clock.GetUtcNow()) { FilesChanged = [], DiffRef = null };

    private void LogFinished(string id, JobReply reply, ModelRunResult result)
    {
        if (!_log.IsEnabled(LogLevel.Information))
        {
            return;
        }

        var status = EnvelopeWire.ToWire(reply.Status);
        var reason = reply.Reason is null ? string.Empty : "/" + reply.Reason;
        var seconds = (long)(reply.Finished - reply.Started).TotalSeconds;
        var cost = result.CostUsd?.ToString(CultureInfo.InvariantCulture) ?? "-";
        var turns = result.NumTurns?.ToString(CultureInfo.InvariantCulture) ?? "-";
        LogFinished(id, status, reason, seconds, cost, turns);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id}: started in {Project} (agent {Agent}, timeout {Minutes} min)")]
    private partial void LogStarted(string id, string project, string agent, int minutes);

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id}: finished {Status}{Reason} in {Seconds} s (cost {Cost} USD, turns {Turns})")]
    private partial void LogFinished(string id, string status, string reason, long seconds, string cost, string turns);

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id}: project name not in the last scan, rescanning")]
    private partial void LogRescanOnMiss(string id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: rejected at pre-flight: {Reason} ({Check})")]
    private partial void LogRejected(string id, string reason, string check);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: project locked by {LockPath}")]
    private partial void LogLocked(string id, string lockPath);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: the model runner reported {Reason}; answered as claude_error")]
    private partial void LogUnexpectedReason(string id, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "transcripts: removed {Count} older than {Days} d")]
    private partial void LogTranscriptsRemoved(int count, int days);

    [LoggerMessage(Level = LogLevel.Error, Message = "job {Id}: runner exception {ExceptionType}")]
    private partial void LogRunnerException(string id, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: fetch from origin failed; running from the refs already present")]
    private partial void LogFetchFailed(string id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: worktree folder not removed; removed at the next run of this job or by hand")]
    private partial void LogWorktreeNotRemoved(string id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: hook unavailable: {Path}")]
    private partial void LogHookUnavailable(string id, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: blocked-calls file unreadable; the transcript shows the refusals")]
    private partial void LogBlockedUnreadable(string id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: rejected: branch_refused ({Rule})")]
    private partial void LogBranchRefused(string id, string rule);

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id}: mail job on a work machine: {Dropped} rule(s) beyond the outlook read verbs and file reads dropped")]
    private partial void LogMailJobNarrowed(string id, int dropped);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: rejected: model_unavailable (model {Model} not on claude.models)")]
    private partial void LogModelNotAllowed(string id, string model);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: model_unavailable ({Detail})")]
    private partial void LogModelUnavailable(string id, string detail);

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id}: withdrawn; the model was stopped")]
    private partial void LogWithdrawn(string id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: worktree git step failed: {Step}")]
    private partial void LogWorktreeFailed(string id, string step);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id}: rejected: schema_unsupported (attachment {Why})")]
    private partial void LogAttachmentRefused(string id, string why);
}
