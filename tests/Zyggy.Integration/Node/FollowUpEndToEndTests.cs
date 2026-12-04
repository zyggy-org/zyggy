using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 46 slice 11, AC-22 and AC-9 (follow-up part), end to end over one state directory: the built <c>zyggy m365 log</c> records two
/// ok sends from their PostToolUse hook JSON; the owner sets a 5-day reply watch on the second with the built <c>zyggy followup reply</c>;
/// a brief is made; Central's production node host, over the stub Graph, finds both Sent Items copies, sees the first mail's NDR three
/// minutes after the send and mails a "not delivered" notice; run again five days and an hour later, it finds no reply to the second and
/// mails a "no reply" notice. The next brief, made in process by <c>zyggy m365 brief</c> (every day a weekend day and the ideas run off,
/// so it makes no Graph call and no model run), lists both follow-ups, told since the previous brief, in its "Reminders and follow-ups"
/// section.
/// </summary>
public sealed class FollowUpEndToEndTests : IAsyncLifetime
{
    private const string Mailbox = "alice@acme.example";

    private const string SendRoute = "/v1\\.0/users/[^/]+/sendMail$";

    private const string CopiesRoute = @"/mailFolders/sentitems/messages\?\$filter=sentDateTime ge \S+ and sentDateTime le ";

    private const string NdrRoute = @"/mailFolders/inbox/messages\?\$filter=receivedDateTime ge .*REPORT\.IPM\.Note\.NDR";

    private const string ConversationRoute = @"/messages\?\$filter=conversationId eq ";

    // The subject of the golden hook fixture hook-post-send-ok.json, and the second send's subject.
    private const string Bounced = "Zyggy D7 test";

    private const string Unanswered = "Invoice 2026-41 question";

