using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 67 slice 14 (D4, BR-17), AC-18, through the production host as <c>central</c> with an M365 instance, reminders and follow-ups on,
/// the recording stub Graph and a clock three minutes ahead: a waiting item (a paused mandate), a due reminder and a bounced follow-up
/// cause no Graph <c>sendMail</c> at all; the item is on <c>zyggy work --waiting</c>, the reminder is <c>due</c> in <c>zyggy remind list</c>
/// and in the brief, the follow-up is in <c>zyggy followup list --all</c> (where an ended one has always been listed) and in the brief; a reminder stored <c>notified</c> before the upgrade
/// is listed as due in the text list, its stored state and its <c>--json</c> word unchanged. Without an M365 instance the reminder still
/// becomes <c>due</c>.
/// </summary>
[Trait("Category", "Integration")]
public sealed class NoOwnerMailTests : IAsyncLifetime
{
    private const string Project = "shop";

    private const string Desk = "central-desk";

    private const string Mailbox = "alice@acme.example";

    private const string SendRoute = "/v1\\.0/users/[^/]+/sendMail$";

    private const string CopiesRoute = @"/mailFolders/sentitems/messages\?\$filter=sentDateTime ge \S+ and sentDateTime le ";

    private const string NdrRoute = @"/mailFolders/inbox/messages\?\$filter=receivedDateTime ge .*REPORT\.IPM\.Note\.NDR";

    // The subject of the golden hook fixture hook-post-send-ok.json.
    private const string Subject = "Zyggy D7 test";

