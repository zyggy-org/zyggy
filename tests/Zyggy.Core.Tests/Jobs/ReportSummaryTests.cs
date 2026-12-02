using System.Text;

using Zyggy.Core.Jobs;
using Zyggy.Core.Models;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Jobs;

/// <summary>Plan 06 Step 5 (AC-8): the §6 summary — REPORT section, else result text, else last assistant text, else a marker; 2,000 characters.</summary>
public sealed class ReportSummaryTests
{
    [Theory]
    [InlineData("REPORT")]
    [InlineData("# REPORT")]
    [InlineData("### REPORT  ")]
    public void ExtractWhole_ResultWithReportHeading_FromHeadingToEnd(string heading)
    {
        // Arrange
        var result = Result($"I looked around.\r\n{heading}\nsummary: ok\nREPORT\nagain\n");

        // Act
        var summary = ReportSummary.ExtractWhole(result);

        // Assert
        summary.Should().Be($"{heading}\nsummary: ok\nREPORT\nagain\n");
    }

    [Fact]
    public void ExtractWhole_ReportHeadingInsideCodeFence_StillMatched()
    {
        // Act
        var summary = ReportSummary.ExtractWhole(Result("text\n```\nREPORT\nx\n```\n"));

        // Assert
        summary.Should().Be("REPORT\nx\n```\n");
    }

    [Fact]
    public void ExtractWhole_NoHeading_WholeResultText()
    {
        // Act
        var summary = ReportSummary.ExtractWhole(Result("A REPORT is mentioned but not a heading.\n"));

        // Assert
        summary.Should().Be("A REPORT is mentioned but not a heading.\n");
    }

    [Fact]
    public void ExtractWhole_EmptyResultText_LastAssistantText()
    {
        // Act
        var summary = ReportSummary.ExtractWhole(Result(string.Empty) with { LastAssistantText = "Looking at the logs…" });

        // Assert
        summary.Should().Be("Looking at the logs…");
    }

    [Fact]
    public void ExtractWhole_Nothing_NoOutputMarker()
    {
        // Act
        var summary = ReportSummary.ExtractWhole(Result(null));

        // Assert
        summary.Should().Be("(no output)");
    }

    // A fetch body (spec 59) is still cut with a trailing "…".
    [Fact]
    public void Truncate_Over2000_TruncatedWithEllipsis()
    {
        // Act
        var summary = ReportSummary.Truncate(new string('x', 5000));

        // Assert
        summary.Should().HaveLength(2000).And.EndWith("…");
        summary[..1999].Should().Be(new string('x', 1999));
    }

    [Fact]
    public void Truncate_CutInsideSurrogatePair_BacksOffOneUnit()
    {
        // Arrange: the emoji's high surrogate is the 1,999th unit, so a 1,999-unit cut would split it
        var text = new string('x', 1998) + "😀" + new string('y', 100);

        // Act
        var summary = ReportSummary.Truncate(text);

        // Assert
        summary.Should().Be(new string('x', 1998) + "…");
    }

    // Spec 62 AC-5: up to 2,000 characters the summary is the whole text, with no cut line and no attachment.
    [Theory]
    [InlineData(1999)]
    [InlineData(2000)]
    public void Cut_AtMost2000_WholeTextNoAttachment(int length)
    {
        // Arrange
        var whole = new string('x', length);

        // Act
        var text = ReportSummary.Cut(whole, JobId, 1_048_576);

        // Assert
        text.Should().Be(new ReportText(whole, null));
    }

    // Spec 62 AC-5: above 2,000 characters the summary is the first 2,000, then the cut line naming report.md and --file.
    [Theory]
    [InlineData(2001)]
    [InlineData(50_000)]
    public void Cut_Above2000_CutLineNamesReportMdAndFile(int length)
    {
        // Arrange
        var whole = new string('x', length);

        // Act
        var text = ReportSummary.Cut(whole, JobId, 1_048_576);

        // Assert
        text.Summary.Should().Be(new string('x', 2000) + $"\n[cut: 2000 of {length} characters shown; the whole text is attached as report.md — zyggy report {JobId} --file]");
    }

    // Spec 62 AC-5 / spec 59 AC-3: the cut text travels whole as report.md.
    [Fact]
    public void Cut_Above2000_WholeTextAttachedAsReportMd()
    {
        // Arrange
        var whole = "## REPORT\né" + new string('x', 2500);

        // Act
        var text = ReportSummary.Cut(whole, JobId, 1_048_576);

        // Assert
        new { text.Attachment!.Name, Bytes = text.Attachment.Bytes.ToArray() }
            .Should().BeEquivalentTo(new { Name = "report.md", Bytes = Encoding.UTF8.GetBytes(whole) });
    }

    // Spec 62 AC-5: a text whose bytes are above the attachment cap is not kept; the line says so and names the cap.
    [Fact]
    public void Cut_AboveAttachmentCap_NotKeptLineNoAttachment()
    {
        // Arrange
        var whole = new string('x', 50_000);

        // Act
        var text = ReportSummary.Cut(whole, JobId, 49_999);

        // Assert
        text.Should().Be(new ReportText(new string('x', 2000) + "\n[cut: 2000 of 50000 characters shown; the rest was not kept (above 49999 bytes)]", null));
    }

    // Spec 62 AC-5: a text of exactly the cap's bytes is still kept.
    [Fact]
    public void Cut_ExactlyAttachmentCap_Attached()
    {
        // Arrange
        var whole = new string('x', 3000);

        // Act
        var text = ReportSummary.Cut(whole, JobId, 3000);

        // Assert
        text.Attachment.Should().NotBeNull();
    }

    // Spec 62 AC-5: the cut never splits a surrogate pair; the shown count says what was shown.
    [Fact]
    public void Cut_InsideSurrogatePair_BacksOffOneUnitAndCountsIt()
    {
        // Arrange: the emoji's high surrogate is the 2,000th unit
        var whole = new string('x', 1999) + "😀" + new string('y', 100);

        // Act
        var text = ReportSummary.Cut(whole, JobId, 1_048_576);

        // Assert
        text.Summary.Should().Be(new string('x', 1999) + $"\n[cut: 1999 of 2101 characters shown; the whole text is attached as report.md — zyggy report {JobId} --file]");
    }

    // Spec 62 AC-5: the cut line is a line of its own, also when the shown text already ends a line.
    [Fact]
    public void Cut_ShownTextEndsWithNewline_NoBlankLineBeforeCutLine()
    {
        // Arrange
        var whole = new string('x', 1999) + "\n" + new string('y', 100);

        // Act
        var text = ReportSummary.Cut(whole, JobId, 1_048_576);

        // Assert
        text.Summary.Should().Be(new string('x', 1999) + $"\n[cut: 2000 of 2100 characters shown; the whole text is attached as report.md — zyggy report {JobId} --file]");
    }

    private const string JobId = "01M3HJXWQ0T0QK7NJZH2Z06DWK";

    private static ModelRunResult Result(string? text) => JobRunnerHarness.Succeeded(text);
}
