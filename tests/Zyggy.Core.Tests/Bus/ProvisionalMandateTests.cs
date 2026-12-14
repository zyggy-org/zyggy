using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Bus;

// Spec 67 AC-12, AC-13 (BR-12): an open provisional decision holds a release back, a revert pauses the mandate until the owner's
// resume, and the stop summary lists what is still open.
public sealed class ProvisionalMandateTests
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private static readonly EnvelopeId MandateId = EnvelopeId.New(Now.AddHours(-2));

    private static readonly DecisionRecord Open = new(
        EnvelopeId.New(Now.AddHours(-1)),
        HomeLaptop,
        Now.AddHours(-1),
        MandateId,
        new DecisionFields(DecisionKind.Answer, DecisionBasis.Reported, "revert it", MandateId) { Provisional = true },
        "One table per tenant.\n",
        false);

    [Theory]
    [InlineData(MandateJobKind.Release, "provisional_open")]
    [InlineData(MandateJobKind.Build, null)]
    [InlineData(MandateJobKind.Merge, null)]
    public void CheckSubmit_OpenProvisional_RefusesOnlyRelease(MandateJobKind kind, string? limit)
    {
        // Arrange
        MandateLedger ledger = Ledger() with { OpenProvisional = [Open] };

        // Act
        MandateVerdict verdict = MandateRules.CheckSubmit(ledger, Submit(kind), Now);

        // Assert
        (verdict.Limit is { } l ? MandateRules.ToWire(l) : null).Should().Be(limit);
    }

    [Fact]
    public void CheckSubmit_ReleaseWithoutOpenProvisional_Allowed()
    {
        // Act
        MandateVerdict verdict = MandateRules.CheckSubmit(Ledger(), Submit(MandateJobKind.Release), Now);

        // Assert
        verdict.Allowed.Should().BeTrue();
    }

    [Fact]
    public void CheckSubmit_RevertAfterResume_PausedNamingTheRevert()
    {
        // Arrange
        MandateLedger ledger = Ledger(resumed: Now.AddMinutes(-30)) with { Reverted = Now.AddMinutes(-10) };

        // Act
        MandateVerdict verdict = MandateRules.CheckSubmit(ledger, Submit(MandateJobKind.Build), Now);

        // Assert
        verdict.Should().Be(new MandateVerdict(MandateLimit.Paused, "paused after the owner reverted a provisional decision"));
    }

    [Fact]
    public void StateAt_ResumeAfterRevert_Active()
    {
        // Arrange
        MandateLedger ledger = Ledger(resumed: Now.AddMinutes(-5)) with { Reverted = Now.AddMinutes(-10) };

        // Act
        MandateState state = ledger.StateAt(Now);

        // Assert
        state.Should().Be(MandateState.Active);
    }

    [Fact]
    public void StateAt_RevertWithoutResume_Paused()
    {
        // Arrange
        MandateLedger ledger = Ledger() with { Reverted = Now.AddMinutes(-10) };

        // Act
        MandateState state = ledger.StateAt(Now);

        // Assert
        state.Should().Be(MandateState.Paused);
    }

    // The node leaves the pause to Central: a revert does not refuse a job at intake.
    [Fact]
    public void CheckIntake_Reverted_NotRefusedAsPaused()
    {
        // Arrange
        MandateLedger ledger = Ledger() with { Reverted = Now.AddMinutes(-10) };
        var header = new EnvelopeHeader(Acme, EnvelopeId.New(Now.AddMinutes(-1)), MachineName.Central, HomeLaptop, Now.AddMinutes(-1));
        Model job = Model.CreateJob(header, new JobFields("shop", AllowedTools: ["Read"], TimeoutMinutes: 60, Mandate: MandateId, Step: "slice 2", Worktree: true), "Build.\n"u8.ToArray());

        // Act
        MandateVerdict verdict = MandateRules.CheckIntake(ledger, job, HomeLaptop, Now);

        // Assert
        verdict.Allowed.Should().BeTrue();
    }

    [Fact]
    public void Stop_OpenProvisional_ListedInTheSummary()
    {
        // Arrange
        MandateLedger ledger = Ledger() with { OpenProvisional = [Open] };

        // Act
        string text = SupervisorSummary.Stop(MandateState.Expired, ledger, [Open]);

        // Assert
        text.Split('\n')[^1].Should().Be("provisional, open: " + Open.Id.Value);
    }

    [Fact]
    public void Stop_NoOpenProvisional_NoLine()
    {
        // Act
        string text = SupervisorSummary.Stop(MandateState.Expired, Ledger(), []);

        // Assert
        text.Should().NotContain("provisional");
    }

    private static MandateSubmit Submit(MandateJobKind kind) => new(HomeLaptop, "shop", kind, "slice 2", ["Read"]);

    private static MandateLedger Ledger(DateTimeOffset? resumed = null)
    {
        var fields = new MandateFields("shop", "Build the shop", ["Read", "Edit"], 20, Now.AddDays(2), MaxJobsPerHour: 30, MaxJobsPerStep: 8, Grants: [MandateGrant.Accept, MandateGrant.Merge, MandateGrant.Release]);
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, MandateId, MachineName.Central, HomeLaptop, Now.AddHours(-2)), fields);
        return new MandateLedger(MandateId, mandate, true, false, [], [], resumed);
    }
}
