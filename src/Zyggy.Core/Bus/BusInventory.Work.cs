using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Bus;

/// <content>The read side of <c>zyggy work</c> (deliverable 18): live sessions and open jobs per machine, over the same checkout.</content>
public sealed partial class BusInventory
{
    private static readonly TimeSpan WorkingFor = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan SilentAfter = TimeSpan.FromMinutes(60);

    /// <summary>
    /// What every machine of the tenant is doing: the sessions whose status verifies and was written by the folder's machine to
    /// Central (waiting for Central while an open question names them), the open questions, the jobs without a report, and the
    /// newest report. A status that fails is counted, never shown, and so is a progress file that is not accepted (deliverable 65, BR-6).
    /// </summary>
    /// <param name="workMachines">Machines whose statuses are returned with the four fixed fields only (founding spec §8).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The board.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="workMachines"/> is null.</exception>
    /// <exception cref="BusBusyException">Another zyggy process held the checkout's write lock for the whole wait.</exception>
    public async Task<WorkBoard> WorkAsync(IReadOnlyCollection<MachineName> workMachines, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(workMachines);
        using IDisposable handle = await LockAsync(ct).ConfigureAwait(false);
        DateTimeOffset now = _clock.GetUtcNow();
        var machines = new List<MachineWork>();
        int notShown = 0;

        // Spec 62 slice 5 (e): Central archives reports within seconds, so a machine's last report is looked for in the archive too.
        var archived = new List<(string Path, EnvelopeId Id, MachineName? From)>();
        foreach (string month in ArchiveMonths.Folders(_root, _me.Tenant))
        {
            foreach ((string path, EnvelopeId id) in Envelopes(month))
            {
                PeekedHeader? peeked = EnvelopeParser.PeekHeader(File.ReadAllBytes(BusPaths.Resolve(_root, path)));
                if (peeked?.Type == EnvelopeType.Report)
                {
                    archived.Add((path, id, peeked.From));
                }
            }
        }

        foreach (MachineName machine in Machines())
        {
            // An answered question left the folder in its decision's commit, so what is here is open; one that does not verify, or
            // that another machine wrote, is the auditor's business and makes nobody wait.
            var questions = new List<WorkQuestion>();
            foreach ((string path, EnvelopeId id) in Envelopes(BusPaths.Questions(_me.Tenant, machine)).OrderBy(e => e.Id.Value, StringComparer.Ordinal))
            {
                (_, Envelope.Envelope? verified) = await SummariseAsync(path, id, ct).ConfigureAwait(false);
                if (verified?.Question is { } question && verified.Header.From == machine && verified.Header.Id == id)
                {
                    questions.Add(new WorkQuestion(id, question.Project, question.Session, question.Job, verified.Header.Created));
                }
            }

            var sessions = new List<WorkSession>();
            foreach ((string path, EnvelopeId id) in Envelopes(BusPaths.Status(_me.Tenant, machine)))
            {
                (_, Envelope.Envelope? verified) = await SummariseAsync(path, id, ct).ConfigureAwait(false);
                if (verified?.Status is not { } status || verified.Header.From != machine || verified.Header.To != MachineName.Central || verified.Header.Id != id)
                {
                    notShown++;
                    continue;
                }

                StatusFields shown = workMachines.Contains(machine) ? new StatusFields(status.Project, status.Session, status.Since, status.Activity) : status;
                bool waiting = questions.Any(q => q.Session == status.Session);
                sessions.Add(new WorkSession(waiting ? SessionActivity.WaitingForCentral : Classify(now, verified.Header.Created, status.Activity), shown));
            }

            var jobs = new List<WorkJob>();
            HashSet<string> withdrawn = WithdrawnIdsAt(machine);
            foreach ((string folder, bool claimed) in new[] { (BusPaths.Claimed(_me.Tenant, machine), true), (BusPaths.Jobs(_me.Tenant, machine), false) })
            {
                foreach ((string path, EnvelopeId id) in Envelopes(folder).OrderBy(e => e.Id.Value, StringComparer.Ordinal))
                {
                    (EnvelopeSummary summary, _) = await SummariseAsync(path, id, ct).ConfigureAwait(false);

                    // Deliverable 65 slice 3: a claimed job carries its holder's newest accepted record (BR-6), facts and lines.
                    jobs.Add(new WorkJob(id, summary.Verified ? summary.Project : null, claimed, id.Timestamp)
                    {
                        WithdrawalRequested = claimed && withdrawn.Contains(id.Value),
                        Progress = claimed ? await ProgressOfAsync(id, machine, ct).ConfigureAwait(false) : null,
                    });
                }
            }

            notShown += await ProgressNotShownAsync(machine, ct).ConfigureAwait(false);
            EnvelopeSummary? lastReport = await LastReportAsync(machine, archived, ct).ConfigureAwait(false);
            if (sessions.Count > 0 || jobs.Count > 0 || questions.Count > 0 || lastReport is not null)
            {
                machines.Add(new MachineWork(machine, [.. sessions.OrderByDescending(s => s.Status.Activity)], jobs, lastReport) { Questions = questions });
            }
        }

        return new WorkBoard(now, machines, notShown);
    }

