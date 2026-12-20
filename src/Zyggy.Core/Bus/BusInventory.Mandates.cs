using Zyggy.Core.Envelope;
using Zyggy.Core.Runs;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Bus;

/// <content>The read side of the mandate check (deliverable 18): what this checkout says about one mandate.</content>
public sealed partial class BusInventory
{
    private const string UsageLimitBody = "claude_error: rate_limit";

    /// <summary>
    /// Reads everything this checkout holds about the mandate <paramref name="id"/>: its file in <c>mandates/</c> or
    /// <c>mandates/revoked/</c>, the verified jobs carrying its id in every machine's <c>jobs/</c> and <c>jobs/claimed/</c>, the verified
    /// reports carrying its id in every <c>reports/</c> folder and the archive, and the newest <c>resume</c> decision on it. A file that
    /// does not verify is never counted. Central and a node read the same way, each from its own checkout.
    /// </summary>
    /// <param name="id">The mandate's id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The ledger; <see cref="MandateLedger.FilePresent"/> is <see langword="false"/> when no such mandate is on the bus.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="id"/> is null.</exception>
    /// <exception cref="BusBusyException">Another zyggy process held the checkout's write lock for the whole wait.</exception>
    public async Task<MandateLedger> MandateLedgerAsync(EnvelopeId id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(id);
        using IDisposable handle = await LockAsync(ct).ConfigureAwait(false);
        string live = BusPaths.EnvelopeFile(BusPaths.Mandates(_me.Tenant), id);
        string revokedPath = BusPaths.EnvelopeFile(BusPaths.RevokedMandates(_me.Tenant), id);
        bool revoked = File.Exists(BusPaths.Resolve(_root, revokedPath));
        bool present = revoked || File.Exists(BusPaths.Resolve(_root, live));
        Envelope.Envelope? mandate = null;
        if (present)
        {
            (_, Envelope.Envelope? verified) = await SummariseAsync(revoked ? revokedPath : live, id, ct).ConfigureAwait(false);
            mandate = verified is { Type: EnvelopeType.Mandate } && verified.Header.Id == id && verified.Header.From == MachineName.Central ? verified : null;
        }

        // Spec 67, BR-14: a renewal moves the expiry and nothing else, so the ledger holds the jobs, reports and decisions of every
        // mandate this one renews, followed back through `renews`.
        HashSet<EnvelopeId> chain = [id];
        EnvelopeId? previous = mandate?.Mandate?.Renews;
        while (previous is not null && chain.Add(previous))
        {
            previous = (await ReadMandateFileAsync(previous, ct).ConfigureAwait(false))?.Mandate?.Renews;
        }

        var jobs = new List<MandateJobEntry>();
        var reports = new List<MandateReportEntry>();
        var reportFiles = new List<(string Path, EnvelopeId Id)>();
        foreach (MachineName machine in Machines())
        {
            foreach (string folder in new[] { BusPaths.Jobs(_me.Tenant, machine), BusPaths.Claimed(_me.Tenant, machine) })
            {
                foreach ((string path, EnvelopeId jobId) in Envelopes(folder))
                {
                    (_, Envelope.Envelope? job) = await SummariseAsync(path, jobId, ct).ConfigureAwait(false);
                    if (job?.Job is { } fields && fields.Mandate is { } jobMandate && chain.Contains(jobMandate) && job.Header.Id == jobId)
                    {
                        jobs.Add(new MandateJobEntry(jobId, job.Header.Created, fields.Step, fields.JobType));
                    }
                }
            }

            reportFiles.AddRange(Envelopes(BusPaths.Reports(_me.Tenant, machine)));
        }

        foreach (string month in ArchiveMonths.Folders(_root, _me.Tenant))
        {
            reportFiles.AddRange(Envelopes(month));
        }

        foreach ((string path, EnvelopeId reportId) in reportFiles)
        {
            if (EnvelopeParser.PeekHeader(await File.ReadAllBytesAsync(BusPaths.Resolve(_root, path), ct).ConfigureAwait(false))?.Type != EnvelopeType.Report)
            {
                continue;
            }

            (_, Envelope.Envelope? report) = await SummariseAsync(path, reportId, ct).ConfigureAwait(false);
            if (report?.Report is { } fields && fields.Mandate is { } reportMandate && chain.Contains(reportMandate) && report.Header.Id == reportId && report.Header.InReplyTo is { } job)
            {
                bool usageLimit = fields.Status == ReportStatus.Failed
                    && fields.Reason == RunFailureReasonWire.ToWire(RunFailureReason.ClaudeError)
                    && report.BodyText.StartsWith(UsageLimitBody, StringComparison.Ordinal);
                bool modelStarted = fields.Model is not null || fields.NumTurns is not null;
                reports.Add(new MandateReportEntry(reportId, job, report.Header.Created, fields.Status, fields.Reason, fields.Step, usageLimit, modelStarted, fields.JobType, fields.FilesChanged is { Count: > 0 })
                {
                    WorkDone = fields.WorkStatus == ReportStatus.Done,
                    CostUsd = fields.CostUsd,
                    DurationSeconds = fields.DurationSeconds,
                });
            }
        }

        DateTimeOffset? resumed = null;
        var decisions = new List<DecisionRecord>();
        foreach ((string path, EnvelopeId decisionId, bool archived) in DecisionFiles())
        {
            if (await ReadDecisionAsync(path, decisionId, archived, ct).ConfigureAwait(false) is { } decision)
            {
                decisions.Add(decision);
                if (decision is { Fields.Kind: DecisionKind.Resume } && decision.InReplyTo is { } resumedMandate && chain.Contains(resumedMandate) && (resumed is null || decision.Created > resumed))
                {
                    resumed = decision.Created;
                }
            }
        }

        // Spec 67, BR-12: the mandate's provisional decisions, the ones no accept or correct has closed, and the newest revert.
        DecisionRecord[] provisional = [.. decisions.Where(d => d.Fields.Provisional && d.Fields.Mandate is { } decided && chain.Contains(decided)).OrderBy(d => d.Id.Value, StringComparer.Ordinal)];
        DecisionRecord[] closings = [.. decisions.Where(d => d.Fields.Kind is DecisionKind.Accept or DecisionKind.Correct && !d.Fields.Provisional && provisional.Any(p => p.Id == d.InReplyTo))];
        DateTimeOffset? reverted = closings.Where(c => c.Fields.Kind == DecisionKind.Correct).Select(c => (DateTimeOffset?)c.Created).Max();

        // Spec 70, BR-7: the mandate's decisions — by their mandate field, or replying to the mandate, one of its jobs or reports.
        HashSet<EnvelopeId> under = [.. chain, .. jobs.Select(j => j.Id), .. reports.Select(r => r.Id), .. reports.Select(r => r.Job)];
        return Ledger(id, mandate, present, revoked, jobs, reports, resumed) with
        {
            OpenProvisional = [.. provisional.Where(p => !closings.Any(c => c.InReplyTo == p.Id))],
            Reverted = reverted,
            Chain = chain,
            Decisions = [.. decisions.Where(d => (d.Fields.Mandate is { } m && chain.Contains(m)) || under.Contains(d.InReplyTo)).OrderBy(d => d.Id.Value, StringComparer.Ordinal)],
        };
    }

