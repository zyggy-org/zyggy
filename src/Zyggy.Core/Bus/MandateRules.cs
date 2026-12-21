using Zyggy.Core.Envelope;
using Zyggy.Core.Runs;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Bus;

/// <summary>Where a mandate stands (deliverable 18, "The mandate"). When several apply, the first in this order is the state.</summary>
public enum MandateState
{
    /// <summary>No file with that id is in <c>mandates/</c> or <c>mandates/revoked/</c>.</summary>
    Absent,

    /// <summary>The file is there but does not verify as a mandate of Central under its own id.</summary>
    Unverified,

    /// <summary>The file is in <c>mandates/revoked/</c>.</summary>
    Revoked,

    /// <summary><c>expires</c> has passed.</summary>
    Expired,

    /// <summary>Its three newest reports since the last resume all have a status other than <c>done</c>.</summary>
    Paused,

    /// <summary>Its counted jobs have reached <c>max_jobs</c>.</summary>
    Exhausted,

    /// <summary>Jobs may be submitted and run under it.</summary>
    Active,
}

/// <summary>The limit of a mandate a submit or a job broke (deliverable 18): a closed list, each with its wire string (<see cref="MandateRules.ToWire"/>).</summary>
public enum MandateLimit
{
    /// <summary>The mandate does not exist.</summary>
    Absent,

    /// <summary>The mandate file does not verify, or is not from Central.</summary>
    Unverified,

    /// <summary>The mandate is revoked.</summary>
    Revoked,

    /// <summary>The mandate is expired.</summary>
    Expired,

    /// <summary>The mandate is paused after three reports in a row that are not <c>done</c>.</summary>
    Paused,

    /// <summary>The total of counted jobs has reached <c>max_jobs</c>.</summary>
    TotalCap,

    /// <summary>The job goes to another machine than the mandate names.</summary>
    Machine,

    /// <summary>The job names another project than the mandate.</summary>
    Project,

    /// <summary>A tool of the job is not an entry of the mandate's <c>allowed_tools</c>, or the job names no tools.</summary>
    Tool,

    /// <summary>The job's <c>base</c> is not one of the mandate's <c>branches</c>.</summary>
    Base,

    /// <summary>The jobs counted in the last 60 minutes have reached <c>max_jobs_per_hour</c>.</summary>
    HourlyCap,

    /// <summary>The jobs counted for that step have reached <c>max_jobs_per_step</c>.</summary>
    StepCap,

    /// <summary>The kind of job needs a grant the mandate does not carry.</summary>
    Grant,

    /// <summary>A session task under a mandate without <c>sessions: true</c>.</summary>
    Sessions,

    /// <summary>The newest report under the mandate is a usage limit less than 60 minutes old.</summary>
    UsageLimit,

    /// <summary>The target is a work machine and the job is not a session task.</summary>
    WorkMachine,

    /// <summary>The target's registry file does not list the capability <c>supervision</c>.</summary>
    Capability,

    /// <summary>The job has neither <c>worktree: true</c> nor <c>deliver: session</c>.</summary>
    Worktree,

    /// <summary>
    /// The job's <c>continue</c> names a job that did not run under this mandate and the same step (spec 59 slice 6 tightening,
    /// Central 2026-11-21): a mandate job continues only a branch of its own mandate's step.
    /// </summary>
    Continue,

    /// <summary>
    /// A job of the same mandate, step and kind is still open in <c>jobs/</c> or <c>jobs/claimed/</c> (spec 67, BR-8): a step has one
    /// driver, whoever submits.
    /// </summary>
    StepOpen,

    /// <summary>
    /// A kind that takes work to the default branch (<c>release</c>) while a provisional decision of the mandate waits for the owner
    /// (spec 67, BR-12).
    /// </summary>
    ProvisionalOpen,

    /// <summary>
    /// A <c>correct</c> job's <c>--ref</c> is not a <c>done</c> verify or review report of the mandate's step (spec 70, BR-4).
    /// </summary>
    Ref,
}

/// <summary>A job under a mandate that sits in a machine's <c>jobs/</c> or <c>jobs/claimed/</c>, or was reported.</summary>
/// <param name="Id">The job's id.</param>
/// <param name="Created">When it was created: its <c>created</c> while the file exists, the time in its id once only its report is left.</param>
/// <param name="Step">Its step.</param>
/// <param name="JobType">Its <c>job_type</c> (the kind's wire name), from the job file or copied on its report; <see langword="null"/> when it has none.</param>
/// <param name="ModelStarted">
/// <see langword="false"/> when its only trace is a report without <c>model</c> and <c>num_turns</c>: a failure before the model started.
/// </param>
/// <param name="Pushed"><see langword="true"/> when its report lists <c>files_changed</c>: the run pushed work (spec 64 final review).</param>
public sealed record MandateJobEntry(EnvelopeId Id, DateTimeOffset Created, string? Step, string? JobType = null, bool ModelStarted = true, bool Pushed = false);

