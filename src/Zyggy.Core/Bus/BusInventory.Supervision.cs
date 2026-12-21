using Zyggy.Core.Envelope;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Bus;

/// <content>The read side of the supervisor wake (deliverable 18, "The supervisor run").</content>
public sealed partial class BusInventory
{
    /// <summary>
    /// The events this checkout holds for a supervisor run: every verified question to Central in its writer's own <c>questions/</c>
    /// folder, and every verified report to Central, with or without a mandate (spec 59 slice 10), in its writer's <c>reports/</c> folder
    /// or in the archive (Central's pickup archives such a report before the wake looks). Each with its mandate's state at <paramref name="now"/> and
    /// whether a decision of Central already replies to it. Read from the bus only, so a restart sees the same events.
    /// </summary>
    internal async Task<IReadOnlyList<SupervisorEvent>> SupervisorEventsAsync(DateTimeOffset now, CancellationToken ct)
    {
        var found = new List<(EnvelopeId Id, SupervisorEventKind Kind, MachineName Machine, EnvelopeId? Mandate)>();
        var memory = new HashSet<string>(StringComparer.Ordinal);
        var handled = new HashSet<string>(StringComparer.Ordinal);
        using (await LockAsync(ct).ConfigureAwait(false))
        {
            var reportFiles = new List<(string Path, EnvelopeId Id, MachineName? Folder)>();
            foreach (MachineName machine in Machines())
            {
                foreach ((string path, EnvelopeId id) in Envelopes(BusPaths.Questions(_me.Tenant, machine)))
                {
                    if (await VerifiedForCentralAsync(path, id, machine, ct).ConfigureAwait(false) is { Question: { } question })
                    {
                        found.Add((id, SupervisorEventKind.Question, machine, null));
                        if (question.IsMemory)
                        {
                            memory.Add(id.Value);
                        }
                    }
                }

                reportFiles.AddRange(Envelopes(BusPaths.Reports(_me.Tenant, machine)).Select(f => (f.Path, f.Id, (MachineName?)machine)));
            }

            foreach (string month in ArchiveMonths.Folders(_root, _me.Tenant))
            {
                reportFiles.AddRange(Envelopes(month).Select(f => (f.Path, f.Id, (MachineName?)null)));
            }

            foreach ((string path, EnvelopeId id, MachineName? folder) in reportFiles)
            {
                if (EnvelopeParser.PeekHeader(await File.ReadAllBytesAsync(BusPaths.Resolve(_root, path), ct).ConfigureAwait(false))?.Type == EnvelopeType.Report
                    && await VerifiedForCentralAsync(path, id, folder, ct).ConfigureAwait(false) is { Report: { } fields } report)
                {
                    // Spec 59 slice 10: a report without a mandate is an event too (Central is told of it); it never starts a run.
                    found.Add((id, SupervisorEventKind.Report, report.Header.From, fields.Mandate));
                }
            }

            foreach ((string path, EnvelopeId id, bool archived) in DecisionFiles())
            {
                if (await ReadDecisionAsync(path, id, archived, ct).ConfigureAwait(false) is { } decision)
                {
                    handled.Add(decision.InReplyTo.Value);
                }
            }
        }

        // The ledger takes the lock itself; read each mandate once, after it is released.
        var states = new Dictionary<string, MandateState>(StringComparer.Ordinal);
        foreach (EnvelopeId mandate in found.Where(f => f.Mandate is not null).Select(f => f.Mandate!).DistinctBy(m => m.Value))
        {
            states[mandate.Value] = (await MandateLedgerAsync(mandate, ct).ConfigureAwait(false)).StateAt(now);
        }

        // Spec 70, BR-7: the newest decision of every idle mandate is an event of kind decision; it is handled once a newer decision
        // or a job after it exists, and then the mandate is no longer idle, so an idle mandate's event is never handled.
        var idle = new List<(EnvelopeId Id, SupervisorEventKind Kind, MachineName Machine, EnvelopeId? Mandate)>();
        foreach (MandateLedger ledger in await MandatesAsync(ct).ConfigureAwait(false))
        {
            if (ledger.Mandate is { } mandate && MandateRules.IdleDecision(ledger, now) is { } decision)
            {
                idle.Add((decision.Id, SupervisorEventKind.Decision, mandate.Header.To, ledger.Id));
                states[ledger.Id.Value] = MandateState.Active;
            }
        }

        return [.. found
            .Concat(idle)
            .OrderBy(f => f.Id.Value, StringComparer.Ordinal)
            .Select(f => new SupervisorEvent(f.Id, f.Kind, f.Machine, f.Mandate, f.Mandate is null ? null : states[f.Mandate.Value], f.Kind != SupervisorEventKind.Decision && handled.Contains(f.Id.Value)) { Memory = memory.Contains(f.Id.Value) })];
    }

