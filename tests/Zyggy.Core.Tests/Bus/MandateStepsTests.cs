using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Bus;

// Spec 70 AC-8 (BR-8): the per-step sums on a ledger built in memory, for the branches the integration test does not reach.
public sealed class MandateStepsTests
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly DateTimeOffset Granted = new(2026, 11, 15, 10, 0, 0, TimeSpan.Zero);

    private static readonly EnvelopeId MandateId = EnvelopeId.New(Granted);

    // AC-8: a step whose newest decision is an escalate waits for the owner.
    [Fact]
    public void Render_NewestStepDecisionEscalate_WaitsForTheOwner()
    {
        // Arrange
        MandateReportEntry verify = Report(1, "s1", "verify", ReportStatus.Done, 0.10m, 60);
        MandateLedger ledger = Ledger([verify], [Decision(2, verify.Id, DecisionKind.Correct, null, DecisionAuthor.Run), Decision(3, verify.Id, DecisionKind.Escalate, null, DecisionAuthor.Node)]);

        // Act
        string text = MandateSteps.Render(ledger);

        // Assert
        text.Should().StartWith("s1  waits for the owner  jobs 1/4 (build 0, prove 0, verify 1, correct 0)  rework 0  timeouts 0  cost 0.10 USD  1 min  interventions 0\n");
    }

    // AC-8: a rejected report and one whose model did not start add no cost, minutes or job without cost; other kinds are listed after the four.
    [Fact]
    public void Render_RejectedAndNoModelReports_NotSummed()
    {
        // Arrange
        MandateReportEntry review = Report(1, "s1", "review", ReportStatus.Done, 1.00m, 120);
        MandateReportEntry rejected = Report(2, "s1", "build", ReportStatus.Rejected, null, 600);
        MandateReportEntry early = Report(3, "s1", "build", ReportStatus.Failed, null, 600) with { ModelStarted = false };
        MandateLedger ledger = Ledger([review, rejected, early], []);

        // Act
        string text = MandateSteps.Render(ledger);

        // Assert
        text.Should().Be(
            "s1  open  jobs 1/4 (build 0, prove 0, verify 0, correct 0, review 1)  rework 0  timeouts 0  cost 1.00 USD  2 min  interventions 0\n"
            + "total  jobs 2/20  rework 0  timeouts 0  cost 1.00 USD  2 min  interventions 0\n");
    }

    // AC-8: a job of a kind outside the list and one without job_type are named after the kinds; a cost keeps two decimals.
    [Fact]
    public void Render_UnknownKindAndNoJobType_ListedLast()
    {
        // Arrange
        MandateReportEntry odd = Report(1, "s1", "survey", ReportStatus.Done, 1.5m, 0);
        MandateReportEntry none = Report(2, "s1", "build", ReportStatus.Done, null, 0) with { JobType = null };
        MandateLedger ledger = Ledger([odd, none], []);

        // Act
        string text = MandateSteps.Render(ledger);

        // Assert
        text.Should().StartWith("s1  open  jobs 2/4 (build 0, prove 0, verify 0, correct 0, other 1, without job_type 1)  rework 0  timeouts 0  cost 1.50 USD, 1 job(s) without cost  0 min  interventions 0\n");
    }

    // AC-8: a timeout report counts as a timeout and adds its minutes.
    [Fact]
    public void Render_TimeoutReport_CountedAsTimeout()
    {
        // Arrange
        MandateReportEntry timeout = Report(1, "s1", "build", ReportStatus.Timeout, null, 7200) with { Reason = "timeout" };
        MandateLedger ledger = Ledger([timeout], []);

        // Act
        string text = MandateSteps.Render(ledger);

        // Assert
        text.Should().StartWith("s1  open  jobs 1/4 (build 1, prove 0, verify 0, correct 0)  rework 0  timeouts 1  cost 0.00 USD, 1 job(s) without cost  120 min  interventions 0\n");
    }

    // AC-8: a ledger whose mandate does not verify is not rendered.
    [Fact]
    public void Render_MandateDoesNotVerify_Throws()
    {
        // Arrange
        MandateLedger ledger = Ledger([], []) with { Mandate = null };

        // Act
        Action act = () => MandateSteps.Render(ledger);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("ledger");
    }

    // AC-8: a null ledger is refused by both entry points.
    [Fact]
    public void RenderAndDecisionsOf_NullLedger_Throw()
    {
        // Act
        Action[] acts = [() => MandateSteps.Render(null!), () => MandateSteps.DecisionsOf(null!, "s1")];

        // Assert
        acts.Should().AllSatisfy(a => a.Should().Throw<ArgumentNullException>());
    }

    // AC-8: a decision's own step wins over the step of the report it replies to; one with neither belongs to no step.
    [Fact]
    public void DecisionsOf_OwnStepOrReportStep_OnlyThoseOfTheStep()
    {
        // Arrange
        MandateReportEntry s1 = Report(1, "s1", "verify", ReportStatus.Done, null, 0);
        DecisionRecord onReport = Decision(2, s1.Id, DecisionKind.Accept, null, DecisionAuthor.Session);
        DecisionRecord ownStep = Decision(3, MandateId, DecisionKind.Next, "s1", DecisionAuthor.Session);
        DecisionRecord otherStep = Decision(4, s1.Id, DecisionKind.Next, "s2", DecisionAuthor.Session);
        DecisionRecord none = Decision(5, MandateId, DecisionKind.Next, null, DecisionAuthor.Session);
        MandateLedger ledger = Ledger([s1], [onReport, ownStep, otherStep, none]);

        // Act
        IReadOnlyList<DecisionRecord> decisions = MandateSteps.DecisionsOf(ledger, "s1");

        // Assert
        decisions.Should().Equal(onReport, ownStep);
    }

    private static MandateReportEntry Report(int minute, string step, string jobType, ReportStatus status, decimal? cost, int seconds) =>
        new(EnvelopeId.New(Granted.AddMinutes(minute)), EnvelopeId.New(Granted.AddMinutes(minute).AddSeconds(-10)), Granted.AddMinutes(minute), status, status == ReportStatus.Done ? null : "claude_error", step, UsageLimit: false, ModelStarted: true, jobType)
        {
            CostUsd = cost,
            DurationSeconds = seconds,
        };

    private static DecisionRecord Decision(int minute, EnvelopeId inReplyTo, DecisionKind kind, string? step, DecisionAuthor by) =>
        new(
            EnvelopeId.New(Granted.AddMinutes(minute).AddSeconds(30)),
            HomeLaptop,
            Granted.AddMinutes(minute).AddSeconds(30),
            inReplyTo,
            new DecisionFields(kind, DecisionBasis.Reported, "nothing to undo", MandateId, Step: step) { By = by },
            "Decided.",
            Archived: false);

    private static MandateLedger Ledger(IReadOnlyList<MandateReportEntry> reports, IReadOnlyList<DecisionRecord> decisions)
    {
        var fields = new MandateFields("calizr", "Build the booking pool", ["Read"], 20, Granted.AddDays(3));
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, MandateId, MachineName.Central, HomeLaptop, Granted), fields);
        return new MandateLedger(MandateId, mandate, true, false, [], reports, null) { Decisions = decisions };
    }
}
