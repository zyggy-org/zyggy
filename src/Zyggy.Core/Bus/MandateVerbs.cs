using Microsoft.Extensions.Logging;

using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Bus;

/// <summary>
/// The owner's grant and revoke of a mandate (deliverable 18, "The mandate"), run by Central's attended session. Only on the machine
/// named Central; builds the mandate from Central to the machine with <c>created</c> now, refuses a field out of its range before
/// anything is signed, signs, proves it reads back, and writes it into <c>mandates/</c>. Never throws except for the caller's cancellation.
/// </summary>
public sealed partial class MandateGranter
{
    /// <summary>
    /// The <see cref="AskDecideRefused.Field"/> of a grant refused for a protected branch name (spec 64 Behavior 1: the project's default
    /// branch, <c>main</c>, <c>master</c>, <c>dev</c> or a <c>release/</c> name); its detail is <c>&lt;branch&gt; is a protected branch</c>.
    /// </summary>
    public const string ProtectedBranchField = "mandate branches";

    private readonly BusRepository _bus;
    private readonly BusInventory _inventory;
    private readonly EnvelopeSigner _signer;
    private readonly KeyId _signWith;
    private readonly TimeProvider _clock;
    private readonly ILogger<MandateGranter> _log;
    private readonly OriginBranchCheck? _originCheck;

    internal MandateGranter(
        BusRepository bus,
        BusInventory inventory,
        EnvelopeSigner signer,
        KeyId signWith,
        TimeProvider clock,
        ILogger<MandateGranter> log,
        OriginBranchCheck? originCheck = null)
    {
        _originCheck = originCheck;
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _signer = signer ?? throw new ArgumentNullException(nameof(signer));
        _signWith = signWith ?? throw new ArgumentNullException(nameof(signWith));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <summary>Grants a mandate for <paramref name="to"/>.</summary>
    /// <param name="to">The machine the mandate is for.</param>
    /// <param name="fields">The mandate's fields; <c>expires</c> is judged against now as the envelope's <c>created</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see cref="AskDecidePublished"/> whose <see cref="AskDecidePublished.Notes"/> name each branch the origin of Central's checkout of
    /// the project lacks, <see cref="AskDecideRefused"/> naming the field (<c>machine</c> off Central, <see cref="ProtectedBranchField"/>
    /// for a protected branch) or <see cref="AskDecideFailed"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public async Task<AskDecideResult> GrantAsync(MachineName to, MandateFields fields, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(fields);
        BusIdentity me = _bus.Me;
        if (me.Machine != MachineName.Central)
        {
            return new AskDecideRefused("machine", "only central grants a mandate");
        }

        // Spec 64 slice 2 (AC-5, Q3, Q5): a protected name is refused before anything is signed, also when the origin has it (a mandate never
        // names a branch the node would refuse to create); the project's default branch counts only when Central holds the project. A branch
        // the origin of Central's checkout lacks is granted with a note: the node's first pushing build creates it.
        OriginBranches origin = _originCheck is null
            ? OriginBranches.Unknown
            : await _originCheck.InspectAsync(fields.Project, fields.Branches, ct).ConfigureAwait(false);
        if (fields.Branches.FirstOrDefault(b => MandateBranches.IsProtected(b, origin.DefaultBranch)) is { } protectedBranch)
        {
            return new AskDecideRefused(ProtectedBranchField, protectedBranch + " is a protected branch");
        }

        // Spec 70 BR-11 (A5): the work's calls the ceiling does not cover are noted and recorded, never refused; the tools stay as given.
        (IReadOnlyList<string> missing, bool published) = await MissingNeedsAsync(to, fields, ct).ConfigureAwait(false);
        fields = fields with { MissingNeeds = MandateToolCheck.Recorded(missing) };

        DateTimeOffset now = _clock.GetUtcNow();
        var header = new EnvelopeHeader(me.Tenant, EnvelopeId.New(now), me.Machine, to, now, EnvelopePriority.Normal);
        (Model? signed, AskDecideResult? stopped) = await AskDecideSupport.SignAsync(_signer, _signWith, me.Tenant, () => Model.CreateMandate(header, fields), ct).ConfigureAwait(false);
        if (signed is null)
        {
            return stopped!;
        }

        string path = BusPaths.EnvelopeFile(BusPaths.Mandates(me.Tenant), signed.Header.Id);
        AskDecideResult result = AskDecideSupport.Outcome(await _bus.PublishMandateAsync(signed, ct).ConfigureAwait(false), signed.Header.Id, path);
        if (result is AskDecidePublished done)
        {
            LogGranted(signed.Header.Id.Value, to.Value, fields.Project);
            return done with
            {
                Notes =
                [
                    .. origin.Missing.Select(b => OriginBranchCheck.MissingNote(b, fields.Project)),
                    .. published ? [] : new[] { fields.Project + " on " + to.Value + " publishes no job needs: only the templates' own calls were checked" },
                    .. missing.Select(m => "tools do not cover: " + m),
                    .. missing.Count == 0 ? [] : new[] { missing.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " call(s) of the work are not covered: a job that needs one is stopped by the node's hook; revoke and grant again with the tools added" },
                ],
            };
        }

        return result;
    }