    /// <summary>Every mandate this checkout holds, live and revoked, oldest first, each as its <see cref="MandateLedger"/> (<c>zyggy mandate show</c>).</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The ledgers.</returns>
    /// <exception cref="BusBusyException">Another zyggy process held the checkout's write lock for the whole wait.</exception>
    public async Task<IReadOnlyList<MandateLedger>> MandatesAsync(CancellationToken ct)
    {
        EnvelopeId[] ids;
        using (await LockAsync(ct).ConfigureAwait(false))
        {
            ids = [.. Envelopes(BusPaths.Mandates(_me.Tenant)).Concat(Envelopes(BusPaths.RevokedMandates(_me.Tenant)))
                .Select(f => f.Id).Distinct().OrderBy(i => i.Value, StringComparer.Ordinal)];
        }

        var ledgers = new List<MandateLedger>(ids.Length);
        foreach (EnvelopeId id in ids)
        {
            ledgers.Add(await MandateLedgerAsync(id, ct).ConfigureAwait(false));
        }

        return ledgers;
    }

    /// <summary>
    /// The capabilities <paramref name="machine"/>'s registry file lists in this checkout; empty when the file is absent or does not
    /// parse (deliverable 18: a submit under a mandate needs the target's <c>supervision</c> capability).
    /// </summary>
    internal async Task<IReadOnlyList<string>> CapabilitiesAsync(MachineName machine, CancellationToken ct)
    {
        using IDisposable handle = await LockAsync(ct).ConfigureAwait(false);
        string path = BusPaths.Resolve(_root, BusPaths.Registry(_me.Tenant, machine));
        if (!File.Exists(path))
        {
            return [];
        }

        Registry.RegistryParse parsed = Registry.RegistryDocument.Parse(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false));
        return parsed.Document is { } document && document.Machine == machine && document.Tenant == _me.Tenant ? document.Capabilities : [];
    }

    // The verified mandate file of `id`, live or revoked; null when absent or not a mandate of Central. The caller holds the lock.
    private async Task<Envelope.Envelope?> ReadMandateFileAsync(EnvelopeId id, CancellationToken ct)
    {
        string live = BusPaths.EnvelopeFile(BusPaths.Mandates(_me.Tenant), id);
        string revokedPath = BusPaths.EnvelopeFile(BusPaths.RevokedMandates(_me.Tenant), id);
        string? path = File.Exists(BusPaths.Resolve(_root, revokedPath)) ? revokedPath : File.Exists(BusPaths.Resolve(_root, live)) ? live : null;
        if (path is null)
        {
            return null;
        }

        (_, Envelope.Envelope? verified) = await SummariseAsync(path, id, ct).ConfigureAwait(false);
        return verified is { Type: EnvelopeType.Mandate } && verified.Header.Id == id && verified.Header.From == MachineName.Central ? verified : null;
    }

    private static MandateLedger Ledger(
        EnvelopeId id,
        Envelope.Envelope? mandate,
        bool present,
        bool revoked,
        List<MandateJobEntry> jobs,
        List<MandateReportEntry> reports,
        DateTimeOffset? resumed) =>
        new(
            id,
            mandate,
            present,
            revoked,
            [.. jobs.OrderBy(j => j.Id.Value, StringComparer.Ordinal)],
            [.. reports.OrderBy(r => r.Id.Value, StringComparer.Ordinal)],
            resumed);
}
