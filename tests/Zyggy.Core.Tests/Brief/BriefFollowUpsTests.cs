using Zyggy.Core.Brief;
using Zyggy.Core.Reminders;

namespace Zyggy.Core.Tests.Brief;

/// <summary>
/// Spec 46 AC-9 (follow-up part, slice 11): the brief lists the follow-ups told since the previous brief — <c>bounced</c>,
/// <c>no_reply</c>, <c>unmatched</c> — in id order, with the first recipient (to, else cc) and the send time in the brief's zone; a
/// follow-up told before the previous brief, not yet told, or ended untold (<c>replied</c>, <c>closed</c>, <c>cancelled</c>) is not listed.
/// </summary>
public sealed class BriefFollowUpsTests
{
    private static readonly DateTimeOffset Since = new(2026, 10, 5, 6, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Sent = new(2026, 10, 5, 8, 2, 0, TimeSpan.Zero);

    // UTC+2 in October, so the local send time differs from the stored instant.
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test+2", TimeSpan.FromHours(2), "test+2", "test+2");

    private static FollowUp Item(int n, FollowUpState state, DateTimeOffset? told, string[]? to = null, string[]? cc = null) =>
        new(n, "s1", to ?? ["carol@example.org"], cc ?? ["dave@example.org"], $"mail {n}", Sent, state) { Told = told, ReplyDays = state == FollowUpState.NoReply ? 5 : null };

    // AC-9: a told follow-up whose send named no address (to and cc empty) is still listed, with an empty recipient.
    [Fact]
    public void ToldSince_NoRecipient_ListedWithEmptyRecipient()
    {
        // Arrange
        FollowUp[] items = [Item(1, FollowUpState.Unmatched, Since.AddHours(1), to: [], cc: [])];

        // Act
        var lines = BriefFollowUps.ToldSince(items, Since, Zone);

        // Assert
        lines.Should().Equal(new FollowUpLine("F1", FollowUpState.Unmatched, null, string.Empty, "mail 1", new DateTime(2026, 10, 5, 10, 2, 0)));
    }

    // AC-9: told since the previous brief → listed by id, first recipient, local send time; the rest left out.
    [Fact]
    public void ToldSince_MixedStore_OnlyTheToldSinceInIdOrder()
    {
        // Arrange
        FollowUp[] items =
        [
            Item(6, FollowUpState.Unmatched, Since.AddHours(3), to: [], cc: ["erin@example.org"]),
            Item(2, FollowUpState.Bounced, Since.AddHours(1)),
            Item(1, FollowUpState.Bounced, Since.AddMinutes(-1)),
            Item(3, FollowUpState.NoReply, Since),
            Item(4, FollowUpState.NoReply, null),
            Item(5, FollowUpState.Replied, null),
            Item(7, FollowUpState.Closed, null),
            Item(8, FollowUpState.Cancelled, null),
            Item(9, FollowUpState.Watching, null),
        ];

        // Act
        var lines = BriefFollowUps.ToldSince(items, Since, Zone);

        // Assert
        lines.Should().Equal(
            new FollowUpLine("F2", FollowUpState.Bounced, null, "carol@example.org", "mail 2", new DateTime(2026, 10, 5, 10, 2, 0)),
            new FollowUpLine("F3", FollowUpState.NoReply, 5, "carol@example.org", "mail 3", new DateTime(2026, 10, 5, 10, 2, 0)),
            new FollowUpLine("F6", FollowUpState.Unmatched, null, "erin@example.org", "mail 6", new DateTime(2026, 10, 5, 10, 2, 0)));
    }
}