    // Spec 70 BR-11: the target's published needs for the project (none when its registry or the project is absent), and every missing need.
    private async Task<(IReadOnlyList<string> Missing, bool Published)> MissingNeedsAsync(MachineName to, MandateFields fields, CancellationToken ct)
    {
        IReadOnlyList<Registry.RegistryDocument> registries = await _inventory.RegistryAsync(ct).ConfigureAwait(false);
        IReadOnlyDictionary<string, IReadOnlyList<string>>? needs = registries
            .FirstOrDefault(r => r.Machine == to)?.Projects
            .FirstOrDefault(p => string.Equals(p.Name, fields.Project, StringComparison.Ordinal))?.JobNeeds;
        bool published = needs is { Count: > 0 };
        return (MandateToolCheck.Missing(fields.AllowedTools, fields.Spec, fields.SpecCommit, needs ?? new Dictionary<string, IReadOnlyList<string>>()), published);
    }

    /// <summary>Revokes the live mandate <paramref name="id"/>: moves it to <c>mandates/revoked/</c>.</summary>
    /// <param name="id">The mandate's id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see cref="AskDecidePublished"/> with the revoked path, <see cref="AskDecideNotFound"/> when no live mandate has the id, <see cref="AskDecideRefused"/> or <see cref="AskDecideFailed"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="id"/> is null.</exception>
    public async Task<AskDecideResult> RevokeAsync(EnvelopeId id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(id);
        BusIdentity me = _bus.Me;
        if (me.Machine != MachineName.Central)
        {
            return new AskDecideRefused("machine", "only central revokes a mandate");
        }

        MandateLedger ledger;
        try
        {
            ledger = await _inventory.MandateLedgerAsync(id, ct).ConfigureAwait(false);
        }
        catch (BusBusyException ex)
        {
            return new AskDecideFailed("lock", ex.Message);
        }

        if (!ledger.FilePresent || ledger.Revoked)
        {
            return new AskDecideNotFound("no live mandate " + id.Value);
        }

        if (ledger.Mandate is null)
        {
            return new AskDecideRefused("mandate", "the mandate file does not verify");
        }

        string path = BusPaths.EnvelopeFile(BusPaths.RevokedMandates(me.Tenant), id);
        AskDecideResult result = AskDecideSupport.Outcome(await _bus.RevokeMandateAsync(ledger.Mandate, ct).ConfigureAwait(false), id, path);
        if (result is AskDecidePublished)
        {
            LogRevoked(id.Value);
        }

        return result;
    }