/// <summary>A verified report that carries the mandate's id.</summary>
/// <param name="Id">The report's id.</param>
/// <param name="Job">The job it answers.</param>
/// <param name="Created">When it was written.</param>
/// <param name="Status">Its status.</param>
/// <param name="Reason">Its reason, when not <c>done</c>.</param>
/// <param name="Step">The step copied from its job.</param>
/// <param name="UsageLimit"><see langword="true"/> when it is a <c>failed</c> / <c>claude_error</c> report whose body starts with <c>claude_error: rate_limit</c>.</param>
/// <param name="ModelStarted">
/// <see langword="true"/> when the report carries <c>model</c> or <c>num_turns</c> (spec 59, Q5): the model ran. A report with neither
/// is a failure before the model started (a missing base, a refused branch, an unknown project) and does not count toward the pause.
/// </param>
/// <param name="JobType">The <c>job_type</c> copied from its job; <see langword="null"/> when it carries none.</param>
/// <param name="Pushed"><see langword="true"/> when it lists <c>files_changed</c>: the run pushed work (spec 64 final review).</param>
public sealed record MandateReportEntry(
    EnvelopeId Id, EnvelopeId Job, DateTimeOffset Created, ReportStatus Status, string? Reason, string? Step, bool UsageLimit, bool ModelStarted, string? JobType = null, bool Pushed = false)
{
    /// <summary>
    /// Gets a value indicating whether the report carries <c>work_status: done</c> (spec 67, BR-6): the work was done and only the
    /// housekeeping failed, so it does not count toward the pause.
    /// </summary>
    public bool WorkDone { get; init; }

    /// <summary>Gets the report's <c>cost_usd</c> (spec 70, BR-8); <see langword="null"/> when it carries none.</summary>
    public decimal? CostUsd { get; init; }

    /// <summary>Gets the report's <c>duration_seconds</c> (spec 70, BR-8); <see langword="null"/> when it carries none.</summary>
    public int? DurationSeconds { get; init; }
}

