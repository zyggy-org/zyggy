using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 46 slice 9, AC-16 (integration) and AC-18, end to end: the built <c>zyggy m365 log</c>, fed the PostToolUse hook JSON of an ok
/// send, writes a <c>locating</c> follow-up into Central's state directory; the production node host as <c>central</c> with an M365
/// instance, <c>reminders.enabled</c> and <c>followups.enabled</c>, over the stub Graph and a clock three minutes after the send, finds the
/// Sent Items copy, sees the NDR in its conversation at the 2-minute check and mails the owner one fixed-text "not delivered" notice.
/// </summary>
public sealed class FollowUpBounceTests : IAsyncLifetime
{
    private const string Mailbox = "alice@acme.example";

    private const string SendRoute = "/v1\\.0/users/[^/]+/sendMail$";

    private const string CopiesRoute = @"/mailFolders/sentitems/messages\?\$filter=sentDateTime ge \S+ and sentDateTime le ";

    private const string NdrRoute = @"/mailFolders/inbox/messages\?\$filter=receivedDateTime ge .*REPORT\.IPM\.Note\.NDR";

    // The subject and recipients of the golden hook fixture hook-post-send-ok.json.
    private const string Subject = "Zyggy D7 test";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);

    private static readonly TimeSpan Ahead = TimeSpan.FromMinutes(3);

    private NodeHostHarness _harness = null!;

    private PickupArchiveMemory _memory = null!;

    private DateTimeOffset? _quietSince;

    private string StateDir => Path.Combine(_memory.HomeDir, "state");

    private string FollowUpsFile => Path.Combine(StateDir, "reminders", "followups.json");

    private string ActionsFile => Path.Combine(StateDir, "m365", "actions.jsonl");

    public async ValueTask InitializeAsync()
    {
        _memory = new PickupArchiveMemory(m365: true);
        await _memory.InitializeAsync();
        _memory.Graph.AllowOwnerMail(Mailbox);
        _harness = await NodeHostHarness.CreateAsync(CancellationToken.None);
        _harness.Environment = Env();
    }

    public async ValueTask DisposeAsync()
    {
        await _harness.DisposeAsync();
        await _memory.DisposeAsync();
    }

    // AC-16 (integration), AC-18: the ok send logged by the binary is located, its NDR found, and one "not delivered" notice mailed to
    // the owner's own mailbox with the send's local time and nothing of the subject or the addresses; the follow-up is bounced and told.
    [Fact]
    public async Task LogThenNode_OkSendWithNdr_BouncedAndOneNotDeliveredNotice()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        WriteNodeJson(followUps: true);
        ZyggyRun log = await LogAsync(Fixture("post-send-ok"), ct);
        DateTimeOffset sent = StoredSent();
        _memory.Graph.Always("GET", CopiesRoute, 200, Values(Copy(sent.AddSeconds(5))));
        _memory.Graph.Always("GET", NdrRoute, 200, Values(Ndr(sent.AddSeconds(90))));

        // Act
        int exit = await _harness.RunUntilAsync(() => Task.FromResult(Sends().Count == 1 && Stored("told") is not null), Limit, ct, Services);

        // Assert
        RecordedRequest send = Sends().Should().ContainSingle(Log()).Subject;
        using JsonDocument body = JsonDocument.Parse(send.Body!);
        JsonElement message = body.RootElement.GetProperty("message");
        new
        {
            LogExit = log.ExitCode,
            log.Stderr,
            Exit = exit,
            Subject = message.GetProperty("subject").GetString(),
            Content = message.GetProperty("body").GetProperty("content").GetString(),
            To = message.GetProperty("toRecipients")[0].GetProperty("emailAddress").GetProperty("address").GetString(),
            Leak = send.Body!.Contains(Subject, StringComparison.Ordinal) || send.Body.Contains("example.org", StringComparison.Ordinal),
            State = Stored("state"),
            Conversation = Stored("conversation_id"),
            NonGetReads = _memory.Graph.Requests.Count(r => r.Uri.Host == "graph.microsoft.com" && r.Method != HttpMethod.Get && !r.Uri.AbsolutePath.EndsWith("/sendMail", StringComparison.Ordinal)),
        }.Should().BeEquivalentTo(new
        {
            LogExit = 0,
            Stderr = string.Empty,
            Exit = 0,
            Subject = "Zyggy: 1 item for you",
            Content = "Mail follow-up F1: not delivered (sent " + sent.UtcDateTime.ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture) + ").\nAsk Zyggy \"list reminders\" or \"list follow-ups\".\n",
            To = Mailbox,
            Leak = false,
            State = "bounced",
            Conversation = "CONV1",
            NonGetReads = 0,
        }, Log());
    }

    // AC-16 (integration): followups.enabled false → the binary writes the action-log row but no follow-up, and the node reads no mail.
    [Fact]
    public async Task LogThenNode_FollowUpsDisabled_RowButNoFollowUpAndNoMailRead()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        WriteNodeJson(followUps: false);

        // Act
        ZyggyRun log = await LogAsync(Fixture("post-send-ok"), ct);
        int exit = await _harness.RunUntilAsync(() => Task.FromResult(QuietFor(TimeSpan.FromSeconds(6))), Limit, ct, Services);

        // Assert
        new { log.ExitCode, Rows = File.ReadAllLines(ActionsFile).Length, FollowUps = File.Exists(FollowUpsFile), Exit = exit, Graph = _memory.Graph.Requests.Count }
            .Should().BeEquivalentTo(new { ExitCode = 0, Rows = 1, FollowUps = false, Exit = 0, Graph = 0 }, Log());
    }

    // AC-18 (Failure modes): the instance's Graph reader does not open (no m365.json) → no follow-up check and no Graph call; logged once.
    [Fact]
    public async Task Node_GraphReaderDoesNotOpen_CheckOffLoggedOnceNoGraphCall()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        WriteNodeJson(followUps: true);
        File.Delete(Path.Combine(_memory.InstanceDir, "m365.json"));

        // Act
        int exit = await _harness.RunUntilAsync(() => Task.FromResult(CheckOffLines() == 1 && QuietFor(TimeSpan.FromSeconds(4))), Limit, ct, Services);

        // Assert
        string off = _harness.LogLines.Single(l => l.Contains("follow-ups: check off", StringComparison.Ordinal));
        new { Exit = exit, Off = CheckOffLines(), Reason = off[(off.IndexOf("each minute): ", StringComparison.Ordinal) + 14)..].Contains("m365.json", StringComparison.Ordinal), Graph = _memory.Graph.Requests.Count }
            .Should().BeEquivalentTo(new { Exit = 0, Off = 1, Reason = true, Graph = 0 }, Log());
    }

    // AC-16 (integration): an error status writes no follow-up; a store that cannot be written keeps the row and exit 0 with one line.
    [Theory]
    [InlineData("post-send-error", false)]
    [InlineData("post-send-ok", true)]
    public async Task Log_ErrorStatusOrStoreUnwritable_RowKeptExitZeroNoFollowUp(string fixture, bool blockStore)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        WriteNodeJson(followUps: true);
        if (blockStore)
        {
            Directory.CreateDirectory(StateDir);
            File.WriteAllText(Path.Combine(StateDir, "reminders"), "not a directory");
        }

        // Act
        ZyggyRun log = await LogAsync(Fixture(fixture), ct);

        // Assert
        new
        {
            log.ExitCode,
            Rows = File.ReadAllLines(ActionsFile).Length,
            FollowUps = File.Exists(FollowUpsFile),
            Lines = log.Stderr.Count(c => c == '\n'),
            Says = log.Stderr.StartsWith("m365-log: follow-up not recorded: ", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { ExitCode = 0, Rows = 1, FollowUps = false, Lines = blockStore ? 1 : 0, Says = blockStore }, log.Stderr);
    }

    private static string Fixture(string name) => File.ReadAllText(M365InstanceFixture.Golden("m365", "fixtures", $"hook-{name}.json"));

    private static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Copy(DateTimeOffset sent) =>
        $$$"""{"subject":"{{{Subject}}}","toRecipients":[{"emailAddress":{"name":"C","address":"carol@example.org"}}],"ccRecipients":[{"emailAddress":{"name":"D","address":"dave@example.org"}}],"sentDateTime":"{{{Iso(sent)}}}","conversationId":"CONV1","internetMessageId":"<m1@acme.example>"}""";

    private static string Ndr(DateTimeOffset received) =>
        $$"""{"subject":"Undeliverable: {{Subject}}","receivedDateTime":"{{Iso(received)}}","conversationId":"CONV1"}""";

    private static string Values(params string[] items) => """{"value":[""" + string.Join(',', items) + "]}";

    private Dictionary<string, string?> Env()
    {
        Dictionary<string, string?> environment = _memory.Env();
        environment["ZYGGY_STATE_DIR"] = StateDir;
        return environment;
    }

    private Task<ZyggyRun> LogAsync(string hook, CancellationToken ct)
    {
        Dictionary<string, string?> environment = Env();
        environment["ZYGGY_NODE_JSON"] = _harness.NodeJsonPath;
        return ZyggyCli.RunAsync(["m365", "log"], environment, hook, _memory.HomeDir, ct);
    }

    private void WriteNodeJson(bool followUps)
    {
        string path = _harness.WriteNodeJson(machine: NodeHostHarness.Central);
        JsonNode json = JsonNode.Parse(File.ReadAllText(path))!;
        json["reminders"] = new JsonObject { ["enabled"] = true };
        json["followups"] = new JsonObject { ["enabled"] = followUps };
        File.WriteAllText(path, json.ToJsonString());
    }

    private DateTimeOffset StoredSent() =>
        DateTimeOffset.Parse(Stored("sent")!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private string? Stored(string key)
    {
        try
        {
            using var stream = new FileStream(FollowUpsFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument document = JsonDocument.Parse(stream);
            return document.RootElement.GetProperty("items")[0].TryGetProperty(key, out JsonElement value) ? value.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null; // between the store's write and its rename
        }
    }

    private int CheckOffLines() => _harness.LogLines.Count(l => l.Contains("follow-ups: check off", StringComparison.Ordinal));

    private List<RecordedRequest> Sends() => [.. _memory.Graph.To(SendRoute)];

    private string Log() => string.Join('\n', _harness.LogLines);

    private void Services(IServiceCollection services) => services
        .AddSingleton(_memory.DriveOptions)
        .AddSingleton<TimeProvider>(new OffsetClock(Ahead));

    private bool QuietFor(TimeSpan time)
    {
        _quietSince ??= DateTimeOffset.UtcNow;
        return DateTimeOffset.UtcNow - _quietSince > time;
    }

    /// <summary>The system clock moved forward: the node runs as if the send were <see cref="Ahead"/> ago.</summary>
    private sealed class OffsetClock(TimeSpan offset) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + offset;
    }
}