    /// <summary>
    /// Renews the live mandate <paramref name="id"/> (spec 67, BR-14): publishes a mandate with the same fields, the new expiry and
    /// <c>renews: &lt;id&gt;</c>, and revokes the old one in the same commit. Refused while the old one has an open job or an open
    /// provisional decision, is paused, has no allowance left, or has expired.
    /// </summary>
    /// <param name="id">The mandate's id.</param>
    /// <param name="expires">The successor's expiry, judged against now as its <c>created</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see cref="AskDecidePublished"/> with the successor, <see cref="AskDecideNotFound"/>, <see cref="AskDecideRefused"/> naming the cause, or <see cref="AskDecideFailed"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="id"/> is null.</exception>
    public async Task<AskDecideResult> RenewAsync(EnvelopeId id, DateTimeOffset expires, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(id);
        BusIdentity me = _bus.Me;
        if (me.Machine != MachineName.Central)
        {
            return new AskDecideRefused("machine", "only central renews a mandate");
        }

        MandateLedger ledger;
        try
        {
            ledger = await _inventory.MandateLedgerAsync(id, ct).ConfigureAwait(false);
        }
        catch (BusBusyException ex)
        {
            return new AskDecideFailed("lock", ex.Message);
        }

        if (!ledger.FilePresent || ledger.Revoked)
        {
            return new AskDecideNotFound("no live mandate " + id.Value);
        }

        if (ledger.Mandate?.Mandate is not { } fields)
        {
            return new AskDecideRefused("mandate", "the mandate file does not verify");
        }

        DateTimeOffset now = _clock.GetUtcNow();
        if (RenewRefusal(ledger, fields, now) is { } refusal)
        {
            return new AskDecideRefused("mandate", refusal);
        }

        MandateFields successor = fields with { Expires = expires, Renews = id };
        var header = new EnvelopeHeader(me.Tenant, EnvelopeId.New(now), me.Machine, ledger.Mandate.Header.To, now, EnvelopePriority.Normal);
        (Model? signed, AskDecideResult? stopped) = await AskDecideSupport.SignAsync(_signer, _signWith, me.Tenant, () => Model.CreateMandate(header, successor), ct).ConfigureAwait(false);
        if (signed is null)
        {
            return stopped!;
        }

        string path = BusPaths.EnvelopeFile(BusPaths.Mandates(me.Tenant), signed.Header.Id);
        AskDecideResult result = AskDecideSupport.Outcome(await _bus.RenewMandateAsync(ledger.Mandate, signed, ct).ConfigureAwait(false), signed.Header.Id, path);
        if (result is AskDecidePublished)
        {
            LogRenewed(id.Value, signed.Header.Id.Value);
        }

        return result;
    }

    // Spec 67, BR-14: what keeps a mandate from being renewed, the first that applies; null when it may be.
    private static string? RenewRefusal(MandateLedger ledger, MandateFields fields, DateTimeOffset now)
    {
        if (now >= fields.Expires)
        {
            return "the mandate expired: grant a new one";
        }

        if (ledger.OpenJobs.Count > 0)
        {
            return "the mandate has an open job " + ledger.OpenJobs[0].Id.Value + ": renew when it has reported";
        }

        if (ledger.OpenProvisional.Count > 0)
        {
            return ledger.OpenProvisional.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " provisional decision(s) wait for the owner: zyggy decisions --provisional";
        }

        if (ledger.Paused)
        {
            return "the mandate is paused: resume it first";
        }

        return ledger.Counted.Count >= fields.MaxJobs
            ? "the mandate's " + fields.MaxJobs.ToString(System.Globalization.CultureInfo.InvariantCulture) + " job(s) are used: grant a new one"
            : null;
    }

    /// <summary>
    /// Resumes the live mandate <paramref name="id"/> (deliverable 18, "Pause"): writes a <c>decision</c> of kind <c>resume</c> with
    /// <c>in_reply_to</c> and <c>mandate</c> the id, addressed to the mandate's machine; reports before it no longer count towards a pause.
    /// </summary>
    /// <param name="id">The mandate's id.</param>
    /// <param name="writer">Central's decision writer.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see cref="AskDecidePublished"/> with the decision, <see cref="AskDecideNotFound"/> when no live mandate has the id, <see cref="AskDecideRefused"/> or <see cref="AskDecideFailed"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public async Task<AskDecideResult> ResumeAsync(EnvelopeId id, DecisionWriter writer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(writer);
        if (_bus.Me.Machine != MachineName.Central)
        {
            return new AskDecideRefused("machine", "only central resumes a mandate");
        }

