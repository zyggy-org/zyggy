using System.Globalization;
using System.Text;

using Zyggy.Core.Envelope;
using Zyggy.Core.Runs;

namespace Zyggy.Core.Bus;

/// <summary>
/// Spec 70, BR-8: what each step of a mandate cost, read from its ledger (<c>zyggy mandate steps</c>). Pure: it reads the ledger only.
/// </summary>
internal static class MandateSteps
{
    private static readonly string[] Always =
        [.. new[] { MandateJobKind.Build, MandateJobKind.Prove, MandateJobKind.Verify, MandateJobKind.Correct }.Select(EnvelopeWire.ToWire)];

    private static readonly string[] Others =
        [.. new[] { MandateJobKind.Review, MandateJobKind.Merge, MandateJobKind.Release, MandateJobKind.Deploy, MandateJobKind.Brief }.Select(EnvelopeWire.ToWire)];

    /// <summary>
    /// The decisions of <paramref name="step"/> (BR-8): the mandate's decisions that carry the step in their own <c>step</c> field, else
    /// those that reply to a report of the step.
    /// </summary>
    internal static IReadOnlyList<DecisionRecord> DecisionsOf(MandateLedger ledger, string step)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        return
        [
            .. ledger.Decisions.Where(d => d.Fields.Step is { } own
                ? string.Equals(own, step, StringComparison.Ordinal)
                : ledger.Reports.Any(r => r.Id == d.InReplyTo && string.Equals(r.Step, step, StringComparison.Ordinal))),
        ];
    }

    /// <summary>Renders the lines of <c>zyggy mandate steps</c>: one per step label, oldest first, then the total and, when some predate the field, the decisions without a writer.</summary>
    internal static string Render(MandateLedger ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        MandateFields fields = ledger.Mandate?.Mandate ?? throw new ArgumentException("The mandate does not verify.", nameof(ledger));
        string[] steps = [.. ledger.Counted.Where(j => j.Step is not null).Select(j => j.Step!).Distinct(StringComparer.Ordinal)];
        var sb = new StringBuilder();
        var total = new Sum();
        foreach (string step in steps)
        {
            MandateJobEntry[] jobs = [.. ledger.CountedForStep(step)];
            DecisionRecord[] decisions = [.. DecisionsOf(ledger, step)];
            var sum = Sum.Of(ledger, step, jobs, decisions);
            total.Add(sum);
            DecisionKind? newest = decisions.Length == 0 ? null : decisions.OrderBy(d => d.Created).ThenBy(d => d.Id.Value, StringComparer.Ordinal).Last().Fields.Kind;
            string state = newest switch
            {
                DecisionKind.Accept => "accepted",
                DecisionKind.Escalate => "waits for the owner",
                _ => "open",
            };
            sb.Append(step).Append("  ").Append(state)
                .Append("  jobs ").Append(Number(jobs.Length)).Append('/').Append(Number(fields.MaxJobsPerStep))
                .Append(" (").AppendJoin(", ", PerKind(jobs)).Append(')')
                .Append(sum.Tail()).Append('\n');
        }

        sb.Append("total  jobs ").Append(Number(ledger.Counted.Count)).Append('/').Append(Number(fields.MaxJobs)).Append(total.Tail()).Append('\n');
        int unwritten = ledger.Decisions.Count(d => d.Fields.By is null);
        if (unwritten > 0)
        {
            sb.Append("decisions without a writer: ").Append(Number(unwritten)).Append('\n');
        }

        return sb.ToString();
    }

    private static IEnumerable<string> PerKind(MandateJobEntry[] jobs)
    {
        foreach (string kind in Always)
        {
            yield return kind + " " + Number(jobs.Count(j => j.JobType == kind));
        }

        foreach (string kind in Others)
        {
            if (jobs.Count(j => j.JobType == kind) is var n and > 0)
            {
                yield return kind + " " + Number(n);
            }
        }

        if (jobs.Count(j => j.JobType is { } t && !Always.Contains(t) && !Others.Contains(t)) is var other and > 0)
        {
            yield return "other " + Number(other);
        }

        if (jobs.Count(j => j.JobType is null) is var none and > 0)
        {
            yield return "without job_type " + Number(none);
        }
    }

    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

    private sealed class Sum
    {
        public int Rework { get; private set; }

        public int Timeouts { get; private set; }

        public decimal Cost { get; private set; }

        public int WithoutCost { get; private set; }

        public int Seconds { get; private set; }

        public int Interventions { get; private set; }

        public static Sum Of(MandateLedger ledger, string step, MandateJobEntry[] jobs, DecisionRecord[] decisions)
        {
            string correct = EnvelopeWire.ToWire(MandateJobKind.Correct);
            string timeout = RunFailureReasonWire.ToWire(RunFailureReason.Timeout);
            MandateReportEntry[] reports = [.. ledger.Reports.Where(r => string.Equals(r.Step, step, StringComparison.Ordinal) && r.ModelStarted && r.Status != ReportStatus.Rejected)];
            return new Sum
            {
                Rework = jobs.Count(j => j.JobType == correct),
                Timeouts = reports.Count(r => r.Status == ReportStatus.Timeout || string.Equals(r.Reason, timeout, StringComparison.Ordinal)),
                Cost = reports.Sum(r => r.CostUsd ?? 0m),
                WithoutCost = reports.Count(r => r.CostUsd is null),
                Seconds = reports.Sum(r => r.DurationSeconds ?? 0),
                Interventions = decisions.Count(d => d.Fields.By == DecisionAuthor.Session),
            };
        }

        public void Add(Sum other)
        {
            Rework += other.Rework;
            Timeouts += other.Timeouts;
            Cost += other.Cost;
            WithoutCost += other.WithoutCost;
            Seconds += other.Seconds;
            Interventions += other.Interventions;
        }

        public string Tail() =>
            "  rework " + Number(Rework)
            + "  timeouts " + Number(Timeouts)
            + "  cost " + Cost.ToString("0.00", CultureInfo.InvariantCulture) + " USD"
            + (WithoutCost > 0 ? ", " + Number(WithoutCost) + " job(s) without cost" : string.Empty)
            + "  " + Number(Seconds / 60) + " min"
            + "  interventions " + Number(Interventions);
    }
}
