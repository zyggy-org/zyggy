using Zyggy.Core.Brief;
using Zyggy.Core.Reminders;

namespace Zyggy.Core.Tests.Brief;

/// <summary>
/// Spec 46 AC-9 (reminder part, slice 3): the brief's "Reminders and follow-ups" section before "Mail", rendered by the binary from the
/// store's items — open reminders due today or overdue, oldest first; absent when empty; never dropped by the page cap; at most 10
/// lines plus a count line; present on weekends.
/// </summary>
public sealed class BriefRendererReminderTests
{
    private static readonly DateTimeOffset Created = new(2026, 9, 30, 8, 0, 0, TimeSpan.Zero);

    // The brief's date is Tue 2026-10-06; the store holds them in no particular order.
    private static readonly Reminder[] Store =
    [
        Item(4, "call the bank", "2026-10-06T14:00", ReminderKind.Time, new(2026, 10, 6, 12, 0, 0, TimeSpan.Zero), ReminderState.Open),
        Item(1, "pay the acme invoice", "2026-10-02", ReminderKind.Day, new(2026, 10, 1, 22, 0, 0, TimeSpan.Zero), ReminderState.Notified) with { Ref = "INV-2026-41" },
        Item(7, "book the acme review", "2026-10-07", ReminderKind.Day, new(2026, 10, 6, 22, 0, 0, TimeSpan.Zero), ReminderState.Open),
        Item(2, "renew the acme domain", "2026-10-06", ReminderKind.Day, new(2026, 10, 5, 22, 0, 0, TimeSpan.Zero), ReminderState.Due),
        Item(3, "file the receipt", "2026-10-01", ReminderKind.Day, new(2026, 9, 30, 22, 0, 0, TimeSpan.Zero), ReminderState.Done),
        Item(6, "water the plants", "2026-10-04T09:00", ReminderKind.Time, new(2026, 10, 4, 7, 0, 0, TimeSpan.Zero), ReminderState.Cancelled),
        Item(5, "send the signed lease back", "2026-10-05T16:30", ReminderKind.Time, new(2026, 10, 5, 14, 30, 0, TimeSpan.Zero), ReminderState.Open),
    ];

    private static (string Markdown, bool Exceeded) Render(BriefDocument d) => BriefRenderer.RenderMarkdown(d, 40, 3500);

    private static Reminder Item(int n, string text, string dueLocal, ReminderKind kind, DateTimeOffset dueUtc, ReminderState state) =>
        new(n, text, null, dueUtc, dueLocal, kind, state, Created, Created, null, state is ReminderState.Done or ReminderState.Cancelled ? Created : null);

    private static Reminder[] DueToday(int count) =>
        [.. Enumerable.Range(1, count).Select(n => Item(n, $"task {n}", "2026-10-06", ReminderKind.Day, new(2026, 10, 5, 22, 0, 0, TimeSpan.Zero), ReminderState.Open))];

    // AC-9: due today and overdue, oldest first, before "Mail"; tomorrow's, done and cancelled ones absent.
    [Fact]
    public void Render_DueAndOverdueReminders_SectionBeforeMailByteEqualsGolden()
    {
        // Arrange
        var document = BriefScenario.Document() with { Reminders = Store };

        // Act
        var (markdown, _) = Render(document);

        // Assert
        markdown.Should().Be(BriefFixture.GoldenText("brief-10-reminders.md"));
    }

    // AC-9: nothing due today or overdue → no section, the brief is the one without reminders.
    [Fact]
    public void Render_NothingDueOrOverdue_NoSection()
    {
        // Arrange: tomorrow's, a done and a cancelled reminder only
        var document = BriefScenario.Document() with { Reminders = [Store[2], Store[4], Store[5]] };

        // Act
        var (markdown, _) = Render(document);

        // Assert
        markdown.Should().Be(BriefFixture.GoldenText("brief-10-noideas.md"));
    }

    // AC-9: weekend briefs carry the section too.
    [Fact]
    public void Render_Weekend_SectionBeforeLongRunByteEqualsGolden()
    {
        // Arrange
        var trip = new IdeaLine(1, "family-autumn-trip", "family", "Plan the autumn-holiday trip", "The school holiday starts on 26 October", null,
            "private/family/holidays.md", "school autumn holiday from 26 October to 1 November");
        var document = BriefScenario.Document() with { Mode = BriefMode.Weekend, Ideas = [trip], Reminders = Store };

        // Act
        var (markdown, _) = Render(document);

        // Assert
        markdown.Should().Be(BriefFixture.GoldenText("brief-weekend-reminders.md"));
    }

    // AC-9: at most 10 lines, then "… and <n> more — say "list reminders"".
    [Theory]
    [InlineData(10, "- R10 today, due Tue 6 Oct 2026 (day): task 10\n\n## Mail\n")]
    [InlineData(11, "- R10 today, due Tue 6 Oct 2026 (day): task 10\n… and 1 more — say \"list reminders\"\n\n## Mail\n")]
    [InlineData(12, "- R10 today, due Tue 6 Oct 2026 (day): task 10\n… and 2 more — say \"list reminders\"\n\n## Mail\n")]
    public void Render_ManyDue_TenLinesThenCountLine(int count, string sectionEnd)
    {
        // Arrange
        var document = BriefScenario.Document() with { Reminders = DueToday(count) };

        // Act
        var (markdown, _) = Render(document);

        // Assert
        markdown.Should().Contain("## Reminders and follow-ups\n- R1 today, due Tue 6 Oct 2026 (day): task 1\n").And.Contain(sectionEnd).And.NotContain("task 11");
    }

    // AC-9: the page cap never drops a reminder line, however tight the page.
    [Fact]
    public void Render_TightPageCap_ReminderLinesKeptOnThePage()
    {
        // Arrange
        var document = BriefScenario.Document() with { Reminders = Store };

        // Act
        var (markdown, _) = BriefRenderer.RenderMarkdown(document, 12, 3500);

        // Assert
        BriefPayload.Page(markdown).Should().Contain(
            "## Reminders and follow-ups\n- R1 overdue, due Fri 2 Oct 2026 (day): pay the acme invoice (ref: INV-2026-41)\n- R5 overdue, due Mon 5 Oct 2026 16:30 (time): send the signed lease back\n- R2 today, due Tue 6 Oct 2026 (day): renew the acme domain\n- R4 today, due Tue 6 Oct 2026 14:00 (time): call the bank\n");
    }

    // Spec 46 Failure modes: an unreadable store → the section says "Reminders unavailable: <reason>".
    [Fact]
    public void Render_StoreUnreadable_SectionSaysUnavailable()
    {
        // Arrange
        var document = BriefScenario.Document() with { RemindersNote = "reminders.json is not valid JSON" };

        // Act
        var (markdown, _) = Render(document);

        // Assert
        markdown.Should().Contain("\n\n## Reminders and follow-ups\n- Reminders unavailable: reminders.json is not valid JSON\n\n## Mail\n");
    }
}
