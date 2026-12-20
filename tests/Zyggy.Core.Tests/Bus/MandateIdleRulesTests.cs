using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Bus;

// Spec 70 AC-6, AC-7 (BR-7): the pure idle rule and the bound on a ledger built in memory. Now is 2026-11-15 12:00 UTC.
public sealed class MandateIdleRulesTests
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly DateTimeOffset Granted = new(2026, 11, 15, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Now = Granted.AddHours(2);

    private static readonly EnvelopeId MandateId = EnvelopeId.New(Granted);

    private static readonly EnvelopeId ReportId = EnvelopeId.New(Now.AddMinutes(-40));

    private static readonly EnvelopeId OlderJob = EnvelopeId.New(Now.AddMinutes(-45));

    // AC-7: two run decisions of a kind the bound does not count (escalate, refuse) never trip it.
    [Theory]
    [InlineData(DecisionKind.Escalate)]
    [InlineData(DecisionKind.Refuse)]
    public void DecidedTwiceWithoutJob_TwoRunDecisionsOfAnotherKind_NotTripped(DecisionKind kind)
    {
        // Arrange
        MandateLedger ledger = Ledger([], [Decision(kind, DecisionAuthor.Run, -20), Decision(kind, DecisionAuthor.Run, -10)]);

        // Act
        bool tripped = MandateRules.DecidedTwiceWithoutJob(ledger);

        // Assert
        tripped.Should().BeFalse();
    }

    // AC-7: not tripped by the owner's resume after a run's next, by a session's accept after a run's next, by one supervisor next
    // after a session's accept, nor by two decisions without `by`.
    [Theory]
    [InlineData(DecisionKind.Next, DecisionAuthor.Run, DecisionKind.Resume, DecisionAuthor.Session)]
    [InlineData(DecisionKind.Next, DecisionAuthor.Run, DecisionKind.Accept, DecisionAuthor.Session)]
    [InlineData(DecisionKind.Accept, DecisionAuthor.Session, DecisionKind.Next, DecisionAuthor.Run)]
    [InlineData(DecisionKind.Next, null, DecisionKind.Next, null)]
    public void DecidedTwiceWithoutJob_NotBothRunSteps_NotTripped(DecisionKind olderKind, DecisionAuthor? olderBy, DecisionKind newerKind, DecisionAuthor? newerBy)
    {
        // Arrange
        MandateLedger ledger = Ledger([], [Decision(olderKind, olderBy, -20), Decision(newerKind, newerBy, -10)]);

        // Act
        bool tripped = MandateRules.DecidedTwiceWithoutJob(ledger);

        // Assert
        tripped.Should().BeFalse();
    }

    // AC-7: two run nexts with no job after the older: tripped.
    [Fact]
    public void DecidedTwiceWithoutJob_TwoRunNextsWithoutJob_Tripped()
    {
        // Arrange
        MandateLedger ledger = Ledger([], [Decision(DecisionKind.Next, DecisionAuthor.Run, -20), Decision(DecisionKind.Next, DecisionAuthor.Run, -10)]);

        // Act
        bool tripped = MandateRules.DecidedTwiceWithoutJob(ledger);

        // Assert
        tripped.Should().BeTrue();
    }

    // AC-7: an open job created after the older run decision: not tripped.
    [Fact]
    public void DecidedTwiceWithoutJob_OpenJobCreatedAfterTheOlder_NotTripped()
    {
        // Arrange
        var job = new MandateJobEntry(EnvelopeId.New(Now.AddMinutes(-15)), Now.AddMinutes(-15), "slice 2", "build");
        MandateLedger ledger = Ledger([job], [Decision(DecisionKind.Next, DecisionAuthor.Run, -20), Decision(DecisionKind.Next, DecisionAuthor.Run, -10)]);

        // Act
        bool tripped = MandateRules.DecidedTwiceWithoutJob(ledger);

        // Assert
        tripped.Should().BeFalse();
    }

    // AC-7: a job created at the very instant of the older decision is not after it: tripped.
    [Fact]
    public void DecidedTwiceWithoutJob_OpenJobAtTheOldersInstant_Tripped()
    {
        // Arrange
        var job = new MandateJobEntry(EnvelopeId.New(Now.AddMinutes(-20)), Now.AddMinutes(-20), "slice 2", "build");
        MandateLedger ledger = Ledger([job], [Decision(DecisionKind.Next, DecisionAuthor.Run, -20), Decision(DecisionKind.Next, DecisionAuthor.Run, -10)]);

        // Act
        bool tripped = MandateRules.DecidedTwiceWithoutJob(ledger);

        // Assert
        tripped.Should().BeTrue();
    }

    // AC-7: a reported job whose id is after the older run decision: not tripped.
    [Fact]
    public void DecidedTwiceWithoutJob_ReportedJobAfterTheOlder_NotTripped()
    {
        // Arrange
        EnvelopeId job = EnvelopeId.New(Now.AddMinutes(-15));
        MandateLedger ledger = Ledger([], [Decision(DecisionKind.Next, DecisionAuthor.Run, -20), Decision(DecisionKind.Next, DecisionAuthor.Run, -10)], job);

        // Act
        bool tripped = MandateRules.DecidedTwiceWithoutJob(ledger);

        // Assert
        tripped.Should().BeFalse();
    }

    // AC-6: an accept older than 5 minutes whose only job is older: the accept is the event.
    [Fact]
    public void IdleDecision_AcceptAfterTheOnlyJob_TheAccept()
    {
        // Arrange
        DecisionRecord accept = Decision(DecisionKind.Accept, DecisionAuthor.Session, -10);
        MandateLedger ledger = Ledger([], [accept]);

        // Act
        DecisionRecord? idle = MandateRules.IdleDecision(ledger, Now);

        // Assert
        idle.Should().Be(accept);
    }

    private static DecisionRecord Decision(DecisionKind kind, DecisionAuthor? by, int minutes) =>
        new(
            EnvelopeId.New(Now.AddMinutes(minutes)),
            HomeLaptop,
            Now.AddMinutes(minutes),
            ReportId,
            new DecisionFields(kind, DecisionBasis.Reported, "nothing to undo", MandateId) { By = by },
            "Decided.",
            Archived: false);

    private static MandateLedger Ledger(IReadOnlyList<MandateJobEntry> open, IReadOnlyList<DecisionRecord> decisions, EnvelopeId? reportedJob = null)
    {
        var fields = new MandateFields("calizr", "Build the booking pool", ["Read"], 20, Granted.AddDays(3));
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, MandateId, MachineName.Central, HomeLaptop, Granted), fields);
        var report = new MandateReportEntry(ReportId, reportedJob ?? OlderJob, Now.AddMinutes(-40), ReportStatus.Done, null, "slice 1", UsageLimit: false, ModelStarted: true, "verify");
        return new MandateLedger(MandateId, mandate, true, false, open, [report], null) { Decisions = decisions };
    }
}