    /// <summary>
    /// Deliverable 65 (BR-6): how many files of <paramref name="machine"/>'s <c>progress/</c> are not accepted: one that does not verify, is
    /// not a <c>progress</c> envelope, is not named after its id, was written by another machine, or is about a job <paramref name="machine"/>
    /// does not hold claimed.
    /// </summary>
    private async Task<int> ProgressNotShownAsync(MachineName machine, CancellationToken ct)
    {
        HashSet<EnvelopeId> claimed = [.. Envelopes(BusPaths.Claimed(_me.Tenant, machine)).Select(e => e.Id)];
        int notShown = 0;
        foreach ((string path, EnvelopeId id) in Envelopes(BusPaths.Progress(_me.Tenant, machine)))
        {
            byte[] bytes = await File.ReadAllBytesAsync(BusPaths.Resolve(_root, path), ct).ConfigureAwait(false);
            if (await AcceptedProgressAsync(bytes, id, machine, ct).ConfigureAwait(false) is not { Header.InReplyTo: { } job } || !claimed.Contains(job))
            {
                notShown++;
            }
        }

        return notShown;
    }

    /// <summary>
    /// Spec 62 slice 5 (AC-10): the newest verified report sent by <paramref name="machine"/>, across its live <c>reports/</c> folder and
    /// the archived reports whose header names it, by id; candidates are verified newest first and the first that verifies is the answer.
    /// </summary>
    private async Task<EnvelopeSummary?> LastReportAsync(MachineName machine, List<(string Path, EnvelopeId Id, MachineName? From)> archived, CancellationToken ct)
    {
        IEnumerable<(string Path, EnvelopeId Id)> candidates = Envelopes(BusPaths.Reports(_me.Tenant, machine))
            .Concat(archived.Where(a => a.From == machine).Select(a => (a.Path, a.Id)));
        foreach ((string path, EnvelopeId id) in candidates.OrderByDescending(c => c.Id.Value, StringComparer.Ordinal))
        {
            (EnvelopeSummary summary, Envelope.Envelope? verified) = await SummariseAsync(path, id, ct).ConfigureAwait(false);
            if (verified?.Type == EnvelopeType.Report && verified.Header.From == machine)
            {
                return summary;
            }
        }

        return null;
    }

    /// <summary>Silent when the status file is 60 minutes old or more; otherwise working while the last turn ended less than 10 minutes ago, else idle.</summary>
    internal static SessionActivity Classify(DateTimeOffset now, DateTimeOffset written, DateTimeOffset activity) =>
        now - written >= SilentAfter ? SessionActivity.Silent
        : now - activity < WorkingFor ? SessionActivity.Working
        : SessionActivity.Idle;
}
