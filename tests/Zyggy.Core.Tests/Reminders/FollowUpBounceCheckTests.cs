using System.Text.Json;

using Microsoft.Extensions.Logging;

using NSubstitute;

using Zyggy.Core.Configuration;
using Zyggy.Core.Reminders;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Core.Tests.M365;

namespace Zyggy.Core.Tests.Reminders;

// AC-17, AC-18, AC-19, AC-20: Central's follow-up check locates the Sent Items copy and recognises an NDR, through the real Graph
// reader over the stubbed Graph (synthetic fixtures of Q6 option a), a fake clock (Wednesday 30 September 2026, 10:00 UTC = 12:00 in
// Brussels) and the store on disk. F1 was sent at 10:00 UTC to carol (cc dave) with the subject "Invoice 118".
public sealed class FollowUpBounceCheckTests : IDisposable
{
    private const string CopiesRoute = @"/mailFolders/sentitems/messages\?\$filter=sentDateTime ge \S+ and sentDateTime le ";

    private const string NdrRoute = @"/mailFolders/inbox/messages\?\$filter=receivedDateTime ge .*REPORT\.IPM\.Note\.NDR";

    private const string NoCopy = """{"value":[]}""";

    private readonly ReminderHarness _harness = new();

    // No retry inside one read: a one-shot transport failure fails the read, as an outage would.
    private readonly GraphFixture _graph = new(retries: 0);

    private readonly INotifier _notifier = Substitute.For<INotifier>();

    private readonly RecordingLogger<FollowUpBounceCheck> _log = new();

    private readonly List<OwnerNotice> _sent = [];