    private const string Marker = "pay the acme invoice canary-67-no-mail";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Central;

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);

    private static readonly TimeSpan Ahead = TimeSpan.FromMinutes(3);

    private static readonly int[] AllZero = [0, 0, 0, 0, 0, 0, 0];

    private static readonly string[] DueThenNotified = ["due", "notified"];

    private readonly M365RunHarness _brief = new("""{"brief":{"weekend_days":["Monday","Tuesday","Wednesday","Thursday","Friday","Saturday","Sunday"],"ideas_cap":0}}""");

    // Yesterday and the day before, as local (UTC) days: a day reminder of yesterday is past its dayNotifyAt whenever the test runs.
    private readonly DateOnly _yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);

    private NodeHostHarness _harness = null!;

    private PickupArchiveMemory _memory = null!;

    private SupervisorScript _model = null!;

    private int _sequence;

    private DateTimeOffset? _quietSince;

    private string StateDir => _brief.Fixture.StateDirectory;

    private string RemindersFile => Path.Combine(StateDir, "reminders", "reminders.json");

    private string FollowUpsFile => Path.Combine(StateDir, "reminders", "followups.json");

    public async ValueTask InitializeAsync()
    {
        CancellationToken ct = CancellationToken.None;
        _memory = new PickupArchiveMemory(m365: true);
        await _memory.InitializeAsync();
        _memory.Graph.AllowOwnerMail(Mailbox);
        _harness = await NodeHostHarness.CreateAsync(ct);
        _model = new SupervisorScript(_harness);
        _harness.Environment = Env();
        await _harness.ProjectAsync(ct, name: Desk);
        string path = _harness.WriteNodeJson(machine: Central);
        JsonNode json = JsonNode.Parse(File.ReadAllText(path))!;
        json["supervision"] = new JsonObject { ["project"] = Desk };
        json["reminders"] = new JsonObject { ["enabled"] = true };
        json["followups"] = new JsonObject { ["enabled"] = true };
        File.WriteAllText(path, json.ToJsonString());
        var registry = new RegistryDocument(Acme, HomeLaptop, RegistryOs.Windows, DateTimeOffset.UtcNow.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(Acme, HomeLaptop), registry.Serialize(), "seed: home-laptop registry", ct);
        SeedReminders();
    }

    public async ValueTask DisposeAsync()
    {
        await _harness.DisposeAsync();
        await _memory.DisposeAsync();
        _brief.Dispose();
    }

    // AC-18: a waiting item, a due reminder and a bounced follow-up → zero sendMail requests; each is still shown to the owner, and the
    // reminder stored notified before the upgrade reads as due in the text list while its stored word stays notified.
    [Fact]
    public async Task Run_WaitingItemDueReminderBouncedFollowUp_NoSendMailAndEachListed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedPausedMandateAsync(ct);
        ZyggyRun log = await CliAsync(["m365", "log"], File.ReadAllText(M365InstanceFixture.Golden("m365", "fixtures", "hook-post-send-ok.json")), ct);
        DateTimeOffset sent = DateTimeOffset.Parse(StoredFollowUp("sent")!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        _memory.Graph.Always("GET", CopiesRoute, 200, Values(Copy(sent.AddSeconds(5))));
        _memory.Graph.Always("GET", NdrRoute, 200, Values(Ndr(sent.AddSeconds(90))));

        // Act: run until all three exist, then five seconds on, so a mail the node would send has gone out
        int exit = await _harness.RunUntilAsync(
            async () => StoredReminder(0) == "due"
                && StoredFollowUp("told") is not null
                && await DecisionsAsync(ct) > 0
                && QuietFor(TimeSpan.FromSeconds(5)),
            Limit,
            ct,
            Services);
        (int waitingExit, VerbConsole waiting) = await WorkWaitingAsync(ct);
        ZyggyRun reminders = await CliAsync(["remind", "list"], null, ct);
        ZyggyRun remindersJson = await CliAsync(["remind", "list", "--json"], null, ct);
        ZyggyRun followUps = await CliAsync(["followup", "list", "--all"], null, ct);
        (int briefExit, string brief) = await BriefAsync(DateTimeOffset.UtcNow + TimeSpan.FromHours(1), ct);

        // Assert
        new
        {
            Runs = new[] { log.ExitCode, exit, waitingExit, reminders.ExitCode, remindersJson.ExitCode, followUps.ExitCode, briefExit },
            Sends = Sends().Count,
            Waiting = waiting.Stdout.Contains(mandate.Value, StringComparison.Ordinal),
            Stored = new[] { StoredReminder(0), StoredReminder(1) },
            ReminderLines = reminders.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(':')[0]).ToArray(),
            JsonWords = remindersJson.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement.GetProperty("state").GetString()).ToArray(),
            FollowUp = followUps.Stdout.StartsWith("F1 bounced ", StringComparison.Ordinal),
            FollowUpState = StoredFollowUp("state"),
            BriefReminder = brief.Contains("\n- R1 overdue, due ", StringComparison.Ordinal),
            BriefFollowUp = brief.Contains("\n- F1 not delivered: ", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new
        {
            Runs = AllZero,
            Sends = 0,
            Waiting = true,
            Stored = DueThenNotified,
            ReminderLines = new[] { "R1 due " + Display(_yesterday) + " (day) due", "R2 due " + Display(_yesterday.AddDays(-1)) + " (day) due" },
            JsonWords = DueThenNotified,
            FollowUp = true,
            FollowUpState = "bounced",
            BriefReminder = true,
            BriefFollowUp = true,
        }, string.Join('\n', [waiting.Stderr, reminders.Stdout, reminders.Stderr, followUps.Stdout, followUps.Stderr, brief, .. _harness.LogLines]));
    }

    // AC-18: without an M365 instance on Central the reminder check still runs: the reminder becomes due, and no Graph call is made.
    [Fact]
    public async Task Run_RemindersEnabledWithoutM365Instance_ReminderBecomesDue()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Dictionary<string, string?> environment = Env();
        environment.Remove("ZYGGY_INSTANCE_DIR");
        _harness.Environment = environment;

        // Act
        int exit = await _harness.RunUntilAsync(() => Task.FromResult(StoredReminder(0) == "due"), Limit, ct, Services);

        // Assert
        new { Exit = exit, State = StoredReminder(0), Graph = _memory.Graph.Requests.Count }
            .Should().BeEquivalentTo(new { Exit = 0, State = "due", Graph = 0 }, string.Join('\n', _harness.LogLines));
    }

    private static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Display(DateOnly day) => day.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);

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

    // R1: an open day reminder of yesterday; R2: a day reminder of the day before, notified by an older node's mail.
    private void SeedReminders()
    {
        string day1 = _yesterday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string day2 = _yesterday.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(Path.GetDirectoryName(RemindersFile)!);
        File.WriteAllText(RemindersFile, $$"""
            {"schema":1,"next":3,"items":[{"id":"R1","text":"{{Marker}}","due_utc":"{{day1}}T00:00:00Z","due_local":"{{day1}}","kind":"day","state":"open","created":"{{day2}}T00:00:00Z","changed":"{{day2}}T00:00:00Z"},{"id":"R2","text":"call alice","due_utc":"{{day2}}T00:00:00Z","due_local":"{{day2}}","kind":"day","state":"notified","created":"{{day2}}T00:00:00Z","changed":"{{day2}}T00:00:00Z","notified":"{{day2}}T08:00:00Z"}]}
            """);
    }

    /// <summary>A mandate whose three newest reports failed: paused, so the node writes its escalate and the owner's list holds it.</summary>
    private async Task<EnvelopeId> SeedPausedMandateAsync(CancellationToken ct)
    {
        DateTimeOffset granted = DateTimeOffset.UtcNow.AddHours(-1);
        EnvelopeId id = EnvelopeId.New(granted);
        var fields = new MandateFields(Project, "Build the shop", ["Read", "Edit"], 10, granted.AddDays(3), Spec: "_specs/12-shop.md", SpecCommit: "0123456789abcdef0123456789abcdef01234567");
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, id, Central, HomeLaptop, granted), fields);
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(mandate, TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), id), EnvelopeWriter.Serialize(signed.Envelope!), "acme mandate " + id.Value + " central→home-laptop", ct);
        for (var minutes = 15; minutes >= 5; minutes -= 5)
        {
            DateTimeOffset created = DateTimeOffset.UtcNow.AddMinutes(-minutes).AddMilliseconds(++_sequence);
            await _harness.Bus.SeedSignedReportAsync(
                HomeLaptop,
                Central,
                EnvelopeId.New(created.AddMinutes(-2)),
                TestKeys.Acme1,
                _harness.Store,
                "claude_error: failed\n",
                created: created,
                fields: new ReportFields(ReportStatus.Failed, "claude_error", NumTurns: 3, Model: "claude-test", Mandate: id, Step: "slice 1"),
                ct: ct);
        }

        return id;
    }

    // The decisions on the bare repository's main: the node-written escalate of the paused mandate.
    private async Task<int> DecisionsAsync(CancellationToken ct)
    {
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", BusPaths.Decisions(Acme, Central)], ct);
        return listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Count(p => p.EndsWith(".md", StringComparison.Ordinal));
    }

    // The owner's attended session: the job's own ZYGGY_HOOKS=off is not passed on.
    private Task<ZyggyRun> CliAsync(string[] args, string? stdin, CancellationToken ct)
    {
        Dictionary<string, string?> environment = Env();
        environment["ZYGGY_NODE_JSON"] = _harness.NodeJsonPath;
        environment["ZYGGY_HOOKS"] = null;
        return ZyggyCli.RunAsync(args, environment, stdin, _memory.HomeDir, ct);
    }

    private Task<(int Exit, VerbConsole Console)> WorkWaitingAsync(CancellationToken ct)
    {
        Dictionary<string, string?> environment = Env();
        environment["ZYGGY_NODE_JSON"] = _harness.NodeJsonPath;
        return ZyggyCliInProcess.RunAsync(
            ["work", "--waiting"],
            environment,
            s =>
            {
                s.Configure<GitHubBusOptions>(o =>
                {
                    o.HandlerFactory = () => _harness.Head;
                    o.GitEnvironment = _harness.Bus.GitEnvironment;
                    o.Jitter = () => 0;
                });
                s.AddSingleton<IProcessRunner>(_harness.Hooks);
            },
            ct: ct).WaitAsync(TimeSpan.FromMinutes(3), ct);
    }

    private async Task<(int Exit, string Markdown)> BriefAsync(DateTimeOffset at, CancellationToken ct)
    {
        Dictionary<string, string?> environment = _brief.Env();
        environment["ZYGGY_TIMEZONE"] = "UTC";
        ActingModelRunner model = _brief.Model(_ => "brief-ideas-ok");
        var (exit, console) = await M365InProcess.RunAsync(environment, _brief.Graph, ["brief"], new FakeTimeProvider(at), model: _ => model, cancellationToken: ct);
        string date = at.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string file = Path.Combine(StateDir, "brief", $"brief-{date}.md");
        return (exit, File.Exists(file) ? File.ReadAllText(file) : console.Stderr + console.Stdout);
    }

    private string? StoredReminder(int index) => Stored(RemindersFile, index, "state");

    private string? StoredFollowUp(string key) => Stored(FollowUpsFile, 0, key);

    private static string? Stored(string file, int index, string key)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument document = JsonDocument.Parse(stream);
            return document.RootElement.GetProperty("items")[index].TryGetProperty(key, out JsonElement value) ? value.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null; // not written yet, or between the store's write and its rename
        }
    }

    private List<RecordedRequest> Sends() => [.. _memory.Graph.To(SendRoute)];

    private void Services(IServiceCollection services)
    {
        _model.Register(services);
        services.AddSingleton(_memory.DriveOptions);
        services.AddSingleton<TimeProvider>(new OffsetClock(Ahead));
    }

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