/// <summary>
/// Everything a bus checkout says about one mandate (deliverable 18): the file, the open jobs and the reports that carry its id, and
/// the owner's newest resume. Built by <see cref="BusInventory.MandateLedgerAsync"/>; the rules that read it are pure.
/// </summary>
/// <param name="Id">The mandate's id.</param>
/// <param name="Mandate">The mandate when its file verifies as a mandate of Central under that id; otherwise <see langword="null"/>.</param>
/// <param name="FilePresent"><see langword="true"/> when a file with that id is in <c>mandates/</c> or <c>mandates/revoked/</c>.</param>
/// <param name="Revoked"><see langword="true"/> when the file is in <c>mandates/revoked/</c>.</param>
/// <param name="OpenJobs">The verified jobs carrying the id in a <c>jobs/</c> or <c>jobs/claimed/</c> folder, oldest first.</param>
/// <param name="Reports">The verified reports carrying the id, live and archived, oldest first.</param>
/// <param name="Resumed">When the newest <c>resume</c> decision on the mandate was written; <see langword="null"/> when there is none.</param>
public sealed record MandateLedger(
    EnvelopeId Id,
    Envelope.Envelope? Mandate,
    bool FilePresent,
    bool Revoked,
    IReadOnlyList<MandateJobEntry> OpenJobs,
    IReadOnlyList<MandateReportEntry> Reports,
    DateTimeOffset? Resumed)
{
    private const int PauseAfter = 3;

    /// <summary>
    /// Gets the jobs that count (the one rule of both ends): a job in <c>jobs/</c> or <c>jobs/claimed/</c>, or a job with a report
    /// that is not <c>rejected</c>. Each job once, oldest first.
    /// </summary>
    public IReadOnlyList<MandateJobEntry> Counted { get; } =
    [
        .. OpenJobs
            .Concat(Reports.Where(r => r.Status != ReportStatus.Rejected).Select(r => new MandateJobEntry(r.Job, r.Job.Timestamp, r.Step, r.JobType, r.ModelStarted, r.Pushed)))
            .GroupBy(j => j.Id)
            .Select(g => g.First())
            .OrderBy(j => j.Id.Value, StringComparer.Ordinal),
    ];

    /// <summary>
    /// The counted jobs of <paramref name="step"/> that count toward <c>max_jobs_per_step</c> (spec 64, Behavior 4): every counted job
    /// of the step except a <c>brief</c> and a reported run whose model did not start (the pause's own predicate). <c>max_jobs</c> and
    /// the hourly cap still count both. A job without <c>job_type</c> counts, and so does a brief whose report lists
    /// <c>files_changed</c>: it pushed work, as a build does (spec 64 final review).
    /// </summary>
    /// <param name="step">The step label.</param>
    /// <returns>The jobs, oldest first.</returns>
    public IReadOnlyList<MandateJobEntry> CountedForStep(string? step) =>
    [
        .. Counted.Where(j => string.Equals(j.Step, step, StringComparison.Ordinal)
            && j.ModelStarted
            && !string.Equals(j.JobType, EnvelopeWire.ToWire(MandateJobKind.Merge), StringComparison.Ordinal) // spec 70, BR-9 (A4): only the total and hourly caps count a merge
            && (j.Pushed || !string.Equals(j.JobType, EnvelopeWire.ToWire(MandateJobKind.Brief), StringComparison.Ordinal))),
    ];

    /// <summary>
    /// Gets a value indicating whether the three newest reports of runs where the model started, since the last resume, all have a
    /// status other than <c>done</c>. A report without <c>model</c> and <c>num_turns</c> (spec 59, Q5) is a failure before the model
    /// started and does not count, nor does a <c>withdrawn</c> report (deliverable 61, Q4 (a)): the owner stopped that job, it did
    /// not fail.
    /// </summary>
    public bool Paused
    {
        get
        {
            if (PausedByRevert)
            {
                return true;
            }

            MandateReportEntry[] newest = [.. Reports.Where(r => r.ModelStarted && !IsWithdrawn(r) && !r.WorkDone && (Resumed is null || r.Created > Resumed)).OrderByDescending(r => r.Id.Value, StringComparer.Ordinal).Take(PauseAfter)];
            return newest.Length == PauseAfter && newest.All(r => r.Status != ReportStatus.Done);
        }
    }

    /// <summary>Gets the mandate's provisional decisions that the owner has neither accepted nor reverted (spec 67, BR-12), oldest first.</summary>
    public IReadOnlyList<DecisionRecord> OpenProvisional { get; init; } = [];

    /// <summary>Gets when the owner last reverted one of the mandate's provisional decisions; <see langword="null"/> when never.</summary>
    public DateTimeOffset? Reverted { get; init; }

    /// <summary>
    /// Gets the mandate's verified decisions of Central (spec 70, BR-7), oldest first by id: those whose <c>mandate</c> field names it,
    /// and those that reply to the mandate, one of its jobs or one of its reports.
    /// </summary>
    internal IReadOnlyList<DecisionRecord> Decisions { get; init; } = [];

    /// <summary>Spec 70, BR-10: the most extra jobs the owner's extensions may give one step in total.</summary>
    public const int MaxExtraJobsPerStep = 8;

    /// <summary>
    /// The extra jobs the owner gave <paramref name="step"/> (spec 70, BR-10): the sum of <c>step_jobs</c> of the mandate's verified
    /// decisions of Central (read through the one signature-and-sender check) of kind <c>next</c> that reply to the mandate (or a
    /// mandate it renews) and name the step; at most <see cref="MaxExtraJobsPerStep"/>.
    /// </summary>
    /// <param name="step">The step label.</param>
    /// <returns>The extra jobs, 0 to 8.</returns>
    public int ExtraJobs(string? step) => Math.Min(
        MaxExtraJobsPerStep,
        Decisions
            .Where(d => d.Fields is { Kind: DecisionKind.Next, StepJobs: { } } && string.Equals(d.Fields.Step, step, StringComparison.Ordinal) && (d.InReplyTo == Id || Chain.Contains(d.InReplyTo)))
            .Sum(d => d.Fields.StepJobs!.Value));

    /// <summary>
    /// The cap of <paramref name="step"/> on both ends: the mandate's <c>max_jobs_per_step</c> plus the owner's extra jobs (spec 70, BR-10).
    /// </summary>
    /// <param name="step">The step label.</param>
    /// <returns>The cap; 0 when the mandate does not verify.</returns>
    public int StepCapOf(string? step) => (Mandate?.Mandate?.MaxJobsPerStep ?? 0) + ExtraJobs(step);

    /// <summary>Gets the mandate's id and the ids of the mandates it renews (spec 67, BR-14).</summary>
    internal IReadOnlySet<EnvelopeId> Chain { get; init; } = new HashSet<EnvelopeId>();

    /// <summary>
    /// Gets a value indicating whether the owner reverted a provisional decision after the last resume (spec 67, BR-12, O13): the
    /// mandate is paused until his resume.
    /// </summary>
    public bool PausedByRevert => Reverted is { } reverted && (Resumed is null || reverted > Resumed);

    private static bool IsWithdrawn(MandateReportEntry report) =>
        string.Equals(report.Reason, RunFailureReasonWire.ToWire(RunFailureReason.Withdrawn), StringComparison.Ordinal);

    /// <summary>The mandate's state at <paramref name="now"/>.</summary>
    /// <param name="now">The instant to judge at.</param>
    /// <returns>The state; the first that applies in the order of <see cref="MandateState"/>.</returns>
    public MandateState StateAt(DateTimeOffset now) =>
        !FilePresent ? MandateState.Absent
        : Mandate?.Mandate is not { } fields ? MandateState.Unverified
        : Revoked ? MandateState.Revoked
        : now >= fields.Expires ? MandateState.Expired
        : Paused ? MandateState.Paused
        : Counted.Count >= fields.MaxJobs ? MandateState.Exhausted
        : MandateState.Active;
}