    public FollowUpBounceCheckTests()
    {
        _notifier.NotifyAsync(Arg.Any<OwnerNotice>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _sent.Add(call.Arg<OwnerNotice>());
            return Task.CompletedTask;
        });
    }

    public void Dispose()
    {
        _graph.Dispose();
        _harness.Dispose();
    }

    private static DateTimeOffset Utc(int hour, int minute, int second = 0) => new(2026, 9, 30, hour, minute, second, TimeSpan.Zero);

    private static string Copy(string subject = "Invoice 118", string to = "Carol@example.org", string cc = "dave@example.org", string sent = "2026-09-30T10:00:05Z", string conversation = "CONV1") =>
        $$$"""{"subject":{{{JsonSerializer.Serialize(subject)}}},"toRecipients":[{"emailAddress":{"name":"C","address":"{{{to}}}"}}],"ccRecipients":[{"emailAddress":{"name":"D","address":"{{{cc}}}"}}],"sentDateTime":"{{{sent}}}","conversationId":"{{{conversation}}}","internetMessageId":"<m1@acme.example>"}""";

    private static string Ndr(string subject = "Undeliverable: Invoice 118", string received = "2026-09-30T10:01:30Z", string conversation = "CONV1") =>
        $$"""{"subject":{{JsonSerializer.Serialize(subject)}},"receivedDateTime":"{{received}}","conversationId":"{{conversation}}"}""";

    private static string Values(params string[] items) => """{"value":[""" + string.Join(',', items) + "]}";

    private static string Item(int number, string state, string subject = "Invoice 118", string sent = "2026-09-30T10:00:00Z", string extra = "", string cc = "\"dave@example.org\"") =>
        $$$"""{"id":"F{{{number}}}","session":"s1","to":["carol@example.org"],"cc":[{{{cc}}}],"subject":{{{JsonSerializer.Serialize(subject)}}},"sent":"{{{sent}}}","state":"{{{state}}}"{{{extra}}}}""";

    private string StoreFile => Path.Combine(_harness.Root, "reminders", "followups.json");

    private int GraphReads => _graph.Stub.Requests.Count(r => r.Uri.Host == "graph.microsoft.com");

    private const string Located = ""","conversation_id":"CONV1","internet_message_id":"<m1@acme.example>" """;

    private void Seed(params string[] items)
    {
        Directory.CreateDirectory(Path.Combine(_harness.Root, "reminders"));
        File.WriteAllText(
            Path.Combine(_harness.Root, "reminders", "followups.json"),
            $$"""{"schema":1,"next":{{items.Length + 1}},"items":[{{string.Join(',', items)}}]}""");
    }

    private Dictionary<string, string> Stored(int index)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(_harness.Root, "reminders", "followups.json")));
        return document.RootElement.GetProperty("items")[index].EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString(), StringComparer.Ordinal);
    }

    private FollowUpBounceCheck Check(int bounceWindowHours = 48) =>
        new(_graph.Reader, _notifier, _graph.Clock, _harness.Environment, ReminderHarness.FindTimeZone,
            new FollowUpSettings { Enabled = true, BounceWindowHours = bounceWindowHours }, _log, TimeSpan.FromMilliseconds(200));

    private async Task RunAtAsync(FollowUpBounceCheck check, DateTimeOffset utc)
    {
        _graph.Clock.SetUtcNow(utc);
        await check.RunAsync(TestContext.Current.CancellationToken);
    }

    // AC-17: exactly one copy with the same recipient set and subject → watching, with its conversationId and internetMessageId.
    [Fact]
    public async Task Run_OneMatchingCopy_WatchingWithIds()
    {
        // Arrange
        Seed(Item(1, "locating"));
        _graph.Stub.Always("GET", CopiesRoute, 200, Values(Copy()));

        // Act
        await RunAtAsync(Check(), Utc(10, 1));

        // Assert
        Stored(0).Should().Contain(new Dictionary<string, string>
        {
            ["state"] = "watching",
            ["conversation_id"] = "CONV1",
            ["internet_message_id"] = "<m1@acme.example>",
        });
    }

    // AC-17: the subject is compared after trimming whitespace.
    [Fact]
    public async Task Run_CopySubjectWithSurroundingWhitespace_Watching()
    {
        // Arrange
        Seed(Item(1, "locating", subject: "Invoice 118 "));
        _graph.Stub.Always("GET", CopiesRoute, 200, Values(Copy(subject: "  Invoice 118")));

        // Act
        await RunAtAsync(Check(), Utc(10, 1));

        // Assert
        Stored(0)["state"].Should().Be("watching");
    }

    // AC-17: a copy with another subject (case counts), another recipient set or sent outside the window is not the mail.
    [Theory]
    [InlineData("invoice 118", "carol@example.org", "dave@example.org", "2026-09-30T10:00:05Z")]
    [InlineData("Invoice 118", "erin@example.org", "dave@example.org", "2026-09-30T10:00:05Z")]
    [InlineData("Invoice 118", "carol@example.org", "carol@example.org", "2026-09-30T10:00:05Z")]
    [InlineData("Invoice 118", "carol@example.org", "dave@example.org", "2026-09-30T09:57:59Z")]
    [InlineData("Invoice 118", "carol@example.org", "dave@example.org", "2026-09-30T10:10:01Z")]
    public async Task Run_CopyNotMatching_StillLocating(string subject, string to, string cc, string sent)
    {
        // Arrange
        Seed(Item(1, "locating"));
        _graph.Stub.Always("GET", CopiesRoute, 200, Values(Copy(subject, to, cc, sent)));

        // Act
        await RunAtAsync(Check(), Utc(10, 5));

        // Assert
        Stored(0)["state"].Should().Be("locating");
    }

    // AC-17: no copy by the end of the locate window → unmatched, told once.
    [Fact]
    public async Task Run_NoCopyAtWindowEnd_UnmatchedToldOnce()
    {
        // Arrange
        Seed(Item(1, "locating"));
        _graph.Stub.Always("GET", CopiesRoute, 200, NoCopy);
        var check = Check();

        // Act
        await RunAtAsync(check, Utc(10, 9));
        await RunAtAsync(check, Utc(10, 10));
        await RunAtAsync(check, Utc(10, 11));

        // Assert
        new { State = Stored(0)["state"], Notices = _sent.Select(n => (n.Subject, Lines: string.Join('|', n.Lines))) }.Should().BeEquivalentTo(new
        {
            State = "unmatched",
            Notices = new[] { ("Zyggy: 1 item for you", "Mail follow-up F1: cannot be followed (not found in Sent Items).|" + ReminderDueNotices.LastLine) },
        });
    }

    // AC-17: two copies at the end of the window → unmatched.
    [Fact]
    public async Task Run_TwoCopiesAtWindowEnd_Unmatched()
    {
        // Arrange
        Seed(Item(1, "locating"));
        _graph.Stub.Always("GET", CopiesRoute, 200, Values(Copy(), Copy(sent: "2026-09-30T10:00:09Z", conversation: "CONV2")));

        // Act
        await RunAtAsync(Check(), Utc(10, 10));

        // Assert
        Stored(0)["state"].Should().Be("unmatched");
    }

    // AC-18: a watching follow-up is checked at 2, 5, 15, 30 and 60 minutes after the send, then hourly.
    [Fact]
    public async Task Run_EveryMinuteForThreeHours_NdrChecksOnTheSchedule()
    {
        // Arrange
        Seed(Item(1, "watching", extra: Located));
        _graph.Stub.Always("GET", NdrRoute, 200, NoCopy);
        var check = Check();
        var checks = new List<DateTimeOffset>();

        // Act
        foreach (var minute in Enumerable.Range(0, 181))
        {
            var before = _graph.Stub.To("REPORT").Count();
            await RunAtAsync(check, Utc(10, 0).AddMinutes(minute));
            checks.AddRange(_graph.Stub.To("REPORT").Skip(before).Select(_ => _graph.Clock.GetUtcNow()));
        }

        // Assert
        checks.Should().Equal(Utc(10, 2), Utc(10, 5), Utc(10, 15), Utc(10, 30), Utc(11, 0), Utc(12, 0), Utc(13, 0));
    }

    // AC-18: an NDR in the mail's conversation, received after the send → bounced, told once with the local send time.
    [Fact]
    public async Task Run_NdrInTheConversation_BouncedToldOnce()
    {
        // Arrange
        Seed(Item(1, "watching", extra: Located));
        _graph.Stub.Always("GET", NdrRoute, 200, Values(Ndr(subject: "Delivery has failed")));
        var check = Check();

        // Act
        await RunAtAsync(check, Utc(10, 2));
        await RunAtAsync(check, Utc(10, 5));

        // Assert
        new { State = Stored(0)["state"], Notices = _sent.Select(n => string.Join('|', n.Lines)) }.Should().BeEquivalentTo(new
        {
            State = "bounced",
            Notices = new[] { "Mail follow-up F1: not delivered (sent Wed 30 Sep 12:00).|" + ReminderDueNotices.LastLine },
        });
    }

    // AC-18: an NDR outside the conversation whose subject ends with the mail's subject → bounced.
    [Fact]
    public async Task Run_NdrBySubject_Bounced()
    {
        // Arrange
        Seed(Item(1, "watching", extra: Located));
        _graph.Stub.Always("GET", NdrRoute, 200, Values(Ndr(conversation: "OTHER")));

        // Act
        await RunAtAsync(Check(), Utc(10, 2));

        // Assert
        Stored(0)["state"].Should().Be("bounced");
    }

    // AC-18: an NDR received before the send, or one in another conversation naming another subject, is not this mail's.
    [Theory]
    [InlineData("Undeliverable: Invoice 118", "2026-09-30T09:59:59Z", "CONV1")]
    [InlineData("Undeliverable: Invoice 119", "2026-09-30T10:01:30Z", "OTHER")]
    public async Task Run_NdrNotOfThisMail_StillWatching(string subject, string received, string conversation)
    {
        // Arrange
        Seed(Item(1, "watching", extra: Located));
        _graph.Stub.Always("GET", NdrRoute, 200, Values(Ndr(subject, received, conversation)));

        // Act
        await RunAtAsync(Check(), Utc(10, 2));

        // Assert
        Stored(0)["state"].Should().Be("watching");
    }

    // AC-18: an NDR tied by subject alone that also names another mail sent in the window bounces neither.
    [Fact]
    public async Task Run_NdrSubjectNamesTwoMails_NeitherBounced()
    {
        // Arrange
        Seed(
            Item(1, "watching", extra: Located),
            Item(2, "watching", subject: "Re: Invoice 118", sent: "2026-09-30T10:00:30Z", extra: ""","conversation_id":"CONV2" """));
        _graph.Stub.Always("GET", NdrRoute, 200, Values(Ndr(subject: "Undeliverable: Re: Invoice 118", conversation: "OTHER")));

        // Act
        await RunAtAsync(Check(), Utc(10, 3));

        // Assert
        new[] { Stored(0)["state"], Stored(1)["state"] }.Should().Equal("watching", "watching");
    }

    // AC-18: past the bounce window with no NDR and no reply watch → closed, not told.
    [Fact]
    public async Task Run_BounceWindowPassedNoNdr_ClosedNotTold()
    {
        // Arrange
        Seed(Item(1, "watching", extra: Located));
        _graph.Stub.Always("GET", NdrRoute, 200, NoCopy);

        // Act
        await RunAtAsync(Check(bounceWindowHours: 1), Utc(11, 0));

        // Assert
        new { State = Stored(0)["state"], Notices = _sent.Count }.Should().BeEquivalentTo(new { State = "closed", Notices = 0 });
    }

    // AC-19: every Graph request of a full check (locate, then the NDR check, then the reply check of slice 10) is a GET whose $select
    // names no body or attachment.
    [Fact]
    public async Task Run_FullCheck_OnlyMetadataGets()
    {
        // Arrange
        Seed(Item(1, "locating", extra: ""","reply_days":5,"reply_until":"2026-10-05T10:00:00Z" """));
        _graph.Stub.Always("GET", CopiesRoute, 200, Values(Copy()));
        _graph.Stub.Always("GET", NdrRoute, 200, NoCopy);
        _graph.Stub.Always("GET", @"/messages\?\$filter=conversationId eq 'CONV1'", 200, NoCopy);

        // Act
        await RunAtAsync(Check(), Utc(10, 2));

        // Assert
        var reads = _graph.Stub.Requests.Where(r => r.Uri.Host == "graph.microsoft.com").ToList();
        new
        {
            Count = reads.Count,
            Methods = reads.Select(r => r.Method.Method).Distinct(),
            Selects = reads.SelectMany(r => SelectFields(r.Uri)).Distinct().Order(StringComparer.Ordinal),
            _graph.Stub.Violations,
        }.Should().BeEquivalentTo(new
        {
            Count = 3,
            Methods = OnlyGet,
            Selects = MetadataFields,
            Violations = Array.Empty<string>(),
        });
    }

    private static readonly string[] OnlyGet = ["GET"];

    private static readonly string[] MetadataFields = ["ccRecipients", "conversationId", "from", "internetMessageId", "receivedDateTime", "sentDateTime", "subject", "toRecipients"];

    private static string[] SelectFields(Uri uri)
    {
        var query = Uri.UnescapeDataString(uri.Query);
        var start = query.IndexOf("$select=", StringComparison.Ordinal);
        return start < 0 ? ["<no $select>"] : query[(start + 8)..].Split('&')[0].Split(',');
    }

    // AC-20: a Graph failure leaves the follow-up unchanged and is logged once per failure streak.
    [Fact]
    public async Task Run_GraphFailsTwice_UnchangedLoggedOnce()
    {
        // Arrange
        Seed(Item(1, "locating"));
        _graph.Stub.OnceThrow("GET", CopiesRoute, "connection reset").OnceThrow("GET", CopiesRoute, "connection reset");
        var check = Check();

        // Act
        await RunAtAsync(check, Utc(10, 10));
        await RunAtAsync(check, Utc(10, 11));

        // Assert
        new { State = Stored(0)["state"], Errors = _log.AtLevel(LogLevel.Error).Count() }
            .Should().BeEquivalentTo(new { State = "locating", Errors = 1 });
    }

    // AC-20: a bounce window that ends during an outage is extended to the first successful check.
    [Fact]
    public async Task Run_WindowEndsDuringOutage_NdrFoundAtFirstSuccessfulCheck()
    {
        // Arrange
        Seed(Item(1, "watching", extra: Located + ""","checked":"2026-09-30T10:30:00Z" """));
        _graph.Stub.OnceThrow("GET", NdrRoute, "connection reset");
        _graph.Stub.Always("GET", NdrRoute, 200, Values(Ndr(received: "2026-09-30T10:58:00Z")));
        var check = Check(bounceWindowHours: 1);
        await RunAtAsync(check, Utc(11, 0));

        // Act
        await RunAtAsync(check, Utc(11, 1));

        // Assert
        Stored(0)["state"].Should().Be("bounced");
    }

    // AC-17, AC-18: a refused notice keeps the follow-up untold; it is told at the next check.
    [Fact]
    public async Task Run_NoticeRefusedOnce_ToldAtTheNextCheck()
    {
        // Arrange
        Seed(Item(1, "locating"));
        _graph.Stub.Always("GET", CopiesRoute, 200, NoCopy);
        var calls = 0;
        _notifier.NotifyAsync(Arg.Any<OwnerNotice>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            if (calls++ == 0)
            {
                throw new InvalidOperationException("mailbox unreachable");
            }

            _sent.Add(call.Arg<OwnerNotice>());
            return Task.CompletedTask;
        });
        var check = Check();
        await RunAtAsync(check, Utc(10, 10));

        // Act
        await RunAtAsync(check, Utc(10, 11));

        // Assert
        new { Told = Stored(0).ContainsKey("told"), Notices = _sent.Count }.Should().BeEquivalentTo(new { Told = true, Notices = 1 });
    }

    // AC-17, AC-18: a refused notice is tried again a minute later, not sooner, and logged once per failure streak.
    [Fact]
    public async Task Run_NoticeRefusedStreaks_RetriedAfterAMinuteLoggedOncePerStreak()
    {
        // Arrange: F2 is sent later, so it is told after F1's streak has ended
        Seed(Item(1, "locating"), Item(2, "locating", sent: "2026-09-30T10:05:00Z"));
        _graph.Stub.Always("GET", CopiesRoute, 200, NoCopy);
        var attempts = new List<DateTimeOffset>();
        _notifier.NotifyAsync(Arg.Any<OwnerNotice>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            attempts.Add(_graph.Clock.GetUtcNow());
            return attempts.Count is 1 or 2 or 4 ? throw new InvalidOperationException("mailbox unreachable") : Task.CompletedTask;
        });
        var check = Check();

        // Act
        foreach (var at in new[] { Utc(10, 10), Utc(10, 10, 30), Utc(10, 11), Utc(10, 12), Utc(10, 15) })
        {
            await RunAtAsync(check, at);
        }

        // Assert
        new { attempts, Errors = _log.AtLevel(LogLevel.Error).Count() }
            .Should().BeEquivalentTo(new { attempts = new[] { Utc(10, 10), Utc(10, 11), Utc(10, 12), Utc(10, 15) }, Errors = 2 });
    }

    // AC-17: two follow-ups unmatched at the same check share one notice, in id order.
    [Fact]
    public async Task Run_TwoUnmatchedAtOnce_OneNoticeInIdOrder()
    {
        // Arrange
        Seed(Item(1, "locating"), Item(2, "locating", subject: "Invoice 119"));
        _graph.Stub.Always("GET", CopiesRoute, 200, NoCopy);

        // Act
        await RunAtAsync(Check(), Utc(10, 10));

        // Assert
        _sent.Select(n => n.Subject + "|" + string.Join('|', n.Lines)).Should().Equal(
            "Zyggy: 2 items for you"
            + "|Mail follow-up F1: cannot be followed (not found in Sent Items)."
            + "|Mail follow-up F2: cannot be followed (not found in Sent Items)."
            + "|" + ReminderDueNotices.LastLine);
    }

    // AC-17: a follow-up cancelled while its notice is sent stays cancelled and untold; one never told is not marked told.
    [Fact]
    public async Task Run_CancelledWhileTheNoticeIsSent_NeitherMarkedTold()
    {
        // Arrange: F2 is watching and not due yet
        Seed(Item(1, "locating"), Item(2, "watching", sent: "2026-09-30T10:09:00Z", extra: Located));
        _graph.Stub.Always("GET", CopiesRoute, 200, NoCopy);
        _notifier.NotifyAsync(Arg.Any<OwnerNotice>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            File.WriteAllText(StoreFile, File.ReadAllText(StoreFile).Replace("\"state\": \"unmatched\"", "\"state\": \"cancelled\"", StringComparison.Ordinal));
            return Task.CompletedTask;
        });

        // Act
        await RunAtAsync(Check(), Utc(10, 10));

        // Assert
        new { F1 = Stored(0).ContainsKey("told"), F1State = Stored(0)["state"], F2 = Stored(1).ContainsKey("told") }
            .Should().BeEquivalentTo(new { F1 = false, F1State = "cancelled", F2 = false });
    }

    // AC-17: the Sent Items read covers 2 minutes before the send to the end of the locate window; the NDR read starts at the send.
    [Fact]
    public async Task Run_FullCheck_ReadsTheWindows()
    {
        // Arrange
        Seed(Item(1, "locating"));
        _graph.Stub.Always("GET", CopiesRoute, 200, Values(Copy()));
        _graph.Stub.Always("GET", NdrRoute, 200, NoCopy);

        // Act
        await RunAtAsync(Check(), Utc(10, 2));

        // Assert
        _graph.Urls.Where(u => u.Contains("graph.microsoft.com", StringComparison.Ordinal)).Select(u => u[(u.IndexOf("$filter=", StringComparison.Ordinal) + 8)..u.IndexOf('&', StringComparison.Ordinal)])
            .Should().Equal(
                "sentDateTime ge 2026-09-30T09:58:00Z and sentDateTime le 2026-09-30T10:10:00Z",
                "receivedDateTime ge 2026-09-30T10:00:00Z and singleValueExtendedProperties/any(ep:ep/id eq 'String 0x001A' and ep/value eq 'REPORT.IPM.Note.NDR')");
    }

    // AC-17: a copy sent exactly at either edge of the locate window is the mail.
    [Theory]
    [InlineData("2026-09-30T09:58:00Z")]
    [InlineData("2026-09-30T10:10:00Z")]
    public async Task Run_CopyAtTheWindowEdge_Watching(string sent)
    {
        // Arrange
        Seed(Item(1, "locating"));
        _graph.Stub.Always("GET", CopiesRoute, 200, Values(Copy(sent: sent)));

        // Act
        await RunAtAsync(Check(), Utc(10, 1));

        // Assert
        Stored(0)["state"].Should().Be("watching");
    }

    // AC-17: a mail without cc matches a copy Graph returns without ccRecipients.
    [Fact]
    public async Task Run_CopyWithoutCc_Watching()
    {
        // Arrange
        Seed(Item(1, "locating", cc: string.Empty));
        _graph.Stub.Always("GET", CopiesRoute, 200, Values(
            """{"subject":"Invoice 118","toRecipients":[{"emailAddress":{"address":"carol@example.org"}}],"sentDateTime":"2026-09-30T10:00:05Z","conversationId":"CONV1","internetMessageId":"<m1@acme.example>"}"""));

        // Act
        await RunAtAsync(Check(), Utc(10, 1));

        // Assert
        Stored(0)["state"].Should().Be("watching");
    }

    // AC-20: located, then the NDR read fails: the located state is kept.
    [Fact]
    public async Task Run_LocatedThenNdrReadFails_WatchingKept()
    {
        // Arrange
        Seed(Item(1, "locating"));
        _graph.Stub.Always("GET", CopiesRoute, 200, Values(Copy()));
        _graph.Stub.OnceThrow("GET", NdrRoute, "connection reset");

        // Act
        await RunAtAsync(Check(), Utc(10, 2));

        // Assert
        Stored(0).Should().Contain(new Dictionary<string, string> { ["state"] = "watching", ["conversation_id"] = "CONV1" }).And.NotContainKey("checked");
    }

    // AC-20: a failure streak that ended is logged again when a new one starts.
    [Fact]
    public async Task Run_FailRecoverFail_LoggedTwice()
    {
        // Arrange
        Seed(Item(1, "locating"));
        _graph.Stub.OnceThrow("GET", CopiesRoute, "connection reset").Once("GET", CopiesRoute, 200, NoCopy).OnceThrow("GET", CopiesRoute, "connection reset");
        var check = Check();

        // Act
        foreach (var minute in new[] { 1, 2, 3 })
        {
            await RunAtAsync(check, Utc(10, minute));
        }

        // Assert
        _log.AtLevel(LogLevel.Error).Should().HaveCount(2);
    }

    // AC-18: an NDR without a conversation is not tied to a mail whose copy had none either.
    [Fact]
    public async Task Run_NdrAndMailWithoutConversation_StillWatching()
    {
        // Arrange
        Seed(Item(1, "watching", extra: ""","conversation_id":"" """));
        _graph.Stub.Always("GET", NdrRoute, 200, Values(Ndr(subject: "Delivery has failed", conversation: string.Empty)));

        // Act
        await RunAtAsync(Check(), Utc(10, 2));

        // Assert
        Stored(0)["state"].Should().Be("watching");
    }

    // AC-18: a mail with the same subject sent outside the bounce window does not make the subject tie ambiguous.
    [Fact]
    public async Task Run_SameSubjectSentDaysBefore_BouncedBySubject()
    {
        // Arrange
        Seed(Item(1, "closed", sent: "2026-09-27T10:00:00Z"), Item(2, "watching", extra: Located));
        _graph.Stub.Always("GET", NdrRoute, 200, Values(Ndr(conversation: "OTHER")));

        // Act
        await RunAtAsync(Check(), Utc(10, 2));

        // Assert
        Stored(1)["state"].Should().Be("bounced");
    }

    // AC-17, AC-18: a check that changes one follow-up keeps every field of the others, in every state.
    [Fact]
    public async Task Run_OneChanges_OthersKeptFieldForField()
    {
        // Arrange
        const string Ended = ""","conversation_id":"CONV0","internet_message_id":"<m0@acme.example>","checked":"2026-09-29T10:00:00Z","told":"2026-09-29T11:00:00Z","closed":"2026-09-29T11:00:00Z" """;
        Seed(
            Item(1, "bounced", extra: Ended),
            Item(2, "replied", extra: Ended),
            Item(3, "no_reply", extra: Ended),
            Item(4, "closed", extra: Ended),
            Item(5, "unmatched", extra: Ended),
            Item(6, "cancelled", extra: Ended),
            Item(7, "watching", subject: "Invoice 7", extra: Located + ""","checked":"2026-09-30T10:00:30Z" """),
            Item(8, "locating"));
        string Flat(int index) => string.Join(", ", Stored(index).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + string.Concat(p.Value.Where(c => !char.IsWhiteSpace(c)))));
        var before = Enumerable.Range(0, 7).Select(Flat).ToList();
        _graph.Stub.Always("GET", CopiesRoute, 200, Values(Copy()));

        // Act
        await RunAtAsync(Check(), Utc(10, 1));

        // Assert
        Enumerable.Range(0, 7).Select(Flat).Append(Stored(7)["state"]).Should().Equal([.. before, "watching"]);
    }

    // AC-20: an unreadable store or one of a newer schema is never rewritten; the check reads no Graph and logs once.
    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{"schema":2,"next":1,"items":[]}""")]
    [InlineData("""{"schema":1,"next":0,"items":[]}""")]
    [InlineData("""{"schema":1,"next":1,"items":[{"id":"F1","session":"s1","to":[],"cc":[],"subject":"x","sent":"2026-09-30T10:00:00Z","state":"locating"}]}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"R1","session":"s1","to":[],"cc":[],"subject":"x","sent":"2026-09-30T10:00:00Z","state":"locating"}]}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"F1","session":5,"to":[],"cc":[],"subject":"x","sent":"2026-09-30T10:00:00Z","state":"locating"}]}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"F1","session":"s1","to":"carol@example.org","cc":[],"subject":"x","sent":"2026-09-30T10:00:00Z","state":"locating"}]}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"F1","session":"s1","to":[1],"cc":[],"subject":"x","sent":"2026-09-30T10:00:00Z","state":"locating"}]}""")]
    [InlineData("""{"schema":1,"next":2,"items":[{"id":"F1","session":"s1","to":[],"cc":[],"subject":"x","sent":"2026-09-30T10:00:00Z","state":"lost"}]}""")]
    public async Task Run_StoreUnreadable_UntouchedNoGraphLoggedOnce(string store)
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_harness.Root, "reminders"));
        File.WriteAllText(StoreFile, store);
        var check = Check();

        // Act
        await RunAtAsync(check, Utc(10, 10));
        await RunAtAsync(check, Utc(10, 11));

        // Assert
        new { Store = File.ReadAllText(StoreFile), GraphReads, Errors = _log.AtLevel(LogLevel.Error).Count() }
            .Should().BeEquivalentTo(new { Store = store, GraphReads = 0, Errors = 1 });
    }

    // AC-17: without a usable ZYGGY_TIMEZONE the check reads no Graph and logs once.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Mars/Base")]
    public async Task Run_TimeZoneMissingOrUnknown_NoGraphLoggedOnce(string? zone)
    {
        // Arrange
        Seed(Item(1, "locating"));
        _harness.Environment["ZYGGY_TIMEZONE"] = zone;
        var check = Check();

        // Act
        await RunAtAsync(check, Utc(10, 10));
        await RunAtAsync(check, Utc(10, 11));

        // Assert
        new { GraphReads, Errors = _log.AtLevel(LogLevel.Error).Count() }.Should().BeEquivalentTo(new { GraphReads = 0, Errors = 1 });
    }

    // AC-17: while another writer holds the store's lock, the check skips the run.
    [Fact]
    public async Task Run_StoreLocked_NoGraphRead()
    {
        // Arrange
        Seed(Item(1, "locating"));
        using var held = _harness.HoldLock();

        // Act
        await RunAtAsync(Check(), Utc(10, 10));

        // Assert
        GraphReads.Should().Be(0);
    }
}
