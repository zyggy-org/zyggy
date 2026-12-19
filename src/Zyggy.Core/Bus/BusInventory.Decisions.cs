using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Bus;

/// <summary>One decision of Central as it stands on the bus (deliverable 18, "Questions and decisions").</summary>
/// <param name="Id">The decision's id.</param>
/// <param name="To">The machine concerned.</param>
/// <param name="Created">When Central wrote it.</param>
/// <param name="InReplyTo">The question, report, job or mandate it settles.</param>
/// <param name="Fields">Kind, basis, undo and the optional mandate, project, step and evidence.</param>
/// <param name="Text">What was decided and why.</param>
/// <param name="Archived"><see langword="true"/> when the file was read from <c>archive/</c>.</param>
public sealed record DecisionRecord(EnvelopeId Id, MachineName To, DateTimeOffset Created, EnvelopeId InReplyTo, DecisionFields Fields, string Text, bool Archived);

/// <summary>What a decision may reply to: an envelope found on the bus by its id (deliverable 18).</summary>
/// <param name="Machine">The machine the decision goes to: the asker of a question, the writer of a report, the receiver of a job.</param>
/// <param name="Project">The project of the question or job, when the envelope names one.</param>
/// <param name="Question">The verified question while it still sits in its <c>questions/</c> folder, so the decision can archive it; otherwise <see langword="null"/>.</param>
public sealed record DecisionTarget(MachineName Machine, string? Project, Envelope.Envelope? Question)
{
    /// <summary>
    /// Spec 64: when the id named a job that has reported, the report the decision replies to instead (the newest verified one, by id);
    /// <see langword="null"/> when the id itself was found.
    /// </summary>
    public EnvelopeId? Report { get; init; }

    /// <summary>
    /// Spec 64: the machines whose verified reports answer the job, in name order. Two or more means the job id cannot be decided:
    /// the owner replies to one report id. Empty when the id itself was found.
    /// </summary>
    public IReadOnlyList<MachineName> ReportsFrom { get; init; } = [];

    /// <summary>
    /// Spec 67, BR-12: the provisional decision the id names, which only the owner closes (<c>accept</c>) or reverts (<c>correct</c>) in
    /// an attended session; <see langword="null"/> for every other target.
    /// </summary>
    public DecisionRecord? Provisional { get; init; }

    /// <summary>
    /// Spec 70, BR-5: when the id named a decision (not a provisional one), that decision's id; the new decision then settles
    /// <see cref="Settles"/>, what that decision settled. <see langword="null"/> for every other target.
    /// </summary>
    public EnvelopeId? Decision { get; init; }

    /// <summary>
    /// Spec 70, BR-5: the id the decision named by <see cref="Decision"/> settled, followed through replies to decisions until it is
    /// no decision; the new decision's <c>in_reply_to</c>. <see langword="null"/> when <see cref="Decision"/> is.
    /// </summary>
    public EnvelopeId? Settles { get; init; }
}

/// <content>The read side of <c>zyggy decide</c>, <c>zyggy decisions</c> and the wait of <c>zyggy ask</c> (deliverable 18).</content>
public sealed partial class BusInventory
{
    /// <summary>
    /// Central's decisions, newest first: the files of Central's <c>decisions/</c> folder and of every archive month that verify as a
    /// <c>decision</c> under their own id. Anything else is the auditor's business and is left out.
    /// </summary>
    /// <param name="since">Only decisions created at or after this instant; <see langword="null"/> for all.</param>
    /// <param name="mandate">Only decisions that act under this mandate; <see langword="null"/> for all.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The decisions.</returns>
    /// <exception cref="BusBusyException">Another zyggy process held the checkout's write lock for the whole wait.</exception>
    public async Task<IReadOnlyList<DecisionRecord>> DecisionsAsync(DateTimeOffset? since, EnvelopeId? mandate, CancellationToken ct)
    {
        using IDisposable handle = await LockAsync(ct).ConfigureAwait(false);
        var decisions = new List<DecisionRecord>();
        foreach ((string path, EnvelopeId id, bool archived) in DecisionFiles())
        {
            if (await ReadDecisionAsync(path, id, archived, ct).ConfigureAwait(false) is { } decision
                && (since is null || decision.Created >= since)
                && (mandate is null || decision.Fields.Mandate == mandate))
            {
                decisions.Add(decision);
            }
        }

        return [.. decisions.OrderByDescending(d => d.Id.Value, StringComparer.Ordinal)];
    }