    /// <summary>
    /// Deliverable 65 slice 4, what the watch of Central's session reads in one pass: the claimed jobs Central sent with their holder's
    /// accepted record (BR-6; a job without one is left out), the verified reports to Central under a mandate, and Central's decisions under
    /// a mandate — by their <c>mandate</c> field, or by replying to a mandate's id, or to a job or report of one — each with the machine its
    /// mandate is for, <see langword="null"/> when the mandate file is gone or does not verify. Ids, kinds, names, numbers and times only.
    /// </summary>
    internal async Task<JobWatchInput> JobWatchAsync(CancellationToken ct)
    {
        var running = new List<WatchedJob>();
        var reports = new List<WatchedReport>();
        var decided = new List<DecisionRecord>();
        var mandateOf = new Dictionary<EnvelopeId, EnvelopeId>();
        var mandateFor = new Dictionary<EnvelopeId, MachineName?>();
        var live = new List<EnvelopeId>();
        using (await LockAsync(ct).ConfigureAwait(false))
        {
            foreach (string folder in new[] { BusPaths.Mandates(_me.Tenant), BusPaths.RevokedMandates(_me.Tenant) })
            {
                foreach ((string path, EnvelopeId id) in Envelopes(folder))
                {
                    (_, Envelope.Envelope? mandate) = await SummariseAsync(path, id, ct).ConfigureAwait(false);
                    bool verified = mandate is { Type: EnvelopeType.Mandate } && mandate.Header.Id == id && mandate.Header.From == MachineName.Central;
                    mandateFor[id] = verified ? mandate!.Header.To : mandateFor.GetValueOrDefault(id);
                    if (verified && folder == BusPaths.Mandates(_me.Tenant))
                    {
                        live.Add(id);
                    }
                }
            }

            var reportFiles = new List<(string Path, EnvelopeId Id, MachineName? Folder)>();
            foreach (MachineName machine in Machines())
            {
                foreach ((string folder, bool claimed) in new[] { (BusPaths.Jobs(_me.Tenant, machine), false), (BusPaths.Claimed(_me.Tenant, machine), true) })
                {
                    foreach ((string path, EnvelopeId id) in Envelopes(folder))
                    {
                        (_, Envelope.Envelope? job) = await SummariseAsync(path, id, ct).ConfigureAwait(false);
                        if (job?.Job is not { } fields || job.Header.Id != id || job.Header.To != machine)
                        {
                            continue;
                        }

                        if (fields.Mandate is { } mandate)
                        {
                            mandateOf[id] = mandate;
                        }

                        if (claimed && job.Header.From == MachineName.Central
                            && await ProgressOfAsync(id, machine, ct).ConfigureAwait(false) is { Progress: { } record } progress)
                        {
                            // Spec 67 BR-5: the project and the newest step line (compared, never told) go with the record.
                            var newestStep = ProgressRules.Lines(progress.BodyText).LastOrDefault(l => l.Kind == "step");
                            running.Add(new WatchedJob(id, machine, progress.Header.Created, record)
                            {
                                Project = fields.Project,
                                NewestStep = newestStep.Kind is null ? null : newestStep.Time + " " + newestStep.Text,
                            });
                        }
                    }
                }

                reportFiles.AddRange(Envelopes(BusPaths.Reports(_me.Tenant, machine)).Select(f => (f.Path, f.Id, (MachineName?)machine)));
            }

            foreach (string month in ArchiveMonths.Folders(_root, _me.Tenant))
            {
                reportFiles.AddRange(Envelopes(month).Select(f => (f.Path, f.Id, (MachineName?)null)));
            }

            foreach ((string path, EnvelopeId id, MachineName? folder) in reportFiles)
            {
                if (EnvelopeParser.PeekHeader(await File.ReadAllBytesAsync(BusPaths.Resolve(_root, path), ct).ConfigureAwait(false))?.Type == EnvelopeType.Report
                    && await VerifiedForCentralAsync(path, id, folder, ct).ConfigureAwait(false) is { Report: { Mandate: { } mandate } fields, Header.InReplyTo: { } job } report)
                {
                    mandateOf[id] = mandate;
                    mandateOf.TryAdd(job, mandate);
                    reports.Add(new WatchedReport(id, job, report.Header.From, fields.Status, fields.Reason, WorkStatusWording.For(fields, report.BodyText)));
                }
            }

            foreach ((string path, EnvelopeId id, bool archived) in DecisionFiles())
            {
                if (await ReadDecisionAsync(path, id, archived, ct).ConfigureAwait(false) is { } decision)
                {
                    decided.Add(decision);
                }
            }
        }

        var decisions = new List<WatchedDecision>();
        foreach (DecisionRecord decision in decided.Where(d => d.Fields.Kind != DecisionKind.Resume))
        {
            EnvelopeId? mandate = decision.Fields.Mandate
                ?? (mandateFor.ContainsKey(decision.InReplyTo) ? decision.InReplyTo : mandateOf.GetValueOrDefault(decision.InReplyTo));
            if (mandate is not null)
            {
                decisions.Add(new WatchedDecision(decision.Id, decision.Created, decision.Fields.Kind, decision.Fields.Basis, mandate, mandateFor.GetValueOrDefault(mandate), decision.InReplyTo));
            }
        }

        // Spec 67, BR-14: the live mandates, each with the jobs it has used, so the watch can tell one nearing its expiry.
        var mandates = new List<WatchedMandate>();
        foreach (EnvelopeId id in live)
        {
            MandateLedger ledger = await MandateLedgerAsync(id, ct).ConfigureAwait(false);
            if (ledger is { Revoked: false, Mandate: { Mandate: { } fields } envelope })
            {
                mandates.Add(new WatchedMandate(id, envelope.Header.To, fields.Project, fields.Expires, ledger.Counted.Count, fields.MaxJobs));
            }
        }

        return new JobWatchInput(running, reports, decisions) { Mandates = mandates };
    }

