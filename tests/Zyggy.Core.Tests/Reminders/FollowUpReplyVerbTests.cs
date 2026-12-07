using System.Text.Json;

using Zyggy.Core.Reminders;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Reminders;

// AC-21, AC-5: `zyggy followup reply | cancel | list` over a temp state dir, the fake clock (Sunday 29 November 2026, 10:00 UTC =
// 11:00 in Brussels) and no Central node.json (followups.maxReplyDays at its default, 60). F-items are sent at 09:00 UTC unless named.
public sealed class FollowUpReplyVerbTests : IDisposable
{
    private readonly ReminderHarness _harness = new();

    public FollowUpReplyVerbTests()
    {
        _harness.Environment["ZYGGY_NODE_JSON"] = Path.Combine(_harness.Root, "absent-node.json");
    }

    public void Dispose() => _harness.Dispose();

    private string StoreFile => Path.Combine(_harness.Root, "reminders", "followups.json");

    private static string Item(int number, string state, string session = "s1", string sent = "2026-11-29T09:00:00Z", string extra = "") =>
        $$"""{"id":"F{{number}}","session":"{{session}}","to":["carol@example.org","erin@example.org"],"cc":["dave@example.org"],"subject":"Invoice 11{{number}}","sent":"{{sent}}","state":"{{state}}","conversation_id":"CONV{{number}}"{{extra}}}""";

    private void Seed(params string[] items)
    {
        Directory.CreateDirectory(Path.Combine(_harness.Root, "reminders"));
        File.WriteAllText(StoreFile, $$"""{"schema":1,"next":{{items.Length + 1}},"items":[{{string.Join(',', items)}}]}""");
    }

