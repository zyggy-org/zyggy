using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 46 slice 6, AC-15, through the production host as <c>central</c> with an M365 instance and the stub Graph: with
/// <c>reminders.enabled</c>, the node's due check sends a due reminder's notice as one Graph <c>sendMail</c> from the owner's own mailbox
/// to itself, through the existing mail notifier, with the fixed text and never the reminder's text, and marks the reminder notified;
/// with <c>reminders.enabled: false</c> there is no due check and no Graph call.
/// </summary>
public sealed class ReminderNoticeTests : IAsyncLifetime
{
    private const string Mailbox = "alice@acme.example";

    private const string SendRoute = "/v1\\.0/users/[^/]+/sendMail$";

    private const string Marker = "pay the acme invoice canary-46-notice";

    private const string RefMarker = "INV-46-notice-canary";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);

    private NodeHostHarness _harness = null!;

    private PickupArchiveMemory _memory = null!;

    private DateTimeOffset? _quietSince;

    // Ten minutes ago, whole minutes, read the same by the seed and the assertion.
    private readonly DateTime _due = new DateTime(DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute, DateTimeKind.Unspecified).AddMinutes(-10);

    private string StateDir => Path.Combine(_memory.HomeDir, "state");

    private string RemindersFile => Path.Combine(StateDir, "reminders", "reminders.json");

    public async ValueTask InitializeAsync()
    {
        _memory = new PickupArchiveMemory(m365: true);
        await _memory.InitializeAsync();
        _memory.Graph.AllowOwnerMail(Mailbox);
        _harness = await NodeHostHarness.CreateAsync(CancellationToken.None);
        Dictionary<string, string?> environment = _memory.Env();
        environment["ZYGGY_STATE_DIR"] = StateDir;
        _harness.Environment = environment;
        SeedDueReminder();
    }

    public async ValueTask DisposeAsync()
    {
        await _harness.DisposeAsync();
        await _memory.DisposeAsync();
    }

    // AC-15: one sendMail from and to the owner's own mailbox, the fixed subject and lines, nothing of the reminder's text; R1 is notified.
    [Fact]
    public async Task Run_RemindersEnabled_DueReminderMailedToTheOwnersOwnMailbox()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        WriteNodeJson(new JsonObject { ["enabled"] = true });

        // Act
        int exit = await _harness.RunUntilAsync(() => Task.FromResult(Sends().Count == 1 && StoredState() == "notified"), Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        RecordedRequest send = Sends().Should().ContainSingle(Log()).Subject;
        using JsonDocument body = JsonDocument.Parse(send.Body!);
        JsonElement message = body.RootElement.GetProperty("message");
        new
        {
            Url = send.Uri.ToString(),
            Subject = message.GetProperty("subject").GetString(),
            Content = message.GetProperty("body").GetProperty("content").GetString(),
            To = message.GetProperty("toRecipients")[0].GetProperty("emailAddress").GetProperty("address").GetString(),
            Saved = body.RootElement.GetProperty("saveToSentItems").GetBoolean(),
            Leak = send.Body!.Contains(Marker, StringComparison.Ordinal) || send.Body.Contains(RefMarker, StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new
        {
            Url = "https://graph.microsoft.com/v1.0/users/" + Mailbox + "/sendMail",
            Subject = "Zyggy: 1 item for you",
            Content = "Reminder R1 is due (" + DueLocal().ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture) + ").\nAsk Zyggy \"list reminders\" or \"list follow-ups\".\n",
            To = Mailbox,
            Saved = false,
            Leak = false,
        }, Log());
    }

    // AC-15: reminders.enabled false → no due check: no Graph call at all, and the reminder stays open.
    [Fact]
    public async Task Run_RemindersDisabled_NoGraphCallAndReminderStaysOpen()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        WriteNodeJson(new JsonObject { ["enabled"] = false });

        // Act
        int exit = await _harness.RunUntilAsync(() => Task.FromResult(QuietFor(TimeSpan.FromSeconds(6))), Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        new { Graph = _memory.Graph.Requests.Count, State = StoredState() }.Should().BeEquivalentTo(new { Graph = 0, State = "open" }, Log());
    }

    // AC-15 (Behavior, Delivery): no M365 instance on Central → no notice and no Graph call; the node says once that notices are off.
    [Fact]
    public async Task Run_RemindersEnabledWithoutM365Instance_NoticesOffLoggedOnceNoGraphCall()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Dictionary<string, string?> environment = _memory.Env(withInstanceDir: false);
        environment["ZYGGY_STATE_DIR"] = StateDir;
        _harness.Environment = environment;
        WriteNodeJson(new JsonObject { ["enabled"] = true });

        // Act
        int exit = await _harness.RunUntilAsync(() => Task.FromResult(NoticesOffLines() == 1 && QuietFor(TimeSpan.FromSeconds(4))), Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        new { Off = NoticesOffLines(), Graph = _memory.Graph.Requests.Count, State = StoredState() }
            .Should().BeEquivalentTo(new { Off = 1, Graph = 0, State = "open" }, Log());
    }

    private int NoticesOffLines() => _harness.LogLines.Count(l => l.Contains("reminders: notices off", StringComparison.Ordinal));

    private void WriteNodeJson(JsonObject reminders)
    {
        string path = _harness.WriteNodeJson(machine: NodeHostHarness.Central);
        JsonNode json = JsonNode.Parse(File.ReadAllText(path))!;
        json["reminders"] = reminders;
        File.WriteAllText(path, json.ToJsonString());
    }

    // One open timed reminder R1, due ten minutes ago, as `zyggy remind add --overdue-ok` stores it (ZYGGY_TIMEZONE is UTC here).
    private void SeedDueReminder()
    {
        string due = DueLocal().ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(Path.GetDirectoryName(RemindersFile)!);
        File.WriteAllText(RemindersFile, $$"""
            {"schema":1,"next":2,"items":[{"id":"R1","text":"{{Marker}}","ref":"{{RefMarker}}","due_utc":"{{due}}:00Z","due_local":"{{due}}","kind":"time","state":"open","created":"{{due}}:00Z","changed":"{{due}}:00Z"}]}
            """);
    }

    private DateTime DueLocal() => _due;

    private string? StoredState()
    {
        try
        {
            using var stream = new FileStream(RemindersFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument document = JsonDocument.Parse(stream);
            return document.RootElement.GetProperty("items")[0].GetProperty("state").GetString();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null; // between the store's write and its rename
        }
    }

    private List<RecordedRequest> Sends() => [.. _memory.Graph.To(SendRoute)];

    private string Log() => string.Join('\n', _harness.LogLines);

    private void Services(IServiceCollection services) => services.AddSingleton(_memory.DriveOptions);

    private bool QuietFor(TimeSpan time)
    {
        _quietSince ??= DateTimeOffset.UtcNow;
        return DateTimeOffset.UtcNow - _quietSince > time;
    }
}