        MandateLedger ledger;
        try
        {
            ledger = await _inventory.MandateLedgerAsync(id, ct).ConfigureAwait(false);
        }
        catch (BusBusyException ex)
        {
            return new AskDecideFailed("lock", ex.Message);
        }

        if (!ledger.FilePresent || ledger.Revoked)
        {
            return new AskDecideNotFound("no live mandate " + id.Value);
        }

        if (ledger.Mandate?.Mandate is not { } fields)
        {
            return new AskDecideRefused("mandate", "the mandate file does not verify");
        }

        var request = new DecisionRequest(
            id,
            ledger.Mandate.Header.To,
            DecisionKind.Resume,
            DecisionBasis.Reported,
            "The owner resumed the mandate.\n",
            "zyggy mandate revoke " + id.Value,
            Mandate: id,
            Project: fields.Project)
        {
            // Spec 70, BR-6: the owner's resume is written in a session.
            By = DecisionAuthor.Session,
        };
        AskDecideResult result = await writer.DecideAsync(request, null, ct).ConfigureAwait(false);
        if (result is AskDecidePublished)
        {
            LogResumed(id.Value);
        }

        return result;
    }

    /// <summary>
    /// Gives <paramref name="step"/> of the live mandate <paramref name="id"/> <paramref name="jobs"/> more jobs (spec 70, BR-10): writes
    /// a <c>decision</c> of kind <c>next</c> in reply to the mandate, with the mandate, the step and <c>step_jobs</c>, by the session.
    /// Central only; the verb refuses an unattended run before it calls this. Refused, nothing written: <paramref name="jobs"/> outside
    /// 1 to 4, the mandate not active, the step without a job under the mandate, the step's extra jobs would pass 8.
    /// </summary>
    /// <param name="id">The mandate's id.</param>
    /// <param name="step">The step label.</param>
    /// <param name="jobs">The extra jobs, 1 to 4.</param>
    /// <param name="writer">Central's decision writer.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The decision and the step's new cap, or the refusal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public async Task<(AskDecideResult Result, int Cap)> ExtendAsync(EnvelopeId id, string step, int jobs, DecisionWriter writer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(writer);
        if (_bus.Me.Machine != MachineName.Central)
        {
            return (new AskDecideRefused("machine", "only central extends a step"), 0);
        }

        if (jobs is < 1 or > 4)
        {
            return (new AskDecideRefused("jobs", "mandate extend: --jobs is 1 to 4"), 0);
        }

        MandateLedger ledger;
        try
        {
            ledger = await _inventory.MandateLedgerAsync(id, ct).ConfigureAwait(false);
        }
        catch (BusBusyException ex)
        {
            return (new AskDecideFailed("lock", ex.Message), 0);
        }

        if (!ledger.FilePresent || ledger.Revoked)
        {
            return (new AskDecideNotFound("no live mandate " + id.Value), 0);
        }

        if (ledger.Mandate?.Mandate is not { } fields)
        {
            return (new AskDecideRefused("mandate", "the mandate file does not verify"), 0);
        }

        MandateState state = ledger.StateAt(_clock.GetUtcNow());
        if (state != MandateState.Active)
        {
            return (new AskDecideRefused("mandate", "mandate extend: the mandate is " + state.ToString().ToLowerInvariant()), 0);
        }

        if (!ledger.Counted.Any(j => string.Equals(j.Step, step, StringComparison.Ordinal)))
        {
            return (new AskDecideRefused("step", "mandate extend: step '" + step + "' has no job under the mandate"), 0);
        }

        int extra = ledger.ExtraJobs(step);
        if (extra + jobs > MandateLedger.MaxExtraJobsPerStep)
        {
            return (new AskDecideRefused("step", "mandate extend: step '" + step + "' already has " + extra.ToString(System.Globalization.CultureInfo.InvariantCulture) + " extra jobs: grant a new mandate"), 0);
        }

        string count = jobs.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var request = new DecisionRequest(
            id,
            ledger.Mandate.Header.To,
            DecisionKind.Next,
            DecisionBasis.Reported,
            "The owner gave step '" + step + "' " + count + " more job(s).\n",
            "zyggy mandate revoke " + id.Value,
            Mandate: id,
            Project: fields.Project,
            Step: step)
        {
            By = DecisionAuthor.Session,
            StepJobs = jobs,
        };
        AskDecideResult result = await writer.DecideAsync(request, null, ct).ConfigureAwait(false);
        if (result is AskDecidePublished)
        {
            LogExtended(id.Value, step, jobs);
        }

        return (result, ledger.StepCapOf(step) + jobs);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "extended step {Step} of mandate {Id} by {Jobs} job(s)")]
    private partial void LogExtended(string id, string step, int jobs);

    [LoggerMessage(Level = LogLevel.Information, Message = "renewed mandate {Id} as {Successor}")]
    private partial void LogRenewed(string id, string successor);

    [LoggerMessage(Level = LogLevel.Information, Message = "resumed mandate {Id}")]
    private partial void LogResumed(string id);

    [LoggerMessage(Level = LogLevel.Information, Message = "granted mandate {Id} for {Machine}, project {Project}")]
    private partial void LogGranted(string id, string machine, string project);

    [LoggerMessage(Level = LogLevel.Information, Message = "revoked mandate {Id}")]
    private partial void LogRevoked(string id);
}

