using Zyggy.Core.Brief;
using Zyggy.Core.Reminders;

namespace Zyggy.Core.Tests.Brief;

/// <summary>
/// Spec 46 AC-9 (follow-up part, slice 11): the "Reminders and follow-ups" section also lists the follow-ups told since the previous
/// brief — not delivered, no reply, cannot be followed — each with its id, first recipient's display name (never an address; none when only an address is known), subject and local send time, after the
/// reminders; the section shows for follow-ups alone; the page cap never drops them; at most 10 lines over both kinds, then a count line.
/// </summary>
public sealed class BriefRendererFollowUpTests
{
    private static readonly DateTimeOffset Created = new(2026, 9, 30, 8, 0, 0, TimeSpan.Zero);

    private static readonly FollowUpLine[] Told =
    [
        new("F3", FollowUpState.Bounced, null, "Carol Example", "Invoice 2026-41", new(2026, 10, 5, 10, 2, 0)),
        new("F7", FollowUpState.NoReply, 5, null, "Renewal of the acme contract", new(2026, 9, 30, 16, 40, 0)),
        new("F9", FollowUpState.Unmatched, null, "Dana Example", "Q3 report comments", new(2026, 10, 5, 17, 15, 0)),
    ];

    private static (string Markdown, bool Exceeded) Render(BriefDocument d) => BriefRenderer.RenderMarkdown(d, 40, 3500);

    private static Reminder Due(int n, string text, string dueLocal, ReminderKind kind, DateTimeOffset dueUtc, ReminderState state) =>
        new(n, text, null, dueUtc, dueLocal, kind, state, Created, Created, null, null);

    private static readonly Reminder[] Reminders =
    [
        Due(4, "call the bank", "2026-10-06T14:00", ReminderKind.Time, new(2026, 10, 6, 12, 0, 0, TimeSpan.Zero), ReminderState.Open),
        Due(1, "pay the acme invoice", "2026-10-02", ReminderKind.Day, new(2026, 10, 1, 22, 0, 0, TimeSpan.Zero), ReminderState.Notified) with { Ref = "INV-2026-41" },
        Due(2, "renew the acme domain", "2026-10-06", ReminderKind.Day, new(2026, 10, 5, 22, 0, 0, TimeSpan.Zero), ReminderState.Due),
        Due(5, "send the signed lease back", "2026-10-05T16:30", ReminderKind.Time, new(2026, 10, 5, 14, 30, 0, TimeSpan.Zero), ReminderState.Open),
    ];

    private static FollowUpLine[] Bounces(int count) =>
        [.. Enumerable.Range(1, count).Select(n => new FollowUpLine($"F{n}", FollowUpState.Bounced, null, "Carol Example", $"mail {n}", new(2026, 10, 5, 10, 0, 0)))];

    // AC-9: due reminders first, then the told follow-ups, one line each by kind, before "Mail".
    [Fact]
    public void Render_RemindersAndToldFollowUps_SectionByteEqualsGolden()
    {
        // Arrange
        var document = BriefScenario.Document() with { Reminders = Reminders, FollowUps = Told };

        // Act: a page that holds the whole brief, so the golden shows every line (the cap is the tight-cap test's)
        var (markdown, _) = BriefRenderer.RenderMarkdown(document, 60, 6000);

        // Assert
        markdown.Should().Be(BriefFixture.GoldenText("brief-10-followups.md"));
    }

    // AC-9: a told follow-up alone, with nothing due, still makes the section.
    [Fact]
    public void Render_FollowUpOnly_SectionWithItsLine()
    {
        // Arrange
        var document = BriefScenario.Document() with { FollowUps = [Told[0]] };

        // Act
        var (markdown, _) = Render(document);

        // Assert
        markdown.Should().Contain("\n\n## Reminders and follow-ups\n- F3 not delivered: Carol Example \"Invoice 2026-41\", sent Mon 5 Oct 2026 10:02\n\n## Mail\n");
    }

    // AC-9: at most 10 lines over reminders and follow-ups together, then the count line.
    [Theory]
    [InlineData(6, "- F6 not delivered: Carol Example \"mail 6\", sent Mon 5 Oct 2026 10:00\n\n## Mail\n")]
    [InlineData(7, "- F6 not delivered: Carol Example \"mail 6\", sent Mon 5 Oct 2026 10:00\n… and 1 more — say \"list reminders\"\n\n## Mail\n")]
    [InlineData(9, "- F6 not delivered: Carol Example \"mail 6\", sent Mon 5 Oct 2026 10:00\n… and 3 more — say \"list reminders\"\n\n## Mail\n")]
    public void Render_FourRemindersAndManyFollowUps_TenLinesThenCountLine(int followUps, string sectionEnd)
    {
        // Arrange
        var document = BriefScenario.Document() with { Reminders = Reminders, FollowUps = Bounces(followUps) };

        // Act
        var (markdown, _) = Render(document);

        // Assert
        markdown.Should().Contain(sectionEnd).And.NotContain("\"mail 7\"");
    }

    // AC-9: the page cap never drops a follow-up line, however tight the page.
    [Fact]
    public void Render_TightPageCap_FollowUpLinesKeptOnThePage()
    {
        // Arrange
        var document = BriefScenario.Document() with { FollowUps = Told };

        // Act
        var (markdown, _) = BriefRenderer.RenderMarkdown(document, 12, 3500);

        // Assert
        BriefPayload.Page(markdown).Should().Contain(
            "## Reminders and follow-ups\n- F3 not delivered: Carol Example \"Invoice 2026-41\", sent Mon 5 Oct 2026 10:02\n- F7 no reply in 5 days: \"Renewal of the acme contract\", sent Wed 30 Sep 2026 16:40\n- F9 cannot be followed (not found in Sent Items): Dana Example \"Q3 report comments\", sent Mon 5 Oct 2026 17:15\n");
    }
}
