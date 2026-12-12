using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;

namespace Zyggy.Core.Tests.Bus;

/// <summary>
/// Spec 67 AC-6 (BR-6): a report whose work was done and whose housekeeping failed (<c>work_status: done</c>) does not count toward the
/// pause; it is skipped, as a withdrawn report is, so three other failures still pause.
/// </summary>
public sealed class WorkDoneMandateTests
{
    private static readonly EnvelopeId MandateId = EnvelopeId.Parse("01M7F1M0FFFFFFFFFFFFFFFFFF");

    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Paused_ThreeWorkDoneReports_NotPaused()
    {
        // Arrange
        MandateLedger ledger = Ledger(WorkDone(1), WorkDone(2), WorkDone(3));

        // Act
        bool paused = ledger.Paused;

        // Assert
        paused.Should().BeFalse();
    }

    [Fact]
    public void Paused_ThreeFailuresAroundAWorkDoneReport_Paused()
    {
        // Arrange
        MandateLedger ledger = Ledger(Failed(1), Failed(2), WorkDone(3), Failed(4));

        // Act
        bool paused = ledger.Paused;

        // Assert
        paused.Should().BeTrue();
    }

    [Fact]
    public void Paused_TwoFailuresThenAWorkDoneReport_NotPaused()
    {
        // Arrange
        MandateLedger ledger = Ledger(Failed(1), Failed(2), WorkDone(3));

        // Act
        bool paused = ledger.Paused;

        // Assert
        paused.Should().BeFalse();
    }

    // A report written at the very instant of the resume counts as before it.
    [Fact]
    public void Paused_ThreeFailuresTheLastAtTheResume_NotPaused()
    {
        // Arrange
        MandateLedger ledger = Ledger(Failed(1), Failed(2), Failed(3)) with { Resumed = T0.AddMinutes(1) };

        // Act
        bool paused = ledger.Paused;

        // Assert
        paused.Should().BeFalse();
    }

    private static MandateLedger Ledger(params MandateReportEntry[] reports) => new(MandateId, null, true, false, [], reports, null);

    private static MandateReportEntry WorkDone(int n) => Failed(n) with { Reason = "git_error", WorkDone = true };

    private static MandateReportEntry Failed(int n) =>
        new(EnvelopeId.Parse("01M9N0" + new string('0', 18) + "R" + n), EnvelopeId.Parse("01M9N0" + new string('0', 18) + "J" + n), T0.AddMinutes(n), ReportStatus.Failed, "claude_error", "slice 4", UsageLimit: false, ModelStarted: true);
}