    private Dictionary<string, string> Stored(int index)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(StoreFile));
        return document.RootElement.GetProperty("items")[index].EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString(), StringComparer.Ordinal);
    }

    private int StoredCount()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(StoreFile));
        return document.RootElement.GetProperty("items").GetArrayLength();
    }

    private async Task<(int Exit, VerbConsole Console)> RunAsync(params string[] args)
    {
        var console = new VerbConsole();
        var exit = await new FollowUpVerb(_harness.Environment, _harness.Clock, ReminderHarness.FindTimeZone, TimeSpan.FromMilliseconds(200))
            .RunAsync(args, console.Io, TestContext.Current.CancellationToken);
        return (exit, console);
    }

    // AC-21: a watch can be set while locating or watching; the days count from the send, the end is read back as a local date.
    [Theory]
    [InlineData("locating")]
    [InlineData("watching")]
    public async Task Reply_LocatingOrWatching_WatchSetStateKept(string state)
    {
        // Arrange
        Seed(Item(1, state));

        // Act
        var (exit, console) = await RunAsync("reply", "F1", "--days", "5");

        // Assert
        (exit, console.Stdout, Stored(0)["state"], Stored(0)["reply_days"], Stored(0)["reply_until"])
            .Should().Be((0, "F1 reply watch until Fri 4 Dec 2026\n", state, "5", "2026-12-04T09:00:00Z"));
    }

    // AC-21: a closed follow-up whose send + days is still ahead reopens to watching.
    [Fact]
    public async Task Reply_ClosedWithDaysAhead_ReopenedToWatching()
    {
        // Arrange
        Seed(Item(1, "closed", sent: "2026-11-26T09:00:00Z", extra: ""","checked":"2026-11-28T09:00:00Z","closed":"2026-11-28T09:00:00Z" """));

        // Act
        var (exit, _) = await RunAsync("reply", "F1", "--days", "4");

        // Assert
        (exit, Stored(0)["state"], Stored(0).ContainsKey("closed"), Stored(0)["reply_until"]).Should().Be((0, "watching", false, "2026-11-30T09:00:00Z"));
    }

    // AC-21: a closed follow-up whose send + days has passed takes no watch: exit 6, unchanged.
    [Fact]
    public async Task Reply_ClosedDaysPassed_ExitSixUnchanged()
    {
        // Arrange
        Seed(Item(1, "closed", sent: "2026-11-26T09:00:00Z", extra: ""","closed":"2026-11-28T09:00:00Z" """));
        var before = File.ReadAllText(StoreFile);

        // Act
        var (exit, console) = await RunAsync("reply", "F1", "--days", "3");

        // Assert
        (exit, console.Stderr, File.ReadAllText(StoreFile)).Should().Be((6, "followup: F1 is closed and 3 days from its send have passed\n", before));
    }

    // AC-21: bounced, unmatched, replied, no_reply (and cancelled) take no watch: exit 6 naming the state.
    [Theory]
    [InlineData("bounced")]
    [InlineData("unmatched")]
    [InlineData("replied")]
    [InlineData("no_reply")]
    [InlineData("cancelled")]
    public async Task Reply_EndedState_ExitSixNamingTheState(string state)
    {
        // Arrange
        Seed(Item(1, state));
        var before = File.ReadAllText(StoreFile);

        // Act
        var (exit, console) = await RunAsync("reply", "F1", "--days", "5");

        // Assert
        (exit, console.Stderr, File.ReadAllText(StoreFile)).Should().Be((6, $"followup: F1 is {state} and takes no reply watch\n", before));
    }

    // AC-21: a second reply changes the days.
    [Fact]
    public async Task Reply_Again_DaysChanged()
    {
        // Arrange
        Seed(Item(1, "watching", extra: ""","reply_days":5,"reply_until":"2026-12-04T09:00:00Z" """));

        // Act
        var (exit, _) = await RunAsync("reply", "F1", "--days", "2");

        // Assert
        (exit, Stored(0)["reply_days"], Stored(0)["reply_until"]).Should().Be((0, "2", "2026-12-01T09:00:00Z"));
    }

    // AC-21: --days outside 1..maxReplyDays (60 by default), not a number, missing or with extra arguments → exit 4, nothing stored.
    [Theory]
    [InlineData("reply", "F1", "--days", "0")]
    [InlineData("reply", "F1", "--days", "61")]
    [InlineData("reply", "F1", "--days", "five")]
    [InlineData("reply", "F1")]
    [InlineData("reply", "--days", "5")]
    [InlineData("reply", "F1", "--days", "5", "extra")]
    [InlineData("reply", "X1", "--days", "5")]
    [InlineData("cancel")]
    [InlineData("list", "--fast")]
    [InlineData("chase", "F1")]
    public async Task Run_BadUsage_ExitFourNothingStored(params string[] args)
    {
        // Arrange
        Seed(Item(1, "watching"));
        var before = File.ReadAllText(StoreFile);

        // Act
        var (exit, _) = await RunAsync(args);

        // Assert
        (exit, File.ReadAllText(StoreFile)).Should().Be((4, before));
    }

    // AC-21: --days at the bound itself is accepted.
    [Fact]
    public async Task Reply_DaysAtMaxReplyDays_Accepted()
    {
        // Arrange
        Seed(Item(1, "watching"));

        // Act
        var (exit, _) = await RunAsync("reply", "F1", "--days", "60");

        // Assert
        (exit, Stored(0)["reply_days"]).Should().Be((0, "60"));
    }

    // AC-21: an unknown id → exit 6.
    [Fact]
    public async Task Reply_UnknownId_ExitSix()
    {
        // Arrange
        Seed(Item(1, "watching"));

        // Act
        var (exit, console) = await RunAsync("reply", "F9", "--days", "5");

        // Assert
        (exit, console.Stderr).Should().Be((6, "followup: unknown follow-up F9\n"));
    }

    // AC-21 (Q12 a): `last` is the newest follow-up of the caller's session (CLAUDE_SESSION_ID), never another session's.
    [Fact]
    public async Task Reply_LastWithSession_NewestOfThatSession()
    {
        // Arrange
        Seed(Item(1, "watching", session: "s1"), Item(2, "watching", session: "s1"), Item(3, "locating", session: "s2"));
        _harness.Environment["CLAUDE_SESSION_ID"] = "s1";

        // Act
        var (exit, console) = await RunAsync("reply", "last", "--days", "5");

        // Assert
        (exit, console.Stdout, Stored(1).ContainsKey("reply_days"), Stored(2).ContainsKey("reply_days")).Should().Be((0, "F2 reply watch until Fri 4 Dec 2026\n", true, false));
    }

    // AC-21 (Q12 a): no follow-up of the caller's session → exit 6.
    [Fact]
    public async Task Reply_LastNoneOfThisSession_ExitSix()
    {
        // Arrange
        Seed(Item(1, "watching", session: "s2"));
        _harness.Environment["CLAUDE_SESSION_ID"] = "s1";

        // Act
        var (exit, console) = await RunAsync("reply", "last", "--days", "5");

        // Assert
        (exit, console.Stderr).Should().Be((6, "followup: no follow-up of this session\n"));
    }

    // AC-21 (Q12 b): without a session variable, `last` is the newest follow-up sent in the last 30 minutes, any session.
    [Theory]
    [InlineData("2026-11-29T09:30:00Z", 0)]
    [InlineData("2026-11-29T09:29:59Z", 6)]
    public async Task Reply_LastWithoutSessionVariable_NewestOfTheLast30Minutes(string sent, int expected)
    {
        // Arrange
        Seed(Item(1, "watching", session: "s2", sent: sent));

        // Act
        var (exit, _) = await RunAsync("reply", "last", "--days", "5");

        // Assert
        exit.Should().Be(expected);
    }

    // AC-21: cancel ends a follow-up that is still followed.
    [Theory]
    [InlineData("locating")]
    [InlineData("watching")]
    public async Task Cancel_Active_Cancelled(string state)
    {
        // Arrange
        Seed(Item(1, state));

        // Act
        var (exit, console) = await RunAsync("cancel", "F1");

        // Assert
        (exit, console.Stdout, Stored(0)["state"], Stored(0)["closed"]).Should().Be((0, "F1 cancelled\n", "cancelled", "2026-11-29T10:00:00Z"));
    }

    // AC-21: cancel of an ended follow-up → exit 6 naming its state.
    [Fact]
    public async Task Cancel_Ended_ExitSixNamingTheState()
    {
        // Arrange
        Seed(Item(1, "bounced"));

        // Act
        var (exit, console) = await RunAsync("cancel", "F1");

        // Assert
        (exit, console.Stderr).Should().Be((6, "followup: F1 is bounced\n"));
    }

    // AC-5: an unattended run may not set a watch or cancel.
    [Theory]
    [InlineData("reply", "F1", "--days", "5")]
    [InlineData("cancel", "F1")]
    public async Task Unattended_ChangingVerb_ExitFiveUnchanged(params string[] args)
    {
        // Arrange
        Seed(Item(1, "watching"));
        var before = File.ReadAllText(StoreFile);
        _harness.Environment["ZYGGY_HOOKS"] = "off";

        // Act
        var (exit, console) = await RunAsync(args);

        // Assert
        (exit, console.Stderr, File.ReadAllText(StoreFile)).Should().Be((5, "remind: refused in an unattended run\n", before));
    }

    // AC-21: list shows the followed ones in id order with the first recipient, the subject, the local send time and the watch.
    [Fact]
    public async Task List_Default_FollowedOnesWithTheirWatch()
    {
        // Arrange
        Seed(Item(1, "watching", extra: ""","reply_days":5,"reply_until":"2026-12-04T09:00:00Z" """), Item(2, "bounced"), Item(3, "locating"));
        _harness.Environment["ZYGGY_HOOKS"] = "off";

        // Act
        var (exit, console) = await RunAsync("list");

        // Assert
        (exit, console.Stdout).Should().Be((0,
            "F1 watching carol@example.org \"Invoice 111\" sent Sun 29 Nov 2026 10:00, reply watch until Fri 4 Dec 2026\n"
            + "F3 locating carol@example.org \"Invoice 113\" sent Sun 29 Nov 2026 10:00, no reply watch\n"));
    }

    // AC-21: --all adds the ended ones; --json emits one object per follow-up.
    [Fact]
    public async Task List_AllJson_EveryFollowUpOneObjectEach()
    {
        // Arrange
        Seed(Item(1, "watching"), Item(2, "no_reply", extra: ""","closed":"2026-11-29T09:30:00Z" """));

        // Act
        var (exit, console) = await RunAsync("list", "--all", "--json");

        // Assert
        var ids = console.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement.GetProperty("id").GetString());
        (exit, string.Join(',', ids)).Should().Be((0, "F1,F2"));
    }

    // AC-21: nothing to show → one line.
    [Fact]
    public async Task List_Empty_NoFollowUps()
    {
        // Act
        var (exit, console) = await RunAsync("list");

        // Assert
        (exit, console.Stdout).Should().Be((0, "no follow-ups\n"));
    }

    // AC-21: closed follow-ups are dropped 30 days after they ended, on the next write; --all shows those within 30 days.
    [Fact]
    public async Task Cancel_OldClosedPresent_DroppedOnWrite()
    {
        // Arrange
        Seed(
            Item(1, "replied", sent: "2026-10-01T09:00:00Z", extra: ""","closed":"2026-10-29T09:59:59Z" """),
            Item(2, "replied", sent: "2026-10-01T09:00:00Z", extra: ""","closed":"2026-10-30T10:00:00Z" """),
            Item(3, "watching"));

        // Act
        var (exit, _) = await RunAsync("cancel", "F3");

        // Assert
        (exit, StoredCount(), Stored(0)["id"]).Should().Be((0, 2, "F2"));
    }

    // AC-21: an unreadable store (also a mistyped reply watch) → exit 3 naming the file, nothing changed.
    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"F1","session":"s1","to":[],"cc":[],"subject":"x","sent":"2026-11-29T09:00:00Z","state":"watching","reply_days":"5"}]}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"F1","session":"s1","to":[],"cc":[],"subject":"x","sent":"2026-11-29T09:00:00Z","state":"watching","reply_days":0}]}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"F1","session":"s1","to":[],"cc":[],"subject":"x","sent":"2026-11-29T09:00:00Z","state":"watching","reply_until":"soon"}]}""")]
    public async Task Reply_StoreUnreadable_ExitThreeUntouched(string store)
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_harness.Root, "reminders"));
        File.WriteAllText(StoreFile, store);

        // Act
        var (exit, console) = await RunAsync("reply", "F1", "--days", "5");

        // Assert
        (exit, console.Stderr, File.ReadAllText(StoreFile)).Should().Be((3, $"followup: store unreadable: {StoreFile}\n", store));
    }

    // AC-21: list over an unreadable store → exit 3 naming the file.
    [Fact]
    public async Task List_StoreUnreadable_ExitThree()
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_harness.Root, "reminders"));
        File.WriteAllText(StoreFile, "{ not json");

        // Act
        var (exit, console) = await RunAsync("list");

        // Assert
        (exit, console.Stderr).Should().Be((3, $"followup: store unreadable: {StoreFile}\n"));
    }

    // AC-21: a missing, empty or unknown ZYGGY_TIMEZONE → exit 3, never a guessed zone.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Mars/Base")]
    public async Task Reply_TimeZoneMissingOrUnknown_ExitThree(string? zone)
    {
        // Arrange
        Seed(Item(1, "watching"));
        var before = File.ReadAllText(StoreFile);
        _harness.Environment["ZYGGY_TIMEZONE"] = zone;

        // Act
        var (exit, console) = await RunAsync("reply", "F1", "--days", "5");

        // Assert
        (exit, console.Stderr, File.ReadAllText(StoreFile))
            .Should().Be((3, "followup: configuration error: ZYGGY_TIMEZONE is not set or not a known time zone\n", before));
    }

    // AC-21: while another writer holds the store's lock → exit 3, nothing changed.
    [Fact]
    public async Task Reply_StoreLocked_ExitThree()
    {
        // Arrange
        Seed(Item(1, "watching"));
        using var held = _harness.HoldLock();

        // Act
        var (exit, console) = await RunAsync("reply", "F1", "--days", "5");

        // Assert
        (exit, console.Stderr).Should().Be((3, $"followup: store busy: {_harness.LockFile}\n"));
    }

    // AC-21: --days 1, the lower bound, is accepted.
    [Fact]
    public async Task Reply_OneDay_Accepted()
    {
        // Arrange
        Seed(Item(1, "watching"));

        // Act
        var (exit, console) = await RunAsync("reply", "F1", "--days", "1");

        // Assert
        (exit, console.Stdout).Should().Be((0, "F1 reply watch until Mon 30 Nov 2026\n"));
    }

    // AC-21: the bound comes from Central's node.json followups.maxReplyDays, and the refusal names it.
    [Fact]
    public async Task Reply_OverNodeJsonMaxReplyDays_ExitFourNamingTheBound()
    {
        // Arrange
        Seed(Item(1, "watching"));
        var localPath = JsonSerializer.Serialize(_harness.Root.Replace('\\', '/'));
        File.WriteAllText(_harness.Environment["ZYGGY_NODE_JSON"]!, $$"""
            {
              "tenant": "acme",
              "machine": "central",
              "signWith": "acme/1",
              "bus": { "owner": "acme-org", "repo": "acme-bus", "branch": "main", "localPath": {{localPath}}, "remote": "https://example.invalid/acme-org/acme-bus.git" },
              "poll": { "activeSeconds": 10, "idleSeconds": 60 },
              "secrets": { "root": null },
              "followups": { "enabled": true, "maxReplyDays": 10 }
            }
            """);

        // Act
        var (exit, console) = await RunAsync("reply", "F1", "--days", "11");

        // Assert
        (exit, console.Stderr).Should().Be((4, "followup: --days must be 1 to 10 (followups.maxReplyDays)\n"));
    }

    // AC-21: F0 is not an id (and never means `last`); no arguments, or an unknown verb, is a usage error naming the verb.
    [Theory]
    [InlineData(new[] { "reply", "F0", "--days", "5" }, "followup: usage: zyggy followup reply <F-id|last> --days <n> | list [--all] [--json] | cancel <F-id>\n")]
    [InlineData(new string[0], "followup: unknown verb '' (usage: zyggy followup reply <F-id|last> --days <n> | list [--all] [--json] | cancel <F-id>)\n")]
    public async Task Run_NotAnIdOrNoVerb_ExitFourWithUsage(string[] args, string error)
    {
        // Arrange
        Seed(Item(1, "watching", sent: "2026-11-29T09:45:00Z"));

        // Act
        var (exit, console) = await RunAsync(args);

        // Assert
        (exit, console.Stderr).Should().Be((4, error));
    }

    // AC-21: a closed follow-up whose send + days ends exactly now has no days ahead: exit 6.
    [Fact]
    public async Task Reply_ClosedDaysEndNow_ExitSix()
    {
        // Arrange
        Seed(Item(1, "closed", sent: "2026-11-26T10:00:00Z", extra: ""","closed":"2026-11-28T10:00:00Z" """));

        // Act
        var (exit, _) = await RunAsync("reply", "F1", "--days", "3");

        // Assert
        exit.Should().Be(6);
    }

    // AC-21 (Q12 b): an empty session variable counts as none: `last` falls back to the last 30 minutes, and says so when nothing is there.
    [Theory]
    [InlineData("2026-11-29T09:45:00Z", 0, "")]
    [InlineData("2026-11-29T09:00:00Z", 6, "followup: no follow-up sent in the last 30 minutes\n")]
    public async Task Reply_LastWithEmptySessionVariable_FallsBackToTheLast30Minutes(string sent, int expected, string error)
    {
        // Arrange
        Seed(Item(1, "watching", session: "s2", sent: sent));
        _harness.Environment["CLAUDE_SESSION_ID"] = string.Empty;

        // Act
        var (exit, console) = await RunAsync("reply", "last", "--days", "5");

        // Assert
        (exit, console.Stderr).Should().Be((expected, error));
    }

    // AC-21: list names the first recipient, from cc when the mail had no to, or "-" when it had neither.
    [Theory]
    [InlineData("\"dave@example.org\"", "dave@example.org")]
    [InlineData("", "-")]
    public async Task List_NoToRecipient_FirstFromCcElseDash(string cc, string first)
    {
        // Arrange
        Seed($$"""{"id":"F1","session":"s1","to":[],"cc":[{{cc}}],"subject":"Invoice 111","sent":"2026-11-29T09:00:00Z","state":"watching"}""");

        // Act
        var (_, console) = await RunAsync("list");

        // Assert
        console.Stdout.Should().Be($"F1 watching {first} \"Invoice 111\" sent Sun 29 Nov 2026 10:00, no reply watch\n");
    }

    // AC-21: --json keeps the store's text as it is (an internetMessageId's angle brackets are not escaped).
    [Fact]
    public async Task List_Json_TextUnescaped()
    {
        // Arrange
        Seed(Item(1, "watching", extra: ""","internet_message_id":"<m1@acme.example>" """));

        // Act
        var (_, console) = await RunAsync("list", "--json");

        // Assert
        console.Stdout.Should().Contain("\"internet_message_id\":\"<m1@acme.example>\"");
    }
}