/// <summary>What Central is about to submit under a mandate (deliverable 18, "Enforced on Central").</summary>
/// <param name="To">The target machine.</param>
/// <param name="Project">The project on that machine.</param>
/// <param name="Kind">The kind of job.</param>
/// <param name="Step">The step label.</param>
/// <param name="Tools">The tools the job will carry.</param>
/// <param name="Base">The branch the job starts from, when it names one.</param>
/// <param name="Session"><see langword="true"/> for a task delivered into a live session.</param>
/// <param name="TargetIsWorkMachine"><see langword="true"/> when the target is listed in <c>supervision.workMachines</c>.</param>
/// <param name="TargetHasCapability"><see langword="true"/> when the target's registry file lists the capability <c>supervision</c>.</param>
/// <param name="Continue">The earlier job whose branch the run starts from (spec 59 slice 6), when the job names one.</param>
public sealed record MandateSubmit(
    MachineName To,
    string Project,
    MandateJobKind Kind,
    string Step,
    IReadOnlyList<string> Tools,
    string? Base = null,
    bool Session = false,
    bool TargetIsWorkMachine = false,
    bool TargetHasCapability = true,
    EnvelopeId? Continue = null);

/// <summary>The answer of a mandate check: allowed, or refused naming one limit.</summary>
/// <param name="Limit">The limit that refuses; <see langword="null"/> when allowed.</param>
/// <param name="Detail">One line saying what broke the limit; <see langword="null"/> when allowed.</param>
public sealed record MandateVerdict(MandateLimit? Limit, string? Detail)
{
    /// <summary>Gets the verdict of a request inside every limit.</summary>
    public static MandateVerdict Ok { get; } = new(null, null);

    /// <summary>Gets a value indicating whether the request is inside every limit.</summary>
    public bool Allowed => Limit is null;
}

/// <summary>
/// The one check both ends run on a mandate (deliverable 18): Central before it submits a job, a node before it runs one. Pure: it
/// reads a <see cref="MandateLedger"/> and the instant given, never the clock, git or the network.
/// </summary>
public static class MandateRules
{
    private static readonly TimeSpan Hour = TimeSpan.FromMinutes(60);

    private static readonly TimeSpan UsageLimitBackOff = TimeSpan.FromMinutes(60);

    /// <summary>Returns the wire string of a limit: what a refusal line names.</summary>
    /// <param name="limit">The member.</param>
    /// <returns>A snake_case token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for an undefined member.</exception>
    public static string ToWire(MandateLimit limit) => limit switch
    {
        MandateLimit.Absent => "absent",
        MandateLimit.Unverified => "unverified",
        MandateLimit.Revoked => "revoked",
        MandateLimit.Expired => "expired",
        MandateLimit.Paused => "paused",
        MandateLimit.TotalCap => "max_jobs",
        MandateLimit.Machine => "machine",
        MandateLimit.Project => "project",
        MandateLimit.Tool => "allowed_tools",
        MandateLimit.Base => "branches",
        MandateLimit.HourlyCap => "max_jobs_per_hour",
        MandateLimit.StepCap => "max_jobs_per_step",
        MandateLimit.Grant => "grants",
        MandateLimit.Sessions => "sessions",
        MandateLimit.UsageLimit => "usage_limit",
        MandateLimit.WorkMachine => "work_machine",
        MandateLimit.Capability => "capability",
        MandateLimit.Worktree => "worktree",
        MandateLimit.Continue => "continue",
        MandateLimit.StepOpen => "step_open",
        MandateLimit.ProvisionalOpen => "provisional_open",
        MandateLimit.Ref => "ref",
        _ => throw new ArgumentOutOfRangeException(nameof(limit)),
    };