    /// <summary>The newest decision whose <c>in_reply_to</c> is <paramref name="inReplyTo"/>, live or archived.</summary>
    /// <param name="inReplyTo">The id the decision settles.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The decision, or <see langword="null"/> when there is none.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="inReplyTo"/> is null.</exception>
    /// <exception cref="BusBusyException">Another zyggy process held the checkout's write lock for the whole wait.</exception>
    public async Task<DecisionRecord?> DecisionForAsync(EnvelopeId inReplyTo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(inReplyTo);
        using IDisposable handle = await LockAsync(ct).ConfigureAwait(false);
        foreach ((string path, EnvelopeId id, bool archived) in DecisionFiles().OrderByDescending(f => f.Id.Value, StringComparer.Ordinal))
        {
            if (EnvelopeParser.PeekHeader(await File.ReadAllBytesAsync(BusPaths.Resolve(_root, path), ct).ConfigureAwait(false))?.InReplyTo == inReplyTo
                && await ReadDecisionAsync(path, id, archived, ct).ConfigureAwait(false) is { } decision)
            {
                return decision;
            }
        }

        return null;
    }

    /// <summary>
    /// The provisional decisions (spec 67, BR-12) that no <c>accept</c> or <c>correct</c> of Central has closed yet, oldest first: the one
    /// approval list of <c>zyggy decisions --provisional</c>.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The open provisional decisions.</returns>
    /// <exception cref="BusBusyException">Another zyggy process held the checkout's write lock for the whole wait.</exception>
    public async Task<IReadOnlyList<DecisionRecord>> OpenProvisionalAsync(CancellationToken ct)
    {
        IReadOnlyList<DecisionRecord> all = await DecisionsAsync(null, null, ct).ConfigureAwait(false);
        return
        [
            .. all.Where(d => d.Fields.Provisional
                    && !all.Any(c => c.InReplyTo == d.Id && !c.Fields.Provisional && c.Fields.Kind is DecisionKind.Accept or DecisionKind.Correct))
                .OrderBy(d => d.Id.Value, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// Finds what a decision replies to: a question in a machine's <c>questions/</c> folder, a job in <c>jobs/</c>, <c>claimed/</c> or
    /// <c>rejected/</c>, a report in <c>reports/</c>, a mandate of Central (live or revoked), or a question or report already in the archive. Only a file that verifies under
    /// its own id and its folder's writer counts. When none has the id, the verified reports answering it stand for the job (spec 64):
    /// <see cref="DecisionTarget.Report"/> names the newest, or <see cref="DecisionTarget.ReportsFrom"/> names two or more machines.
    /// A decision of Central that is not provisional stands for what it settled (spec 70, BR-5): the target is that of its
    /// <c>in_reply_to</c>, followed until it is no decision, with <see cref="DecisionTarget.Decision"/> and <see cref="DecisionTarget.Settles"/> set.
    /// </summary>
    /// <param name="id">The id to reply to.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Where the decision goes, or <see langword="null"/> when nothing on the bus has that id.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="id"/> is null.</exception>
    /// <exception cref="BusBusyException">Another zyggy process held the checkout's write lock for the whole wait.</exception>
    public async Task<DecisionTarget?> FindDecidableAsync(EnvelopeId id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(id);

        // Spec 70, BR-5: a decision settles what it replied to; a reply to it settles the same, followed until it is no decision.
        EnvelopeId? decision = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            (DecisionTarget? target, EnvelopeId? settles) = await FindOnceAsync(id, ct).ConfigureAwait(false);
            if (settles is null)
            {
                return target is null || decision is null ? target : target with { Decision = decision, Settles = id };
            }

            if (!seen.Add(id.Value))
            {
                return null;
            }

            decision ??= id;
            id = settles;
        }
    }

    /// <summary>One lookup of <paramref name="id"/>; a decision that is not provisional gives no target but the id it settles.</summary>
    private async Task<(DecisionTarget? Target, EnvelopeId? Settles)> FindOnceAsync(EnvelopeId id, CancellationToken ct)
    {
        using IDisposable handle = await LockAsync(ct).ConfigureAwait(false);
        foreach (MachineName machine in Machines())
        {
            if (await VerifiedAtAsync(BusPaths.Questions(_me.Tenant, machine), id, ct).ConfigureAwait(false) is { Question: { } asked } question
                && question.Header.From == machine)
            {
                return (new DecisionTarget(machine, asked.Project, question), null);
            }

            foreach (string folder in new[] { BusPaths.Jobs(_me.Tenant, machine), BusPaths.Claimed(_me.Tenant, machine), BusPaths.Rejected(_me.Tenant, machine) })
            {
                if (await VerifiedAtAsync(folder, id, ct).ConfigureAwait(false) is { Job: { } job } found && found.Header.To == machine)
                {
                    return (new DecisionTarget(machine, job.Project, null), null);
                }
            }

            if (await VerifiedAtAsync(BusPaths.Reports(_me.Tenant, machine), id, ct).ConfigureAwait(false) is { Type: EnvelopeType.Report } report
                && report.Header.From == machine)
            {
                return (new DecisionTarget(machine, null, null), null);
            }
        }

        // Deliverable 18 group B: a decision on a mandate (live or revoked) goes to the machine the mandate is for.
        foreach (string folder in new[] { BusPaths.Mandates(_me.Tenant), BusPaths.RevokedMandates(_me.Tenant) })
        {
            if (await VerifiedAtAsync(folder, id, ct).ConfigureAwait(false) is { Mandate: { } mandate } found && found.Header.From == MachineName.Central)
            {
                return (new DecisionTarget(found.Header.To, mandate.Project, null), null);
            }
        }

        // Spec 67, BR-12: a provisional decision of Central is closed or reverted by a decision that replies to it.
        foreach ((string path, EnvelopeId decisionId, bool archived) in DecisionFiles())
        {
            if (decisionId == id && await ReadDecisionAsync(path, decisionId, archived, ct).ConfigureAwait(false) is { } decision)
            {
                return decision.Fields.Provisional
                    ? (new DecisionTarget(decision.To, decision.Fields.Project, null) { Provisional = decision }, null)
                    : (null, decision.InReplyTo); // spec 70, BR-5: any other decision stands for what it settled
            }
        }

        foreach (string month in ArchiveMonths.Folders(_root, _me.Tenant))
        {
            if (await VerifiedAtAsync(month, id, ct).ConfigureAwait(false) is { } archived && archived.Type is EnvelopeType.Question or EnvelopeType.Report)
            {
                return (new DecisionTarget(archived.Header.From, archived.Question?.Project, null), null);
            }
        }

        return (await ReportedJobTargetAsync(id, ct).ConfigureAwait(false), null);
    }

    /// <summary>
    /// Spec 70, BR-4: what <paramref name="id"/> names on the bus, by the envelope type of a file that verifies under that id in its
    /// folder (a question, job, report, mandate or decision of Central, live or archived); a job whose file has left the bus counts as
    /// a job when a verified report answers it. For a decision, also the id it settles.
    /// </summary>
    /// <param name="id">The id to look up.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The type and, for a decision, its <c>in_reply_to</c>; <see langword="null"/> when nothing on the bus has the id.</returns>
    internal async Task<(EnvelopeType Type, EnvelopeId? RepliesTo)?> IdentifyAsync(EnvelopeId id, CancellationToken ct)
    {
        using IDisposable handle = await LockAsync(ct).ConfigureAwait(false);
        foreach (MachineName machine in Machines())
        {
            if (await VerifiedAtAsync(BusPaths.Questions(_me.Tenant, machine), id, ct).ConfigureAwait(false) is { Type: EnvelopeType.Question })
            {
                return (EnvelopeType.Question, null);
            }

            foreach (string folder in new[] { BusPaths.Jobs(_me.Tenant, machine), BusPaths.Claimed(_me.Tenant, machine), BusPaths.Rejected(_me.Tenant, machine) })
            {
                if (await VerifiedAtAsync(folder, id, ct).ConfigureAwait(false) is { Type: EnvelopeType.Job })
                {
                    return (EnvelopeType.Job, null);
                }
            }

            if (await VerifiedAtAsync(BusPaths.Reports(_me.Tenant, machine), id, ct).ConfigureAwait(false) is { Type: EnvelopeType.Report })
            {
                return (EnvelopeType.Report, null);
            }
        }

        foreach (string folder in new[] { BusPaths.Mandates(_me.Tenant), BusPaths.RevokedMandates(_me.Tenant) })
        {
            if (await VerifiedAtAsync(folder, id, ct).ConfigureAwait(false) is { Type: EnvelopeType.Mandate })
            {
                return (EnvelopeType.Mandate, null);
            }
        }

        foreach ((string path, EnvelopeId decisionId, bool archived) in DecisionFiles())
        {
            if (decisionId == id && await ReadDecisionAsync(path, decisionId, archived, ct).ConfigureAwait(false) is { } decision)
            {
                return (EnvelopeType.Decision, decision.InReplyTo);
            }
        }

        foreach (string month in ArchiveMonths.Folders(_root, _me.Tenant))
        {
            if (await VerifiedAtAsync(month, id, ct).ConfigureAwait(false) is { Type: EnvelopeType.Question or EnvelopeType.Report or EnvelopeType.Job } archived)
            {
                return (archived.Type, null);
            }
        }

        return ReportsAnswering(id).Any() ? (EnvelopeType.Job, null) : null;
    }

    /// <summary>
    /// Spec 64: the id of a job whose file has left the bus — the verified reports answering it (a live one under its folder's machine,
    /// an archived one under its header's writer); the newest by id when they come from one machine.
    /// </summary>
    private async Task<DecisionTarget?> ReportedJobTargetAsync(EnvelopeId id, CancellationToken ct)
    {
        string live = BusPaths.Nodes(_me.Tenant) + "/";
        var answering = new List<(EnvelopeId Report, MachineName From)>();
        foreach ((string path, EnvelopeId reportId) in ReportsAnswering(id))
        {
            (_, Envelope.Envelope? verified) = await SummariseAsync(path, reportId, ct).ConfigureAwait(false);
            if (verified is { Type: EnvelopeType.Report } && verified.Header.Id == reportId
                && (!path.StartsWith(live, StringComparison.Ordinal) || path == BusPaths.EnvelopeFile(BusPaths.Reports(_me.Tenant, verified.Header.From), reportId)))
            {
                answering.Add((reportId, verified.Header.From));
            }
        }

        if (answering.Count == 0)
        {
            return null;
        }

        MachineName[] machines = [.. answering.Select(a => a.From).DistinctBy(m => m.Value).OrderBy(m => m.Value, StringComparer.Ordinal)];
        (EnvelopeId report, MachineName from) = answering.MaxBy(a => a.Report.Value, StringComparer.Ordinal);
        return machines.Length > 1
            ? new DecisionTarget(machines[0], null, null) { ReportsFrom = machines }
            : new DecisionTarget(from, null, null) { Report = report, ReportsFrom = machines };
    }

    /// <summary>Central's live decisions, then every archived file whose header says <c>decision</c>.</summary>
    private IEnumerable<(string Path, EnvelopeId Id, bool Archived)> DecisionFiles()
    {
        foreach ((string path, EnvelopeId id) in Envelopes(BusPaths.Decisions(_me.Tenant, MachineName.Central)))
        {
            yield return (path, id, false);
        }

        foreach (string month in ArchiveMonths.Folders(_root, _me.Tenant))
        {
            foreach ((string path, EnvelopeId id) in Envelopes(month))
            {
                if (EnvelopeParser.PeekHeader(File.ReadAllBytes(BusPaths.Resolve(_root, path)))?.Type == EnvelopeType.Decision)
                {
                    yield return (path, id, true);
                }
            }
        }
    }

    private async Task<DecisionRecord?> ReadDecisionAsync(string path, EnvelopeId id, bool archived, CancellationToken ct)
    {
        (_, Envelope.Envelope? verified) = await SummariseAsync(path, id, ct).ConfigureAwait(false);
        return verified is { Decision: { } fields, Header.InReplyTo: { } inReplyTo } && verified.Header.Id == id && verified.Header.From == MachineName.Central
            ? new DecisionRecord(id, verified.Header.To, verified.Header.Created, inReplyTo, fields, verified.BodyText, archived)
            : null;
    }

    /// <summary>The envelope <paramref name="id"/> in <paramref name="folder"/> when the file exists and verifies under that id.</summary>
    private async Task<Envelope.Envelope?> VerifiedAtAsync(string folder, EnvelopeId id, CancellationToken ct)
    {
        string path = BusPaths.EnvelopeFile(folder, id);
        if (!File.Exists(BusPaths.Resolve(_root, path)))
        {
            return null;
        }

        (_, Envelope.Envelope? verified) = await SummariseAsync(path, id, ct).ConfigureAwait(false);
        return verified is not null && verified.Header.Id == id ? verified : null;
    }
}
