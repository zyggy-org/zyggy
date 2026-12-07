using System.Text.Json;

using Microsoft.Extensions.Logging;

using NSubstitute;

using Zyggy.Core.Configuration;
using Zyggy.Core.Reminders;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Core.Tests.M365;

namespace Zyggy.Core.Tests.Reminders;

// AC-21, AC-19: Central's follow-up check closes a reply watch when a recipient answers in the mail's conversation (any folder, Q7)
// and tells the owner once when the days pass without one; through the real Graph reader over the stubbed Graph, a fake clock
// (Wednesday 30 September 2026, 10:00 UTC = 12:00 in Brussels) and the store on disk. F1 was sent at 10:00 UTC to carol (cc dave),
// located in conversation CONV1, with a 5-day reply watch (until Monday 5 October, 10:00 UTC).
public sealed class FollowUpReplyCheckTests : IDisposable
{
    private const string ConversationRoute = @"/messages\?\$filter=conversationId eq 'CONV1'";

    private const string NdrRoute = @"/mailFolders/inbox/messages\?\$filter=receivedDateTime ge .*REPORT\.IPM\.Note\.NDR";

    private const string Empty = """{"value":[]}""";

    private const string Watch = ""","conversation_id":"CONV1","internet_message_id":"<m1@acme.example>","reply_days":5,"reply_until":"2026-10-05T10:00:00Z" """;

    private readonly ReminderHarness _harness = new();

    private readonly GraphFixture _graph = new(retries: 0);

    private readonly INotifier _notifier = Substitute.For<INotifier>();

    private readonly RecordingLogger<FollowUpBounceCheck> _log = new();

    private readonly List<OwnerNotice> _sent = [];

