using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Bus;

// Spec 70 AC-10 (BR-10): a step's cap is max_jobs_per_step plus the step_jobs of Central's next decisions in reply to the mandate for
// that step, at most 8 extra, on both ends. The mandate's cap is 2 per step; step s1 has a build and a verify report.
public sealed class MandateExtraJobsRulesTests
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly DateTimeOffset Granted = new(2026, 11, 15, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Now = Granted.AddHours(2);

    private static readonly EnvelopeId MandateId = EnvelopeId.New(Granted);

    private static readonly MandateReportEntry Build = Report(-50, "build");

    private static readonly MandateReportEntry Verify = Report(-40, "verify");

    [Fact]
    public void StepCapOf_TwoExtensions_CapPlusTheirSum()
    {
        // Arrange
        MandateLedger ledger = Ledger([Extend(2, -30), Extend(3, -20)]);

        // Act
        int cap = ledger.StepCapOf("s1");

        // Assert
        cap.Should().Be(7);
    }

    [Fact]
    public void StepCapOf_ExtensionsAboveEight_AtMostEightExtra()
    {
        // Arrange
        MandateLedger ledger = Ledger([Extend(4, -30), Extend(4, -20), Extend(4, -10)]);

        // Act
        int cap = ledger.StepCapOf("s1");

        // Assert
        cap.Should().Be(10);
    }

    // Only a next, in reply to the mandate, for that step counts; another step, another kind or a reply to a report does not.
    [Theory]
    [InlineData("other-step")]
    [InlineData("accept")]
    [InlineData("reply-to-report")]
    public void ExtraJobs_DecisionThatIsNoExtension_NotCounted(string scenario)
    {
        // Arrange
        DecisionRecord extension = Extend(2, -30);
        DecisionRecord changed = scenario switch
        {
            "other-step" => extension with { Fields = extension.Fields with { Step = "s2" } },
            "accept" => extension with { Fields = extension.Fields with { Kind = DecisionKind.Accept } },
            _ => extension with { InReplyTo = Verify.Id },
        };

        // Act
        int extra = Ledger([changed]).ExtraJobs("s1");

        // Assert
        extra.Should().Be(0);
    }

    [Fact]
    public void CheckSubmit_ExtendedStepBelowItsNewCap_Allowed()
    {
        // Arrange
        MandateLedger ledger = Ledger([Extend(2, -30)]);

        // Act
        MandateVerdict verdict = MandateRules.CheckSubmit(ledger, new MandateSubmit(HomeLaptop, "calizr", MandateJobKind.Build, "s1", ["Read"]), Now);

        // Assert
        verdict.Should().Be(MandateVerdict.Ok);
    }

    [Fact]
    public void CheckSubmit_NoExtension_StepCap()
    {
        // Arrange
        MandateLedger ledger = Ledger([]);

        // Act
        MandateVerdict verdict = MandateRules.CheckSubmit(ledger, new MandateSubmit(HomeLaptop, "calizr", MandateJobKind.Build, "s1", ["Read"]), Now);

        // Assert
        verdict.Limit.Should().Be(MandateLimit.StepCap);
    }

    // The node's intake: the job above the old cap passes with an extension, and is refused without.
    [Theory]
    [InlineData(true, null)]
    [InlineData(false, MandateLimit.StepCap)]
    public void CheckIntake_JobAboveTheOldCap_PassesOnlyWithAnExtension(bool extended, MandateLimit? expected)
    {
        // Arrange
        MandateLedger ledger = Ledger(extended ? [Extend(2, -30)] : []);
        var job = Model.CreateJob(
            new EnvelopeHeader(Acme, EnvelopeId.New(Now), MachineName.Central, HomeLaptop, Now),
            new JobFields("calizr", Mandate: MandateId, Step: "s1", JobType: "build", AllowedTools: ["Read"], Worktree: true),
            "Build.\n"u8.ToArray());

        // Act
        MandateVerdict verdict = MandateRules.CheckIntake(ledger, job, HomeLaptop, Now);

        // Assert
        verdict.Limit.Should().Be(expected);
    }

    // An extended step is no longer stuck (BR-9 with BR-10's cap).
    [Fact]
    public void StuckSteps_ExtendedStep_None()
    {
        // Arrange
        MandateLedger ledger = Ledger([Decision(Build.Id, DecisionKind.Next, -45), Decision(Verify.Id, DecisionKind.Correct, -35), Extend(2, -30)]);

        // Act
        var stuck = MandateRules.StuckSteps(ledger, Now);

        // Assert
        stuck.Should().BeEmpty();
    }

    // The extension makes the mandate idle (BR-7): 5 minutes after it, it is the decision event the supervisor wakes on.
    [Fact]
    public void IdleDecision_ExtensionFiveMinutesOld_TheExtension()
    {
        // Arrange
        DecisionRecord extension = Extend(2, -5);
        MandateLedger ledger = Ledger([Decision(Build.Id, DecisionKind.Next, -45), Decision(Verify.Id, DecisionKind.Correct, -35), extension]);

        // Act
        DecisionRecord? idle = MandateRules.IdleDecision(ledger, Now);

        // Assert
        idle.Should().Be(extension);
    }

    private static MandateReportEntry Report(int minutes, string jobType) =>
        new(EnvelopeId.New(Now.AddMinutes(minutes)), EnvelopeId.New(Now.AddMinutes(minutes - 2)), Now.AddMinutes(minutes), ReportStatus.Done, null, "s1", UsageLimit: false, ModelStarted: true, jobType);

    private static DecisionRecord Extend(int jobs, int minutes) =>
        new(
            EnvelopeId.New(Now.AddMinutes(minutes)),
            HomeLaptop,
            Now.AddMinutes(minutes),
            MandateId,
            new DecisionFields(DecisionKind.Next, DecisionBasis.Reported, "nothing to undo", MandateId, "calizr", "s1") { By = DecisionAuthor.Session, StepJobs = jobs },
            "Extended.",
            Archived: false);

    private static DecisionRecord Decision(EnvelopeId inReplyTo, DecisionKind kind, int minutes) =>
        new(
            EnvelopeId.New(Now.AddMinutes(minutes)),
            HomeLaptop,
            Now.AddMinutes(minutes),
            inReplyTo,
            new DecisionFields(kind, DecisionBasis.Reported, "nothing to undo", MandateId) { By = DecisionAuthor.Session },
            "Decided.",
            Archived: false);

    private static MandateLedger Ledger(IReadOnlyList<DecisionRecord> decisions)
    {
        var fields = new MandateFields("calizr", "Build the booking pool", ["Read"], 20, Granted.AddDays(3), MaxJobsPerStep: 2);
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, MandateId, MachineName.Central, HomeLaptop, Granted), fields);
        return new MandateLedger(MandateId, mandate, true, false, [], [Build, Verify], null) { Decisions = decisions };
    }
}