    // The fixture's first recipient entry: its display name "N" is replaced by a real-looking one for the first send.
    private const string FixtureCarol = "\"name\":\"N\",\"address\":\"carol@example.org\"";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);

    private static readonly int[] AllZero = [0, 0, 0, 0, 0, 0, 0];

    private static readonly string[] EndStates = ["bounced", "no_reply"];

    private static readonly TimeSpan BounceAhead = TimeSpan.FromMinutes(3);

    private static readonly TimeSpan NoReplyAhead = TimeSpan.FromDays(5) + TimeSpan.FromHours(1);

    private readonly M365RunHarness _brief = new("""{"brief":{"weekend_days":["Monday","Tuesday","Wednesday","Thursday","Friday","Saturday","Sunday"],"ideas_cap":0}}""");

    private NodeHostHarness _harness = null!;

    private PickupArchiveMemory _memory = null!;

    private string StateDir => _brief.Fixture.StateDirectory;

    private string FollowUpsFile => Path.Combine(StateDir, "reminders", "followups.json");

    public async ValueTask InitializeAsync()
    {
        _memory = new PickupArchiveMemory(m365: true);
        await _memory.InitializeAsync();
        _memory.Graph.AllowOwnerMail(Mailbox);
        _harness = await NodeHostHarness.CreateAsync(CancellationToken.None);
        _harness.Environment = Env();
        string path = _harness.WriteNodeJson(machine: NodeHostHarness.Central);
        JsonNode json = JsonNode.Parse(File.ReadAllText(path))!;
        json["reminders"] = new JsonObject { ["enabled"] = true };
        json["followups"] = new JsonObject { ["enabled"] = true };
        File.WriteAllText(path, json.ToJsonString());
    }

    public async ValueTask DisposeAsync()
    {
        await _harness.DisposeAsync();
        await _memory.DisposeAsync();
        _brief.Dispose();
    }

    // AC-22, AC-9: one send whose NDR arrives and one send without a reply over 5 days → one "not delivered" and one "no reply" notice
    // to the owner's own mailbox, and both follow-ups in the next brief; the brief before them lists neither.
    [Fact]
    public async Task LogNodeBrief_BounceAndNoReply_TwoNoticesAndBothLinesInTheNextBrief()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        ZyggyRun first = await CliAsync(["m365", "log"], Fixture().Replace(FixtureCarol, "\"name\":\"Carol Example\",\"address\":\"carol@example.org\"", StringComparison.Ordinal), ct);
        ZyggyRun second = await CliAsync(["m365", "log"], Fixture().Replace(Bounced, Unanswered, StringComparison.Ordinal).Replace("\"name\":\"N\",", string.Empty, StringComparison.Ordinal), ct);
        ZyggyRun watch = await CliAsync(["followup", "reply", "F2", "--days", "5"], null, ct);
        DateTimeOffset sent1 = StoredSent(0);
        DateTimeOffset sent2 = StoredSent(1);
        _memory.Graph.Always("GET", CopiesRoute, 200, Values(Copy(Bounced, "carol@example.org", sent1, "CONV1"), Copy(Unanswered, "carol@example.org", sent2, "CONV2")));
        _memory.Graph.Always("GET", NdrRoute, 200, Values(Ndr(sent1.AddSeconds(90))));
        _memory.Graph.Always("GET", ConversationRoute, 200, Values());
        DateTimeOffset previousBrief = DateTimeOffset.UtcNow.AddMinutes(1);
        var (before, beforeConsole) = await BriefAsync(previousBrief, ct);

        // Act
        int bounceExit = await _harness.RunUntilAsync(() => Task.FromResult(Sends().Count == 1 && Stored(0, "told") is not null), Limit, ct, Clock(BounceAhead));
        int noReplyExit = await _harness.RunUntilAsync(() => Task.FromResult(Sends().Count == 2 && Stored(1, "told") is not null), Limit, ct, Clock(NoReplyAhead));
        DateTimeOffset nextBrief = DateTimeOffset.UtcNow + NoReplyAhead + TimeSpan.FromHours(1);
        var (after, afterConsole) = await BriefAsync(nextBrief, ct);

        // Assert
        new
        {
            Runs = new[] { first.ExitCode, second.ExitCode, watch.ExitCode, bounceExit, noReplyExit, before, after },
            Notices = Sends().Select(Content).ToArray(),
            Leak = Sends().Any(s => s.Body!.Contains(Bounced, StringComparison.Ordinal) || s.Body.Contains(Unanswered, StringComparison.Ordinal) || s.Body.Contains("example.org", StringComparison.Ordinal)),
            States = new[] { Stored(0, "state"), Stored(1, "state") },
            Before = Section(BriefDate(previousBrief)),
            After = Section(BriefDate(nextBrief)),
            AddressInBrief = Section(BriefDate(nextBrief))?.Contains('@', StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new
        {
            Runs = AllZero,
            Notices = new[]
            {
                $"Mail follow-up F1: not delivered (sent {Short(sent1)}).\nAsk Zyggy \"list reminders\" or \"list follow-ups\".\n",
                $"Mail follow-up F2: no reply in 5 days (sent {Short(sent2)}).\nAsk Zyggy \"list reminders\" or \"list follow-ups\".\n",
            },
            Leak = false,
            States = EndStates,
            Before = (string?)null,
            After = "## Reminders and follow-ups\n"
                + $"- F1 not delivered: Carol Example \"{Bounced}\", sent {Long(sent1)}\n"
                + $"- F2 no reply in 5 days: \"{Unanswered}\", sent {Long(sent2)}\n",
            AddressInBrief = false,
        }, string.Join('\n', [watch.Stderr, beforeConsole, afterConsole, .. _harness.LogLines]));
    }

    private static string Fixture() => File.ReadAllText(M365InstanceFixture.Golden("m365", "fixtures", "hook-post-send-ok.json"));

    private static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Short(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, BriefZone).ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture);

    // Every run here (node, CLI, brief) has ZYGGY_TIMEZONE set to Brussels, so the notices and the brief show the owner's local time on
    // every OS, never the m365.json zone or UTC: the IANA id where the OS resolves it, the Windows id on Windows (no ICU needed).
    private static string ZoneId => OperatingSystem.IsWindows() ? "Romance Standard Time" : "Europe/Brussels";

    private static TimeZoneInfo BriefZone => TimeZoneInfo.FindSystemTimeZoneById(ZoneId);

    private static string Long(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, BriefZone).ToString("ddd d MMM yyyy HH:mm", CultureInfo.InvariantCulture);

    private static string BriefDate(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, BriefZone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // The hook fixture's recipients: carol to, dave cc.
    private static string Copy(string subject, string to, DateTimeOffset sent, string conversation) =>
        $$$"""{"subject":"{{{subject}}}","toRecipients":[{"emailAddress":{"name":"C","address":"{{{to}}}"}}],"ccRecipients":[{"emailAddress":{"name":"D","address":"dave@example.org"}}],"sentDateTime":"{{{Iso(sent.AddSeconds(5))}}}","conversationId":"{{{conversation}}}","internetMessageId":"<{{{conversation}}}@acme.example>"}""";

    private static string Ndr(DateTimeOffset received) =>
        $$"""{"subject":"Undeliverable: {{Bounced}}","receivedDateTime":"{{Iso(received)}}","conversationId":"CONV1"}""";

    private static string Values(params string[] items) => """{"value":[""" + string.Join(',', items) + "]}";

    private static string Content(RecordedRequest send)
    {
        using JsonDocument body = JsonDocument.Parse(send.Body!);
        return body.RootElement.GetProperty("message").GetProperty("body").GetProperty("content").GetString()!;
    }

    private Dictionary<string, string?> Env()
    {
        Dictionary<string, string?> environment = _memory.Env();
        environment["ZYGGY_STATE_DIR"] = StateDir;
        environment["ZYGGY_TIMEZONE"] = ZoneId;
        return environment;
    }

    // The owner's attended session: the job's own ZYGGY_HOOKS=off is not passed on.
    private Task<ZyggyRun> CliAsync(string[] args, string? stdin, CancellationToken ct)
    {
        Dictionary<string, string?> environment = Env();
        environment["ZYGGY_NODE_JSON"] = _harness.NodeJsonPath;
        environment["ZYGGY_HOOKS"] = null;
        return ZyggyCli.RunAsync(args, environment, stdin, _memory.HomeDir, ct);
    }

    private async Task<(int Exit, string Console)> BriefAsync(DateTimeOffset at, CancellationToken ct)
    {
        Dictionary<string, string?> environment = _brief.Env();
        environment["ZYGGY_TIMEZONE"] = ZoneId;
        ActingModelRunner model = _brief.Model(_ => "brief-ideas-ok");
        var (exit, console) = await M365InProcess.RunAsync(environment, _brief.Graph, ["brief"], new FakeTimeProvider(at), model: _ => model, cancellationToken: ct);
        return (exit, console.Stderr + console.Stdout);
    }

    // The brief's "Reminders and follow-ups" section up to its blank line, or null without one.
    private string? Section(string date)
    {
        string markdown = File.ReadAllText(Path.Combine(StateDir, "brief", $"brief-{date}.md"));
        int start = markdown.IndexOf("## Reminders and follow-ups\n", StringComparison.Ordinal);
        return start < 0 ? null : markdown[start..(markdown.IndexOf("\n\n", start, StringComparison.Ordinal) + 1)];
    }

    private DateTimeOffset StoredSent(int index) =>
        DateTimeOffset.Parse(Stored(index, "sent")!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private string? Stored(int index, string key)
    {
        try
        {
            using var stream = new FileStream(FollowUpsFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument document = JsonDocument.Parse(stream);
            return document.RootElement.GetProperty("items")[index].TryGetProperty(key, out JsonElement value) ? value.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null; // between the store's write and its rename
        }
    }

    private List<RecordedRequest> Sends() => [.. _memory.Graph.To(SendRoute)];

    private Action<IServiceCollection> Clock(TimeSpan ahead) => services => services
        .AddSingleton(_memory.DriveOptions)
        .AddSingleton<TimeProvider>(new OffsetClock(ahead));

    /// <summary>The system clock moved forward: the node runs as if the sends were <paramref name="offset"/> ago.</summary>
    private sealed class OffsetClock(TimeSpan offset) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + offset;
    }
}
