using System.Globalization;

using Zyggy.Core.Brief;
using Zyggy.Core.Reminders;
using Zyggy.Core.Tests.Reminders;

namespace Zyggy.Core.Tests.Brief;

/// <summary>
/// Spec 46 AC-9 (follow-up part, slice 11; recipient rule, slice 12): the brief lists the follow-ups told since the previous brief —
/// <c>bounced</c>, <c>no_reply</c>, <c>unmatched</c> — in id order, with the first recipient's display name and the send time in the
/// brief's zone; never an address: a follow-up with no kept name, a blank one, or a name that holds an address shows no recipient. A
/// follow-up told before the previous brief, not yet told, or ended untold (<c>replied</c>, <c>closed</c>, <c>cancelled</c>) is not listed.
/// </summary>
public sealed class BriefFollowUpsTests
{
    private static readonly DateTimeOffset Since = new(2026, 10, 5, 6, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Sent = new(2026, 10, 5, 8, 2, 0, TimeSpan.Zero);

    private static readonly DateTime SentLocal = new(2026, 10, 5, 10, 2, 0);

    // UTC+2 in October, so the local send time differs from the stored instant.
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test+2", TimeSpan.FromHours(2), "test+2", "test+2");

    private static FollowUp Item(int n, FollowUpState state, DateTimeOffset? told, string? name = "Carol Example") =>
        new(n, "s1", ["carol@example.org"], ["dave@example.org"], $"mail {n}", Sent, state)
        {
            Told = told,
            ReplyDays = state == FollowUpState.NoReply ? 5 : null,
            RecipientName = name,
        };

    // AC-9, owner decision 4: only an address known, a blank name, or a name that is itself an address → no recipient on the line.
    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("carol@example.org")]
    [InlineData("Carol <carol@example.org>")]
    public void ToldSince_NoUsableName_NoRecipient(string? name)
    {
        // Arrange
        FollowUp[] items = [Item(1, FollowUpState.Unmatched, Since.AddHours(1), name)];

        // Act
        var lines = BriefFollowUps.ToldSince(items, Since, Zone);

        // Assert
        lines.Should().Equal(new FollowUpLine("F1", FollowUpState.Unmatched, null, null, "mail 1", SentLocal));
    }

    // AC-9: the send time is stored as a UTC instant and the brief shows it in ZYGGY_TIMEZONE's zone on every OS — a Brussels-shaped zone
    // with its daylight-saving rule built in the test (no OS time-zone data), read back through the store: winter +01:00, summer +02:00.
    [Theory]
    [InlineData("2026-12-04T11:22:00Z", "2026-12-04T12:22:00")]
    [InlineData("2026-07-01T11:22:00Z", "2026-07-01T13:22:00")]
    public void ToldSince_StoredUtcSendTime_ShownInTheBrusselsZone(string storedSent, string expectedLocal)
    {
        // Arrange
        string root = Path.Combine(Path.GetTempPath(), "zyggy-brief-followups-" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new ReminderPaths(new Dictionary<string, string?>(StringComparer.Ordinal) { ["ZYGGY_STATE_DIR"] = root });
            var sent = DateTimeOffset.Parse(storedSent, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
            FollowUpStore.Save(paths, new FollowUpDocument(2, [Item(1, FollowUpState.Bounced, sent.AddMinutes(3)) with { Sent = sent }]));
            File.ReadAllText(paths.FollowUpsFile).Should().Contain($"\"sent\": \"{storedSent}\"");
            FollowUpDocument stored = FollowUpStore.Load(paths)!;

            // Act
            var lines = BriefFollowUps.ToldSince(stored.Items, sent, ReminderHarness.FindTimeZone("Europe/Brussels"));

            // Assert
            lines.Should().ContainSingle().Which.SentLocal.Should().Be(DateTime.Parse(expectedLocal, CultureInfo.InvariantCulture));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    // AC-9: told since the previous brief → listed by id, display name, local send time; the rest left out.
    [Fact]
    public void ToldSince_MixedStore_OnlyTheToldSinceInIdOrder()
    {
        // Arrange
        FollowUp[] items =
        [
            Item(6, FollowUpState.Unmatched, Since.AddHours(3), "Erin Example"),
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
            new FollowUpLine("F2", FollowUpState.Bounced, null, "Carol Example", "mail 2", SentLocal),
            new FollowUpLine("F3", FollowUpState.NoReply, 5, "Carol Example", "mail 3", SentLocal),
            new FollowUpLine("F6", FollowUpState.Unmatched, null, "Erin Example", "mail 6", SentLocal));
    }
}
