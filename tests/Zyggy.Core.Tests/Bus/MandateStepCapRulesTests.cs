using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Bus;

// Spec 70 AC-9, AC-14 (BR-9): the stuck rule, merge left out of the step count, and the escalate's text, on a ledger built in memory.
// The mandate's cap is 2 jobs per step; step s1 has a build report and a verify report. Now is 2026-11-15 12:00 UTC.
public sealed class MandateStepCapRulesTests
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly DateTimeOffset Granted = new(2026, 11, 15, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Now = Granted.AddHours(2);

    private static readonly EnvelopeId MandateId = EnvelopeId.New(Granted);

    private static readonly MandateReportEntry Build = Report(-50, "build");

    private static readonly MandateReportEntry Verify = Report(-40, "verify");

    // AC-14: a merge job is not counted toward its step; build and verify are.
    [Fact]
    public void CountedForStep_BuildVerifyMerge_MergeLeftOut()
    {
        // Arrange
        MandateLedger ledger = Ledger([Build, Verify, Report(-30, "merge")], []);

        // Act
        IReadOnlyList<MandateJobEntry> counted = ledger.CountedForStep("s1");

        // Assert
        counted.Select(j => j.JobType).Should().Equal("build", "verify");
    }

    // AC-14: the merge still counts in the mandate's total.
    [Fact]
    public void Counted_BuildVerifyMerge_MergeInTheTotal()
    {
        // Arrange
        MandateLedger ledger = Ledger([Build, Verify, Report(-30, "merge")], []);

        // Act
        int total = ledger.Counted.Count;

        // Assert
        total.Should().Be(3);
    }

    // AC-14: a merge job for a step at its cap passes the node's own check (the same rule as Central's).
    [Fact]
    public void CheckJob_MergeForAStepAtItsCap_Allowed()
    {
        // Arrange
        MandateLedger ledger = Ledger([Build, Verify], [], grants: [MandateGrant.Accept, MandateGrant.Merge]);
        var job = Model.CreateJob(
            new EnvelopeHeader(Acme, EnvelopeId.New(Now), MachineName.Central, HomeLaptop, Now),
            new JobFields("calizr", Mandate: MandateId, Step: "s1", JobType: "merge", AllowedTools: ["Read"], Worktree: true),
            "Merge.\n"u8.ToArray());

        // Act
        MandateVerdict verdict = MandateRules.CheckIntake(ledger, job, HomeLaptop, Now);

        // Assert
        verdict.Should().Be(MandateVerdict.Ok);
    }

    // AC-9: at the cap, every report decided, the newest decision a correct or a next: stuck.
    [Theory]
    [InlineData(DecisionKind.Correct)]
    [InlineData(DecisionKind.Next)]
    public void StuckSteps_AtTheCapNewestDecisionNotAcceptOrEscalate_TheStep(DecisionKind kind)
    {
        // Arrange
        MandateLedger ledger = Ledger([Build, Verify], [Decision(Build.Id, DecisionKind.Next, -45), Decision(Verify.Id, kind, -35)]);

        // Act
        var stuck = MandateRules.StuckSteps(ledger, Now);

        // Assert
        stuck.Select(s => (s.Step, s.Jobs.Count, s.Reports.Count)).Should().Equal(("s1", 2, 2));
    }

    // AC-9: not stuck when the newest decision is an accept or the node's escalate, so the escalate is written once.
    [Theory]
    [InlineData(DecisionKind.Accept)]
    [InlineData(DecisionKind.Escalate)]
    public void StuckSteps_NewestDecisionAcceptOrEscalate_None(DecisionKind kind)
    {
        // Arrange
        MandateLedger ledger = Ledger([Build, Verify], [Decision(Build.Id, DecisionKind.Next, -45), Decision(Verify.Id, kind, -35)]);

        // Act
        var stuck = MandateRules.StuckSteps(ledger, Now);

        // Assert
        stuck.Should().BeEmpty();
    }

    // AC-9: a report without a decision, a step below its cap, an open job of the step, a paused mandate: not stuck.
    [Theory]
    [InlineData("undecided")]
    [InlineData("below")]
    [InlineData("open")]
    [InlineData("revoked")]
    public void StuckSteps_CaseTheRuleExcludes_None(string scenario)
    {
        // Arrange
        MandateReportEntry[] reports = scenario == "below" ? [Verify] : [Build, Verify];
        DecisionRecord[] decisions = scenario == "undecided" ? [Decision(Build.Id, DecisionKind.Next, -45)] : [Decision(Build.Id, DecisionKind.Next, -45), Decision(Verify.Id, DecisionKind.Correct, -35)];
        MandateJobEntry[] open = scenario == "open" ? [new MandateJobEntry(EnvelopeId.New(Now.AddMinutes(-5)), Now.AddMinutes(-5), "s1", "correct")] : [];
        MandateLedger ledger = Ledger(reports, decisions, open: open, revoked: scenario == "revoked");

        // Act
        var stuck = MandateRules.StuckSteps(ledger, Now);

        // Assert
        stuck.Should().BeEmpty();
    }

    // AC-9: the verify report undecided while the build report and the mandate each have a decision: not stuck (each report needs
    // a decision that replies to it).
    [Fact]
    public void StuckSteps_VerifyUndecidedOtherDecisionsPresent_None()
    {
        // Arrange
        MandateLedger ledger = Ledger([Build, Verify], [Decision(MandateId, DecisionKind.Resume, -48), Decision(Build.Id, DecisionKind.Next, -45)]);

        // Act
        var stuck = MandateRules.StuckSteps(ledger, Now);

        // Assert
        stuck.Should().BeEmpty();
    }

    // AC-9: with a stuck step, an old correct is no decision event: BR-7 does not fire.
    [Fact]
    public void IdleDecision_StepStuck_Null()
    {
        // Arrange
        MandateLedger ledger = Ledger([Build, Verify], [Decision(Build.Id, DecisionKind.Next, -45), Decision(Verify.Id, DecisionKind.Correct, -35)]);

        // Act
        DecisionRecord? idle = MandateRules.IdleDecision(ledger, Now);

        // Assert
        idle.Should().BeNull();
    }

    // AC-9: BR-9's text with the counts per kind and the two lines.
    [Fact]
    public void StepAtCap_TwoJobs_BR9Text()
    {
        // Arrange
        MandateLedger ledger = Ledger([Build, Verify], []);

        // Act
        string text = SupervisorSummary.StepAtCap(MandateId, "s1", ledger.CountedForStep("s1"));

        // Assert
        text.Should().Be("step 's1' used its 2 job(s) (build 1, verify 1) and is not accepted. To finish it: zyggy mandate extend "
            + MandateId.Value + " --step \"s1\" --jobs <1-4>. To stop: zyggy mandate revoke " + MandateId.Value);
    }

    private static MandateReportEntry Report(int minutes, string jobType) =>
        new(EnvelopeId.New(Now.AddMinutes(minutes)), EnvelopeId.New(Now.AddMinutes(minutes - 2)), Now.AddMinutes(minutes), ReportStatus.Done, null, "s1", UsageLimit: false, ModelStarted: true, jobType);

    private static DecisionRecord Decision(EnvelopeId inReplyTo, DecisionKind kind, int minutes) =>
        new(
            EnvelopeId.New(Now.AddMinutes(minutes)),
            HomeLaptop,
            Now.AddMinutes(minutes),
            inReplyTo,
            new DecisionFields(kind, DecisionBasis.Reported, "nothing to undo", MandateId) { By = DecisionAuthor.Session },
            "Decided.",
            Archived: false);

    private static MandateLedger Ledger(
        IReadOnlyList<MandateReportEntry> reports, IReadOnlyList<DecisionRecord> decisions, IReadOnlyList<MandateJobEntry>? open = null, bool revoked = false, IReadOnlyList<MandateGrant>? grants = null)
    {
        var fields = new MandateFields("calizr", "Build the booking pool", ["Read"], 20, Granted.AddDays(3), MaxJobsPerStep: 2, Grants: grants);
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, MandateId, MachineName.Central, HomeLaptop, Granted), fields);
        return new MandateLedger(MandateId, mandate, true, revoked, open ?? [], reports, null) { Decisions = decisions };
    }
}