/// <summary>What Central submits under a mandate (deliverable 18, <c>zyggy submit --mandate</c>): no free text, no tools, no project.</summary>
/// <param name="To">The target machine.</param>
/// <param name="Mandate">The mandate's id.</param>
/// <param name="Kind">The kind of job; its template is the body.</param>
/// <param name="Step">The step label.</param>
/// <param name="Reference">The reference id the template names (<c>--ref</c>).</param>
/// <param name="Base">The branch the job starts from and pushes back to.</param>
/// <param name="Session"><see langword="true"/> for a task delivered into a live session.</param>
/// <param name="Continue">The earlier job of the same step whose branch <c>zyggy/&lt;id&gt;</c> the run starts from (spec 59 slice 6, Q6): the same step name, a new job of the mandate.</param>
/// <param name="MaxTurns">The run's own turn limit (spec 59 slice 6); <see langword="null"/> runs with the node's.</param>
public sealed record MandateJobRequest(
    MachineName To,
    EnvelopeId Mandate,
    MandateJobKind Kind,
    string Step,
    EnvelopeId? Reference = null,
    string? Base = null,
    bool Session = false,
    EnvelopeId? Continue = null,
    int? MaxTurns = null);

/// <summary>What <see cref="MandateSubmission"/> did: refused with the limit named and nothing written, or the submit's own result.</summary>
/// <param name="Verdict">The mandate check's verdict.</param>
/// <param name="Result">The submit's result; <see langword="null"/> when the verdict refused.</param>
public sealed record MandateSubmitOutcome(MandateVerdict Verdict, SubmitResult? Result)
{
    /// <summary>Gets the lines the verb prints on stderr (spec 64 AC-6: a <c>base</c> the origin of Central's checkout lacks); empty otherwise.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>
    /// Gets the mandate's one branch when the job took it as its <c>base</c> because none was given (spec 64 Behavior 2, AC-7); the verb
    /// prints <c>  base: &lt;b&gt; (the mandate's branch)</c>. <see langword="null"/> when a base was given, or none was added.
    /// </summary>
    public string? DefaultedBase { get; init; }
}