    /// <summary>
    /// Spec 70, BR-4: whether <paramref name="reference"/> may be a <c>correct</c> job's <c>--ref</c> for <paramref name="step"/>: a
    /// <c>done</c> report of the mandate (in the ledger) of that step with <c>job_type</c> <c>verify</c> or <c>review</c>.
    /// </summary>
    /// <param name="ledger">The mandate's ledger.</param>
    /// <param name="step">The step of the correct job.</param>
    /// <param name="reference">The id given.</param>
    /// <param name="identity">What the id names on the bus when it is no report of the mandate; <see langword="null"/> when nothing has it.</param>
    /// <returns><see langword="null"/> when accepted; otherwise the refusal with limit <see cref="MandateLimit.Ref"/>.</returns>
    internal static MandateVerdict? CorrectRef(MandateLedger ledger, string step, EnvelopeId reference, (EnvelopeType Type, EnvelopeId? RepliesTo)? identity)
    {
        string id = reference.Value;
        if (ledger.Reports.FirstOrDefault(r => r.Id == reference) is { } report)
        {
            return !IsStepVerify(report, step) ? Refused(MandateLimit.Ref, id + " is not a verify or review report of step '" + step + "' of this mandate")
                : report.Status != ReportStatus.Done ? Refused(MandateLimit.Ref, id + " is not done")
                : null;
        }

        if (identity is not { } named)
        {
            return Refused(MandateLimit.Ref, "nothing on the bus has the id " + id);
        }

        if (named.Type == EnvelopeType.Report)
        {
            return Refused(MandateLimit.Ref, id + " is not a verify or review report of step '" + step + "' of this mandate");
        }

        MandateReportEntry? settled = named.RepliesTo is { } target
            ? ledger.Reports.FirstOrDefault(r => r.Id == target && IsStepVerify(r, step) && r.Status == ReportStatus.Done)
            : null;
        string word = named.Type.ToString().ToLowerInvariant();
        return Refused(MandateLimit.Ref, id + " is a " + word + ", not a report: give the verify report of step '" + step + "'" + (settled is null ? string.Empty : " (" + settled.Id.Value + ")"));
    }

    /// <summary>Spec 70, BR-7 (A6): how old a mandate's newest decision must be before it wakes a supervisor run. Fixed, no setting.</summary>
    internal static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Spec 70, BR-7: the newest decision of an <b>idle</b> mandate, the event of kind <c>decision</c>; <see langword="null"/> when the
    /// mandate is not idle. Idle: active, no open job, every report under it has a decision, its newest decision is an <c>accept</c>,
    /// <c>correct</c>, <c>next</c> or <c>resume</c> at least <see cref="IdleAfter"/> old, no job of the mandate created after it, and
    /// the bound (<see cref="DecidedTwiceWithoutJob"/>) not tripped. Pure: read from the bus, so a restart sees the same.
    /// </summary>
    internal static DecisionRecord? IdleDecision(MandateLedger ledger, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        if (ledger.StateAt(now) != MandateState.Active
            || ledger.OpenJobs.Count > 0
            || ledger.Decisions.Count == 0
            || ledger.Reports.Any(r => !ledger.Decisions.Any(d => d.InReplyTo == r.Id)))
        {
            return null;
        }

        DecisionRecord newest = ledger.Decisions[^1];
        return newest.Fields.Kind is DecisionKind.Accept or DecisionKind.Correct or DecisionKind.Next or DecisionKind.Resume
            && now - newest.Created >= IdleAfter
            && !JobCreatedAfter(ledger, newest.Created)
            && !DecidedTwiceWithoutJob(ledger)
            && StuckSteps(ledger, now).Count == 0 // spec 70, BR-9: a stuck step goes to the owner, BR-7 does not fire
                ? newest
                : null;
    }

    /// <summary>
    /// Spec 70, BR-7's bound: the two newest decisions of the mandate are both <c>by: run</c>, of kind <c>accept</c>, <c>correct</c> or
    /// <c>next</c>, and no job of the mandate was created after the older. A decision by a session, by the node or without a writer never counts.
    /// </summary>
    internal static bool DecidedTwiceWithoutJob(MandateLedger ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        return ledger.Decisions.Count >= 2
            && IsRunStep(ledger.Decisions[^2])
            && IsRunStep(ledger.Decisions[^1])
            && !JobCreatedAfter(ledger, ledger.Decisions[^2].Created);
    }