    public FollowUpReplyCheckTests()
    {
        _notifier.NotifyAsync(Arg.Any<OwnerNotice>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _sent.Add(call.Arg<OwnerNotice>());
            return Task.CompletedTask;
        });
        _graph.Stub.Always("GET", NdrRoute, 200, Empty);
    }

    public void Dispose()
    {
        _graph.Dispose();
        _harness.Dispose();
    }

    private static DateTimeOffset Utc(int day, int hour, int minute = 0) => new(2026, day >= 20 ? 9 : 10, day, hour, minute, 0, TimeSpan.Zero);

    private static string Message(string from = "Carol@example.org", string received = "2026-09-30T14:00:00Z") =>
        $$$"""{"from":{"emailAddress":{"name":"C","address":"{{{from}}}"}},"receivedDateTime":"{{{received}}}"}""";

    private static string Values(params string[] items) => """{"value":[""" + string.Join(',', items) + "]}";

    private static string Item(string state = "watching", string extra = Watch) =>
        $$"""{"id":"F1","session":"s1","to":["carol@example.org"],"cc":["dave@example.org"],"subject":"Invoice 118","sent":"2026-09-30T10:00:00Z","state":"{{state}}"{{extra}}}""";

    private void Seed(string item)
    {
        Directory.CreateDirectory(Path.Combine(_harness.Root, "reminders"));
        File.WriteAllText(Path.Combine(_harness.Root, "reminders", "followups.json"), $$"""{"schema":1,"next":2,"items":[{{item}}]}""");
    }

    private Dictionary<string, string> Stored()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(_harness.Root, "reminders", "followups.json")));
        return document.RootElement.GetProperty("items")[0].EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString(), StringComparer.Ordinal);
    }

    private int ConversationReads => _graph.Stub.To("filter=conversationId").Count();

    private int NdrReads => _graph.Stub.To("REPORT").Count();

    private FollowUpBounceCheck Check(int bounceWindowHours = 48) =>
        new(_graph.Reader, _notifier, _graph.Clock, _harness.Environment, ReminderHarness.FindTimeZone,
            new FollowUpSettings { Enabled = true, BounceWindowHours = bounceWindowHours }, _log, TimeSpan.FromMilliseconds(200));

    private async Task RunAtAsync(FollowUpBounceCheck check, DateTimeOffset utc)
    {
        _graph.Clock.SetUtcNow(utc);
        await check.RunAsync(TestContext.Current.CancellationToken);
    }

    // AC-21: a message in the conversation from a recipient (to or cc, any case), received after the send → replied, closed, no notice.
    [Theory]
    [InlineData("Carol@example.org")]
    [InlineData("dave@example.org")]
    public async Task Run_ReplyFromARecipient_RepliedNoNotice(string from)
    {
        // Arrange
        Seed(Item());
        _graph.Stub.Always("GET", ConversationRoute, 200, Values(Message(from)));

        // Act
        await RunAtAsync(Check(), Utc(30, 15));

        // Assert
        new { State = Stored()["state"], Closed = Stored().GetValueOrDefault("closed"), Notices = _sent.Count }
            .Should().BeEquivalentTo(new { State = "replied", Closed = "2026-09-30T15:00:00Z", Notices = 0 });
    }

    // AC-21: a message from someone not among the recipients, or received before the send (the sent copy itself is from the owner), is no reply.
    [Theory]
    [InlineData("erin@example.org", "2026-09-30T14:00:00Z")]
    [InlineData("alice@example.com", "2026-09-30T14:00:00Z")]
    [InlineData("carol@example.org", "2026-09-30T10:00:00Z")]
    public async Task Run_MessageNotAReply_StillWatching(string from, string received)
    {
        // Arrange
        Seed(Item());
        _graph.Stub.Always("GET", ConversationRoute, 200, Values(Message(from, received)));

        // Act
        await RunAtAsync(Check(), Utc(30, 15));

        // Assert
        Stored()["state"].Should().Be("watching");
    }

    // AC-21: no reply when the days have passed → no_reply, told once with the fixed line.
    [Fact]
    public async Task Run_DaysPassedNoReply_NoReplyToldOnce()
    {
        // Arrange
        Seed(Item(extra: Watch + ""","checked":"2026-10-05T09:00:00Z" """));
        _graph.Stub.Always("GET", ConversationRoute, 200, Empty);
        var check = Check();

        // Act
        await RunAtAsync(check, Utc(5, 10));
        await RunAtAsync(check, Utc(5, 11));

        // Assert
        new { State = Stored()["state"], Notices = _sent.Select(n => n.Subject + "|" + string.Join('|', n.Lines)) }.Should().BeEquivalentTo(new
        {
            State = "no_reply",
            Notices = new[] { "Zyggy: 1 item for you|Mail follow-up F1: no reply in 5 days (sent Wed 30 Sep 12:00).|" + ReminderDueNotices.LastLine },
        });
    }

    // AC-21: before the days have passed, no reply keeps watching, untold.
    [Fact]
    public async Task Run_OneHourBeforeTheEnd_StillWatchingUntold()
    {
        // Arrange
        Seed(Item(extra: Watch + ""","checked":"2026-10-05T08:00:00Z" """));
        _graph.Stub.Always("GET", ConversationRoute, 200, Empty);

        // Act
        await RunAtAsync(Check(), Utc(5, 9));

        // Assert
        new { State = Stored()["state"], Notices = _sent.Count }.Should().BeEquivalentTo(new { State = "watching", Notices = 0 });
    }

    // AC-21: with a reply watch ahead, the end of the bounce window does not close the follow-up.
    [Fact]
    public async Task Run_BounceWindowPassedReplyWatchAhead_StillWatching()
    {
        // Arrange
        Seed(Item());
        _graph.Stub.Always("GET", ConversationRoute, 200, Empty);

        // Act
        await RunAtAsync(Check(bounceWindowHours: 1), Utc(30, 11));

        // Assert
        Stored()["state"].Should().Be("watching");
    }

    // AC-21: after the bounce window the check reads only the conversation, hourly, no longer the NDRs.
    [Fact]
    public async Task Run_HoursAfterTheBounceWindow_ConversationHourlyNoNdr()
    {
        // Arrange
        Seed(Item());
        _graph.Stub.Always("GET", ConversationRoute, 200, Empty);
        var check = Check(bounceWindowHours: 1);
        await RunAtAsync(check, Utc(30, 11));
        var ndrBefore = NdrReads;

        // Act
        foreach (var minute in Enumerable.Range(1, 120))
        {
            await RunAtAsync(check, Utc(30, 11).AddMinutes(minute));
        }

        // Assert
        new { Conversation = ConversationReads, Ndr = NdrReads - ndrBefore }.Should().BeEquivalentTo(new { Conversation = 3, Ndr = 0 });
    }

    // AC-21: a reply watch shorter than the bounce window ends at its own time.
    [Fact]
    public async Task Run_ReplyWatchEndsInsideTheBounceWindow_NoReplyAtItsEnd()
    {
        // Arrange
        Seed(Item(extra: Watch.Replace("\"reply_days\":5,\"reply_until\":\"2026-10-05T10:00:00Z\"", "\"reply_days\":1,\"reply_until\":\"2026-10-01T10:00:00Z\"", StringComparison.Ordinal)
            + ""","checked":"2026-10-01T09:00:00Z" """));
        _graph.Stub.Always("GET", ConversationRoute, 200, Empty);

        // Act
        await RunAtAsync(Check(), Utc(1, 10));

        // Assert
        Stored()["state"].Should().Be("no_reply");
    }

    // AC-21: without a reply watch the conversation is never read.
    [Fact]
    public async Task Run_NoReplyWatch_ConversationNotRead()
    {
        // Arrange
        Seed(Item(extra: ""","conversation_id":"CONV1" """));

        // Act
        await RunAtAsync(Check(), Utc(30, 10, 2));

        // Assert
        ConversationReads.Should().Be(0);
    }

    // AC-21: a reply read that fails leaves the follow-up unchanged and is logged once per streak.
    [Fact]
    public async Task Run_ConversationReadFailsTwice_UnchangedLoggedOnce()
    {
        // Arrange
        Seed(Item(extra: Watch + ""","checked":"2026-10-05T09:00:00Z" """));
        _graph.Stub.OnceThrow("GET", ConversationRoute, "connection reset").OnceThrow("GET", ConversationRoute, "connection reset");
        var check = Check();

        // Act
        await RunAtAsync(check, Utc(5, 10));
        await RunAtAsync(check, Utc(5, 11));

        // Assert
        new { State = Stored()["state"], Errors = _log.AtLevel(LogLevel.Error).Count(), Notices = _sent.Count }
            .Should().BeEquivalentTo(new { State = "watching", Errors = 1, Notices = 0 });
    }

    // AC-21: a reply on the conversation's second page counts (pages followed under the mailbox).
    [Fact]
    public async Task Run_ReplyOnTheSecondPage_Replied()
    {
        // Arrange
        Seed(Item());
        var next = $"https://graph.microsoft.com/v1.0/users/{_graph.Configuration.Mailbox}/messages?$skiptoken=P2";
        _graph.Stub.Always("GET", @"\$skiptoken=P2", 200, Values(Message()));
        _graph.Stub.Always("GET", ConversationRoute, 200, $$"""{"value":[],"@odata.nextLink":"{{next}}"}""");

        // Act
        await RunAtAsync(Check(), Utc(30, 15));

        // Assert
        Stored()["state"].Should().Be("replied");
    }

    // AC-19, AC-20: a next page outside the mailbox is not followed: the read fails, the follow-up is unchanged and it is logged.
    [Fact]
    public async Task Run_NextPageOutsideTheMailbox_UnchangedLogged()
    {
        // Arrange
        Seed(Item(extra: Watch + ""","checked":"2026-10-05T09:00:00Z" """));
        _graph.Stub.Always("GET", ConversationRoute, 200, """{"value":[],"@odata.nextLink":"https://graph.microsoft.com/v1.0/users/bob@example.com/messages?$skiptoken=P2"}""");

        // Act
        await RunAtAsync(Check(), Utc(5, 10));

        // Assert
        new { State = Stored()["state"], Errors = _log.AtLevel(LogLevel.Error).Count(), Other = _graph.Stub.To("skiptoken").Count() }
            .Should().BeEquivalentTo(new { State = "watching", Errors = 1, Other = 0 });
    }

    // AC-19: a conversation id with an apostrophe is quoted as OData asks ('').
    [Fact]
    public async Task Run_ConversationIdWithApostrophe_Quoted()
    {
        // Arrange
        Seed(Item(extra: Watch.Replace("CONV1", "CONV'1", StringComparison.Ordinal)));
        _graph.Stub.Always("GET", @"/messages\?\$filter=conversationId eq 'CONV''1'", 200, Empty);

        // Act
        await RunAtAsync(Check(), Utc(30, 10, 2));

        // Assert
        _graph.Stub.Violations.Should().BeEmpty();
    }

    // AC-20: a check stops at the first failed read: a later follow-up is left for the next check.
    [Theory]
    [InlineData(NdrRoute)]
    [InlineData(ConversationRoute)]
    public async Task Run_FirstReadFails_LaterFollowUpUntouched(string failing)
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_harness.Root, "reminders"));
        File.WriteAllText(Path.Combine(_harness.Root, "reminders", "followups.json"), $$"""{"schema":1,"next":3,"items":[{{Item()}},{{Item().Replace("\"F1\"", "\"F2\"", StringComparison.Ordinal).Replace("CONV1", "CONV2", StringComparison.Ordinal)}}]}""");
        _graph.Stub.OnceThrow("GET", failing, "connection reset");
        _graph.Stub.Always("GET", ConversationRoute, 200, Empty);
        _graph.Stub.Always("GET", @"/messages\?\$filter=conversationId eq 'CONV2'", 200, Values(Message()));

        // Act
        await RunAtAsync(Check(), Utc(30, 15));

        // Assert
        File.ReadAllText(Path.Combine(_harness.Root, "reminders", "followups.json")).Should().NotContain("replied");
    }

    // AC-19: the conversation read is a GET across every folder of the mailbox, filtered on the conversation, selecting sender and time only.
    [Fact]
    public async Task Run_ReplyWatch_ConversationReadIsMetadataOnly()
    {
        // Arrange
        Seed(Item());
        _graph.Stub.Always("GET", ConversationRoute, 200, Empty);

        // Act
        await RunAtAsync(Check(), Utc(30, 10, 2));

        // Assert
        _graph.Urls.Where(u => u.Contains("filter=conversationId", StringComparison.Ordinal))
            .Select(u => u.Split("/users/")[1].Split('/', 2)[1])
            .Should().Equal("messages?$filter=conversationId eq 'CONV1'&$select=from,receivedDateTime&$top=100");
    }
}