/// <summary>
/// Central's submit under a mandate (deliverable 18, "Enforced on Central"): pulls, reads what its own checkout says about the mandate
/// and the target (registry capability, <c>supervision.workMachines</c>), runs <see cref="MandateRules.CheckSubmit"/>, and only inside
/// every limit hands <see cref="JobSubmitter"/> a job whose project and tools are the mandate's and whose body is the kind's template;
/// a <c>review</c> job's tools are the fixed review ceiling instead (spec 64 Behavior 3).
/// The check and the write are two lock holds, so two submits racing on Central could pass a cap by one; the node's own total-cap
/// check still holds. Never throws except for the caller's cancellation.
/// </summary>
public sealed partial class MandateSubmission
{
    private const int SessionTimeoutMinutes = 60;

    private static readonly System.Text.UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly BusRepository _bus;
    private readonly BusInventory _inventory;
    private readonly JobSubmitter _submitter;
    private readonly IReadOnlyList<MachineName> _workMachines;
    private readonly TimeProvider _clock;
    private readonly ILogger<MandateSubmission> _log;
    private readonly OriginBranchCheck? _originCheck;

    internal MandateSubmission(
        BusRepository bus,
        BusInventory inventory,
        JobSubmitter submitter,
        IReadOnlyList<MachineName> workMachines,
        TimeProvider clock,
        ILogger<MandateSubmission> log,
        OriginBranchCheck? originCheck = null)
    {
        _originCheck = originCheck;
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _submitter = submitter ?? throw new ArgumentNullException(nameof(submitter));
        _workMachines = workMachines ?? throw new ArgumentNullException(nameof(workMachines));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <summary>Checks <paramref name="request"/> against its mandate and, inside every limit, submits the job.</summary>
    /// <param name="request">The job to submit.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is null.</exception>
    /// <exception cref="BusBusyException">Another zyggy process held the checkout's write lock for the whole wait.</exception>
    public Task<MandateSubmitOutcome> SubmitAsync(MandateJobRequest request, CancellationToken ct) => SubmitAsync(request, null, ct);

    /// <summary>
    /// Checks <paramref name="request"/> against its mandate and, inside every limit, submits the job with the model Central's table
    /// gives its kind (spec 50 AC-10, Q6): <c>job_type</c> is the kind; the model is the kind's row, else none.
    /// </summary>
    /// <param name="request">The job to submit.</param>
    /// <param name="models">Central's model table, or <see langword="null"/> when there is no <c>instance/models.json</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is null.</exception>
    /// <exception cref="BusBusyException">Another zyggy process held the checkout's write lock for the whole wait.</exception>
    internal async Task<MandateSubmitOutcome> SubmitAsync(MandateJobRequest request, Models.ModelTable? models, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A failed pull leaves the checkout as it was: the check then judges what this machine last saw, and the write pulls again.
        await _bus.PullAsync(ct).ConfigureAwait(false);
        MandateLedger ledger = await _inventory.MandateLedgerAsync(request.Mandate, ct).ConfigureAwait(false);
        IReadOnlyList<string> capabilities = await _inventory.CapabilitiesAsync(request.To, ct).ConfigureAwait(false);
        MandateFields? fields = ledger.Mandate?.Mandate;

        // Spec 64 Behavior 2 (AC-7, Q1): without --base a worktree job that continues no earlier job goes to the mandate's one branch,
        // filled in before the check so the woken supervisor run gets it too; with two or more branches it must name one.
        IReadOnlyList<string> branches = fields?.Branches ?? [];
        bool mayDefault = request.Base is null && !request.Session && request.Continue is null;
        string? defaulted = mayDefault && branches.Count == 1 ? branches[0] : null;
        request = request with { Base = request.Base ?? defaulted };

        // Spec 64 Behavior 3 (Q6a): a review job carries the fixed review ceiling from the code, never the mandate's or any text's tools.
        IReadOnlyList<string> tools = request.Kind == MandateJobKind.Review ? ReviewCeiling.Tools : fields?.AllowedTools ?? [];
        var check = new MandateSubmit(
            request.To,
            fields?.Project ?? string.Empty,
            request.Kind,
            request.Step,
            tools,
            request.Base,
            request.Session,
            _workMachines.Contains(request.To),
            capabilities.Contains(Registry.RegistryDocument.SupervisionCapability, StringComparer.Ordinal),
            request.Session ? null : request.Continue);
        MandateVerdict verdict = MandateRules.CheckSubmit(ledger, check, _clock.GetUtcNow());
        if (!verdict.Allowed)
        {
            LogRefused(request.Mandate.Value, MandateRules.ToWire(verdict.Limit!.Value), verdict.Detail!);
            return new MandateSubmitOutcome(verdict, null);
        }

        // Spec 70, BR-4: a correct job's reference is a done verify or review report of the step, read by id before anything is written.
        if (request.Kind == MandateJobKind.Correct && request.Reference is { } reference)
        {
            (EnvelopeType, EnvelopeId?)? identity = ledger.Reports.Any(r => r.Id == reference)
                ? null
                : await _inventory.IdentifyAsync(reference, ct).ConfigureAwait(false);
            if (MandateRules.CorrectRef(ledger, request.Step, reference, identity) is { } refused)
            {
                LogRefused(request.Mandate.Value, MandateRules.ToWire(MandateLimit.Ref), refused.Detail!);
                return new MandateSubmitOutcome(refused, null);
            }
        }

        if (mayDefault && branches.Count > 1)
        {
            var refused = new MandateVerdict(MandateLimit.Base, "the mandate has " + branches.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " branches, give --base, one of " + string.Join(", ", branches));
            LogRefused(request.Mandate.Value, MandateRules.ToWire(MandateLimit.Base), refused.Detail!);
            return new MandateSubmitOutcome(refused, null);
        }

        if (!ProjectReference.TryParse(fields!.Project, out ProjectReference project, out string? detail))
        {
            return new MandateSubmitOutcome(new MandateVerdict(MandateLimit.Project, detail), null);
        }

        // Spec 64 slice 2 (AC-6, Q3): a base the origin of Central's checkout lacks is submitted with a note; the node starts from the
        // default branch and its first pushing build creates the base.
        OriginBranches origin = request.Base is { } baseBranch && _originCheck is not null
            ? await _originCheck.InspectAsync(fields.Project, [baseBranch], ct).ConfigureAwait(false)
            : OriginBranches.Unknown;

        string body = MandateJobTemplates.Render(request.Kind, fields.Spec, fields.SpecCommit, request.Step, request.Reference);
        Models.ModelPick pick = Models.ModelChoice.ForMandate(models, request.Kind, request.Session);
        var job = new JobRequest(request.To, project, null, request.Session ? SessionTimeoutMinutes : null, tools, EnvelopePriority.Normal, Utf8.GetBytes(body))
        {
            Worktree = !request.Session,
            Mandate = request.Mandate,
            Step = request.Step,
            Base = request.Base,
            Deliver = request.Session ? JobDelivery.Session : JobDelivery.Run,

            // Spec 59 slice 6 (Q6): a step may continue its earlier job's branch; the step cap counts it as one more job of that step.
            Continue = request.Session ? null : request.Continue,
            MaxTurns = request.MaxTurns,

            // Spec 50 (AC-10): the table's row for the kind; the submitter's capability check keeps it from a node too old to run it.
            Model = pick.Model,
            JobType = pick.JobType,
        };
        return new MandateSubmitOutcome(verdict, await _submitter.SubmitAsync(job, ct).ConfigureAwait(false))
        {
            Notes = [.. origin.Missing.Select(b => OriginBranchCheck.MissingNote(b, fields.Project))],
            DefaultedBase = defaulted,
        };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "refusing a submit under mandate {Mandate}: {Limit}: {Detail}")]
    private partial void LogRefused(string mandate, string limit, string detail);
}