    private static bool IsRunStep(DecisionRecord decision) =>
        decision.Fields.By == DecisionAuthor.Run && decision.Fields.Kind is DecisionKind.Accept or DecisionKind.Correct or DecisionKind.Next;

    // A job of the mandate, open or reported, created after `at`: an open job by its `created`, a reported one by the time in its id.
    private static bool JobCreatedAfter(MandateLedger ledger, DateTimeOffset at) =>
        ledger.OpenJobs.Any(j => j.Created > at) || ledger.Reports.Any(r => r.Job.Timestamp > at);

    private static bool IsStepVerify(MandateReportEntry report, string step) =>
        string.Equals(report.Step, step, StringComparison.Ordinal)
        && report.JobType is { } type
        && (type == EnvelopeWire.ToWire(MandateJobKind.Verify) || type == EnvelopeWire.ToWire(MandateJobKind.Review));

    /// <summary>Decides whether Central may submit <paramref name="submit"/> under the mandate of <paramref name="ledger"/>.</summary>
    /// <param name="ledger">What the bus checkout says about the mandate.</param>
    /// <param name="submit">The job about to be submitted.</param>
    /// <param name="now">The instant to judge at.</param>
    /// <returns><see cref="MandateVerdict.Ok"/>, or the first limit broken.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public static MandateVerdict CheckSubmit(MandateLedger ledger, MandateSubmit submit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(submit);
        if (Standing(ledger, now, pauseAndCap: true) is { } standing)
        {
            return standing;
        }

        Envelope.Envelope mandate = ledger.Mandate!;
        MandateFields fields = mandate.Mandate!;
        if (Scope(ledger, submit.To, submit.Project, submit.Tools, submit.Kind == MandateJobKind.Review, submit.Base, submit.Step, submit.Continue, self: null) is { } scope)
        {
            return scope;
        }

        string kind = EnvelopeWire.ToWire(submit.Kind);
        if (ledger.OpenJobs.FirstOrDefault(j => string.Equals(j.Step, submit.Step, StringComparison.Ordinal) && string.Equals(j.JobType, kind, StringComparison.Ordinal)) is { } open)
        {
            return Refused(MandateLimit.StepOpen, "step \"" + submit.Step + "\" already has an open " + kind + " job " + open.Id.Value);
        }

        if (ledger.Counted.Count(j => now - j.Created < Hour) >= fields.MaxJobsPerHour)
        {
            return Refused(MandateLimit.HourlyCap, "the mandate allows " + fields.MaxJobsPerHour + " job(s) an hour");
        }

        if (submit.Kind != MandateJobKind.Merge && StepCap(ledger, submit.Step, self: null) is { } stepCap)
        {
            return stepCap;
        }

        if (GrantFor(submit.Kind) is { } needed && !fields.Grants.Contains(needed))
        {
            return Refused(MandateLimit.Grant, "a " + EnvelopeWire.ToWire(submit.Kind) + " job needs the grant " + EnvelopeWire.ToWire(needed));
        }

        // Spec 67, BR-12: nothing reaches the default branch while a provisional decision waits for the owner.
        if (WaitsForOwner(submit.Kind) && ledger.OpenProvisional.Count > 0)
        {
            return Refused(
                MandateLimit.ProvisionalOpen,
                ledger.OpenProvisional.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " provisional decision(s) wait for the owner: zyggy decisions --provisional");
        }

        if (submit.Session && !fields.Sessions)
        {
            return Refused(MandateLimit.Sessions, "the mandate does not allow tasks into a live session");
        }

        if (ledger.Reports.Count > 0 && ledger.Reports[^1] is { UsageLimit: true } last && now - last.Created < UsageLimitBackOff)
        {
            return Refused(MandateLimit.UsageLimit, "the newest report is a usage limit of less than 60 minutes ago");
        }

        if (submit.TargetIsWorkMachine && !submit.Session)
        {
            return Refused(MandateLimit.WorkMachine, submit.To.Value + " is a work machine: only a session task may go there");
        }