    /// <summary>
    /// What waits for the owner (deliverable 18, "Waiting list"), oldest first: an event whose newest decision is <c>escalate</c>, and a
    /// paused mandate. Ids, kinds and names only; an item of a work machine names no project.
    /// </summary>
    /// <param name="workMachines">The machines in <c>supervision.workMachines</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The items.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="workMachines"/> is null.</exception>
    /// <exception cref="BusBusyException">Another zyggy process held the checkout's write lock for the whole wait.</exception>
    public async Task<IReadOnlyList<OwnerItem>> WaitingAsync(IReadOnlyList<MachineName> workMachines, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(workMachines);

        // Each read takes the lock itself; the report ids decide whether an escalated event is a report or a question.
        IReadOnlyList<DecisionRecord> decisions = await DecisionsAsync(null, null, ct).ConfigureAwait(false);
        IReadOnlyList<MandateLedger> ledgers = await MandatesAsync(ct).ConfigureAwait(false);
        var reports = new HashSet<EnvelopeId>();
        var memory = new HashSet<EnvelopeId>();
        using (await LockAsync(ct).ConfigureAwait(false))
        {
            foreach (MachineName machine in Machines())
            {
                reports.UnionWith(Envelopes(BusPaths.Reports(_me.Tenant, machine)).Select(f => f.Id));
                foreach ((string path, EnvelopeId id) in Envelopes(BusPaths.Questions(_me.Tenant, machine)))
                {
                    await NoteMemoryQuestionAsync(path, id, memory, ct).ConfigureAwait(false);
                }
            }

            foreach (string month in ArchiveMonths.Folders(_root, _me.Tenant))
            {
                foreach ((string path, EnvelopeId id) in Envelopes(month))
                {
                    EnvelopeType? type = EnvelopeParser.PeekHeader(await File.ReadAllBytesAsync(BusPaths.Resolve(_root, path), ct).ConfigureAwait(false))?.Type;
                    if (type == EnvelopeType.Report)
                    {
                        reports.Add(id);
                    }
                    else if (type == EnvelopeType.Question)
                    {
                        await NoteMemoryQuestionAsync(path, id, memory, ct).ConfigureAwait(false);
                    }
                }
            }
        }

        // Deliverable 48: a memory question never waits for the owner, so it is never on the waiting list.
        return [.. OwnerView.Items(decisions, ledgers, reports, workMachines.Contains).Where(item => !memory.Contains(item.Id))];
    }

    private async Task NoteMemoryQuestionAsync(string path, EnvelopeId id, HashSet<EnvelopeId> memory, CancellationToken ct)
    {
        if (await VerifiedForCentralAsync(path, id, null, ct).ConfigureAwait(false) is { Question.IsMemory: true })
        {
            memory.Add(id);
        }
    }

    /// <summary>
    /// The envelope at <paramref name="path"/> when it verifies under its own id, is addressed to Central and, when
    /// <paramref name="folder"/> is given, was written by the machine whose folder holds it.
    /// </summary>
    private async Task<Envelope.Envelope?> VerifiedForCentralAsync(string path, EnvelopeId id, MachineName? folder, CancellationToken ct)
    {
        (_, Envelope.Envelope? verified) = await SummariseAsync(path, id, ct).ConfigureAwait(false);
        return verified is not null
            && verified.Header.Id == id
            && verified.Header.To == MachineName.Central
            && (folder is null || verified.Header.From == folder)
            ? verified
            : null;
    }
}