        return submit.TargetHasCapability
            ? MandateVerdict.Ok
            : Refused(MandateLimit.Capability, submit.To.Value + " does not publish the capability supervision: upgrade its node first");
    }

    /// <summary>Decides whether the node <paramref name="me"/> may run <paramref name="job"/> under the mandate of <paramref name="ledger"/>.</summary>
    /// <param name="ledger">What this node's bus checkout says about the mandate the job names.</param>
    /// <param name="job">The verified job.</param>
    /// <param name="me">This node's machine.</param>
    /// <param name="now">The instant to judge at.</param>
    /// <returns><see cref="MandateVerdict.Ok"/>, or the first limit broken.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="job"/> is not a job.</exception>
    public static MandateVerdict CheckIntake(MandateLedger ledger, Envelope.Envelope job, MachineName me, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(me);
        JobFields fields = job.Job ?? throw new ArgumentException("The envelope is not a job.", nameof(job));
        if (Standing(ledger, now, pauseAndCap: false) is { } standing)
        {
            return standing;
        }

        if (Scope(ledger, me, fields.Project, fields.AllowedTools ?? [], ReviewCeiling.IsReview(fields.JobType), fields.Base, fields.Step, fields.Continue, job.Header.Id) is { } scope)
        {
            return scope;
        }

        int max = ledger.Mandate!.Mandate!.MaxJobs;
        if (ledger.Counted.Count(j => j.Id != job.Header.Id) >= max)
        {
            return Refused(MandateLimit.TotalCap, "the mandate's " + max + " job(s) are used");
        }

        if (!string.Equals(fields.JobType, EnvelopeWire.ToWire(MandateJobKind.Merge), StringComparison.Ordinal)
            && StepCap(ledger, fields.Step, job.Header.Id) is { } stepCap)
        {
            return stepCap;
        }

        return fields.Worktree || fields.Deliver == JobDelivery.Session
            ? MandateVerdict.Ok
            : Refused(MandateLimit.Worktree, "a job under a mandate runs in a worktree or is a session task");
    }

    // What the mandate itself says, before the request is looked at. Pause and the total cap are Central's to refuse a submit on;
    // a node counts the other jobs itself and leaves the pause to Central (spec 18, "Enforced on the node").
    private static MandateVerdict? Standing(MandateLedger ledger, DateTimeOffset now, bool pauseAndCap) => ledger.StateAt(now) switch
    {
        MandateState.Absent => Refused(MandateLimit.Absent, "no mandate " + ledger.Id.Value + " on the bus"),
        MandateState.Unverified => Refused(MandateLimit.Unverified, "the mandate file does not verify"),
        MandateState.Revoked => Refused(MandateLimit.Revoked, "the mandate is revoked"),
        MandateState.Expired => Refused(MandateLimit.Expired, "the mandate expired"),
        MandateState.Paused when pauseAndCap && ledger.PausedByRevert => Refused(MandateLimit.Paused, "paused after the owner reverted a provisional decision"),
        MandateState.Paused when pauseAndCap => Refused(MandateLimit.Paused, "the mandate is paused after three reports in a row that are not done"),
        MandateState.Exhausted when pauseAndCap => Refused(MandateLimit.TotalCap, "the mandate's " + ledger.Mandate!.Mandate!.MaxJobs + " job(s) are used"),
        _ => null,
    };

    // The mandate's scope: machine, project, tools, base, and (spec 59 slice 6 tightening, Central 2026-11-21) the job a continue names,
    // which must be a counted job of this mandate with the same step — never the job itself, another step's, another mandate's or none's.
    // Spec 64 Behavior 3 (Q6a): a review job's tools are exactly the fixed review ceiling instead of a subset of allowed_tools — the one
    // accepted exception, for kind review only (Central's kind, the node's job_type); every other job stays inside allowed_tools.
    private static MandateVerdict? Scope(
        MandateLedger ledger,
        MachineName machine,
        string project,
        IReadOnlyList<string> tools,
        bool review,
        string? baseBranch,
        string? step,
        EnvelopeId? continueFrom,
        EnvelopeId? self)
    {
        Envelope.Envelope mandate = ledger.Mandate!;
        MandateFields fields = mandate.Mandate!;
        if (mandate.Header.To != machine)
        {
            return Refused(MandateLimit.Machine, "the mandate is for " + mandate.Header.To.Value);
        }

        if (!string.Equals(fields.Project, project, StringComparison.Ordinal))
        {
            return Refused(MandateLimit.Project, "the mandate is for project " + fields.Project);
        }

        if (tools.Count == 0)
        {
            return Refused(MandateLimit.Tool, "a job under a mandate names its tools");
        }

        if (review)
        {
            if (!ReviewCeiling.Matches(tools))
            {
                return Refused(MandateLimit.Tool, "a review job carries the review ceiling");
            }
        }
        else if (tools.FirstOrDefault(t => !fields.AllowedTools.Contains(t, StringComparer.Ordinal)) is { } outside)
        {
            return Refused(MandateLimit.Tool, "'" + outside + "' is not in the mandate's allowed_tools");
        }

        if (baseBranch is not null && !fields.Branches.Contains(baseBranch, StringComparer.Ordinal))
        {
            return Refused(MandateLimit.Base, "'" + baseBranch + "' is not one of the mandate's branches");
        }

        return continueFrom is null
            || (continueFrom != self && ledger.Counted.Any(j => j.Id == continueFrom && string.Equals(j.Step, step, StringComparison.Ordinal)))
            ? null
            : Refused(MandateLimit.Continue, "continue: " + continueFrom.Value + " is not a job of this mandate's step '" + step + "'");
    }

    // Spec 64 Behavior 4: the step cap, the same count on both ends (the node leaves the job under check out of its own count); the
    // refusal names the counts per kind: build, prove, verify, correct, review first, then the other kinds, then the jobs without job_type.
    private static MandateVerdict? StepCap(MandateLedger ledger, string? step, EnvelopeId? self)
    {
        int max = ledger.StepCapOf(step);
        MandateJobEntry[] counted = [.. ledger.CountedForStep(step).Where(j => j.Id != self)];
        if (counted.Length < max)
        {
            return null;
        }

        return Refused(
            MandateLimit.StepCap,
            "step '" + step + "' has had its " + max + " job(s): " + CountsPerKind(counted) + " (brief and runs that failed before the model are not counted)");
    }

    /// <summary>
    /// The counts per kind of <paramref name="jobs"/>, as the step cap's refusal and BR-9's escalate name them: build, prove, verify,
    /// correct, review first, then the other kinds, then the jobs without <c>job_type</c>.
    /// </summary>
    internal static string CountsPerKind(IEnumerable<MandateJobEntry> jobs)
    {
        string[] order =
        [
            .. new[] { MandateJobKind.Build, MandateJobKind.Prove, MandateJobKind.Verify, MandateJobKind.Correct, MandateJobKind.Review, MandateJobKind.Release, MandateJobKind.Deploy }
                .Select(EnvelopeWire.ToWire),
        ];
        return string.Join(", ", jobs
            .GroupBy(j => j.JobType ?? "without job_type")
            .OrderBy(g => Array.IndexOf(order, g.Key) is var i and >= 0 ? i : order.Length)
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key + " " + g.Count().ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// Spec 70, BR-9: the <b>stuck</b> steps of an active mandate, oldest first: the step's counted jobs reached
    /// <c>max_jobs_per_step</c>, it has no open job, every report of it has a decision, and the newest of the step's decisions (BR-8's
    /// definition) is neither <c>accept</c> nor <c>escalate</c>. Pure: read from the bus, so a restart sees the same.
    /// </summary>
    /// <returns>Per stuck step its label, its counted jobs and its reports, oldest first.</returns>
    internal static IReadOnlyList<(string Step, IReadOnlyList<MandateJobEntry> Jobs, IReadOnlyList<MandateReportEntry> Reports)> StuckSteps(MandateLedger ledger, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        var stuck = new List<(string, IReadOnlyList<MandateJobEntry>, IReadOnlyList<MandateReportEntry>)>();
        if (ledger.StateAt(now) != MandateState.Active)
        {
            return stuck;
        }

        foreach (string step in ledger.Counted.Where(j => j.Step is not null).Select(j => j.Step!).Distinct(StringComparer.Ordinal))
        {
            int max = ledger.StepCapOf(step); // spec 70, BR-10: an extended step is no longer stuck
            IReadOnlyList<MandateJobEntry> jobs = ledger.CountedForStep(step);
            MandateReportEntry[] reports = [.. ledger.Reports.Where(r => string.Equals(r.Step, step, StringComparison.Ordinal))];
            IReadOnlyList<DecisionRecord> decisions = MandateSteps.DecisionsOf(ledger, step);
            if (jobs.Count >= max
                && reports.Length > 0
                && !ledger.OpenJobs.Any(j => string.Equals(j.Step, step, StringComparison.Ordinal))
                && reports.All(r => ledger.Decisions.Any(d => d.InReplyTo == r.Id))
                && decisions.Count > 0
                && decisions[^1].Fields.Kind is not (DecisionKind.Accept or DecisionKind.Escalate))
            {
                stuck.Add((step, jobs, reports));
            }
        }

        return stuck;
    }

    private static MandateGrant? GrantFor(MandateJobKind kind) => kind switch
    {
        MandateJobKind.Merge => MandateGrant.Merge,
        MandateJobKind.Release => MandateGrant.Release,
        MandateJobKind.Deploy => MandateGrant.Deploy,
        _ => null,
    };

    // The kinds that take work to the default branch: release today; slice 8 adds promote to this list.
    private static bool WaitsForOwner(MandateJobKind kind) => kind == MandateJobKind.Release;

    private static MandateVerdict Refused(MandateLimit limit, string detail) => new(limit, detail);
}
