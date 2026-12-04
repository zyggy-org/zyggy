using System.Globalization;
using System.Text.Json;

using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 46 slice 10 (AC-21, AC-5) from the built binary: <c>zyggy followup reply | list | cancel</c> as the reminders skill's Bash call
/// runs it, against a temp <c>ZYGGY_STATE_DIR</c> holding the follow-ups <c>zyggy m365 log</c> wrote, Central's <c>node.json</c> with
/// <c>followups.maxReplyDays: 10</c>, the real clock and <c>ZYGGY_TIMEZONE=UTC</c>.
/// </summary>
public sealed class FollowUpReplyCommandTests : IDisposable
{
    private readonly ScratchDirectory _scratch = new();

    private readonly DateTimeOffset _sent = DateTimeOffset.UtcNow.AddHours(-1);

    public FollowUpReplyCommandTests()
    {
        Directory.CreateDirectory(ReminderDir);
        var localPath = JsonSerializer.Serialize(_scratch.Path.Replace('\\', '/'));
        File.WriteAllText(NodeJson, $$"""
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
    }

    public void Dispose() => _scratch.Dispose();

    private string State => Path.Combine(_scratch.Path, "state");

    private string ReminderDir => Path.Combine(State, "reminders");

    private string StoreFile => Path.Combine(ReminderDir, "followups.json");

    private string NodeJson => Path.Combine(_scratch.Path, "node.json");

    private string Sent => _sent.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private Dictionary<string, string?> Env(bool unattended = false, string? session = null) => new()
    {
        ["HOME"] = Path.Combine(_scratch.Path, "home"),
        ["ZYGGY_STATE_DIR"] = State,
        ["ZYGGY_TIMEZONE"] = "UTC",
        ["ZYGGY_NODE_JSON"] = NodeJson,
        ["ZYGGY_HOOKS"] = unattended ? "off" : null,
        ["CLAUDE_SESSION_ID"] = session,
    };

    private Task<ZyggyRun> FollowUp(Dictionary<string, string?> env, params string[] args) =>
        ZyggyCli.RunAsync(["followup", .. args], env, null, _scratch.Path, TestContext.Current.CancellationToken);

    private string Item(int number, string state, string session = "s1") =>
        $$"""{"id":"F{{number}}","session":"{{session}}","to":["carol@example.org"],"cc":[],"subject":"Invoice 11{{number}}","sent":"{{Sent}}","state":"{{state}}","conversation_id":"CONV{{number}}"}""";

    private void Seed(params string[] items) =>
        File.WriteAllText(StoreFile, $$"""{"schema":1,"next":{{items.Length + 1}},"items":[{{string.Join(',', items)}}]}""");

    private Dictionary<string, string> Stored(int index)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(StoreFile));
        return document.RootElement.GetProperty("items")[index].EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString(), StringComparer.Ordinal);
    }

    // AC-21: a reply watch on a watching follow-up is kept with its days and its end, counted from the send, and read back.
    [Fact]
    public async Task Reply_WatchingFollowUp_WatchStoredAndReadBack()
    {
        // Arrange
        Seed(Item(1, "watching"));
        var until = _sent.AddDays(5);

        // Act
        var run = await FollowUp(Env(), "reply", "F1", "--days", "5");

        // Assert
        (run.ExitCode, run.Stdout, run.Stderr).Should().Be((0, $"F1 reply watch until {until.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture)}\n", string.Empty));
        Stored(0).Should().Contain(new Dictionary<string, string>
        {
            ["state"] = "watching",
            ["reply_days"] = "5",
            ["reply_until"] = until.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        });
    }

    // AC-21: `last` is the newest follow-up of the caller's Claude Code session.
    [Fact]
    public async Task Reply_Last_NewestOfTheCallersSession()
    {
        // Arrange
        Seed(Item(1, "watching", session: "s1"), Item(2, "locating", session: "s1"), Item(3, "locating", session: "s2"));

        // Act
        var run = await FollowUp(Env(session: "s1"), "reply", "last", "--days", "3");

        // Assert
        (run.ExitCode, run.Stdout.Split(' ')[0], Stored(1).ContainsKey("reply_until"), Stored(2).ContainsKey("reply_until")).Should().Be((0, "F2", true, false));
    }

    // AC-21: --days above followups.maxReplyDays is a usage error; nothing stored.
    [Fact]
    public async Task Reply_DaysOverMaxReplyDays_ExitFourNothingStored()
    {
        // Arrange
        Seed(Item(1, "watching"));
        var before = File.ReadAllText(StoreFile);

        // Act
        var run = await FollowUp(Env(), "reply", "F1", "--days", "11");

        // Assert
        (run.ExitCode, File.ReadAllText(StoreFile)).Should().Be((4, before));
    }

    // AC-21: a follow-up that ended badly takes no watch: exit 6 naming its state.
    [Fact]
    public async Task Reply_Bounced_ExitSixNamingTheState()
    {
        // Arrange
        Seed(Item(1, "bounced"));

        // Act
        var run = await FollowUp(Env(), "reply", "F1", "--days", "5");

        // Assert
        (run.ExitCode, run.Stderr).Should().Be((6, "followup: F1 is bounced and takes no reply watch\n"));
    }

    // AC-5: an unattended run may not set a reply watch or cancel; nothing changes.
    [Theory]
    [InlineData("reply")]
    [InlineData("cancel")]
    public async Task Unattended_ChangingVerb_ExitFiveStoreUntouched(string verb)
    {
        // Arrange
        Seed(Item(1, "watching"));
        var before = File.ReadAllText(StoreFile);
        string[] args = verb == "reply" ? ["reply", "F1", "--days", "5"] : ["cancel", "F1"];

        // Act
        var run = await FollowUp(Env(unattended: true), args);

        // Assert
        (run.ExitCode, run.Stderr, File.ReadAllText(StoreFile)).Should().Be((5, "remind: refused in an unattended run\n", before));
    }

    // AC-5: an unattended run may list.
    [Fact]
    public async Task Unattended_List_ShowsTheFollowUp()
    {
        // Arrange
        Seed(Item(1, "watching"));

        // Act
        var run = await FollowUp(Env(unattended: true), "list");

        // Assert
        (run.ExitCode, run.Stdout).Should().Be((0, $"F1 watching carol@example.org \"Invoice 111\" sent {_sent.ToString("ddd d MMM yyyy HH:mm", CultureInfo.InvariantCulture)}, no reply watch\n"));
    }

    // AC-21: the owner cancels a follow-up; it is no longer watched.
    [Fact]
    public async Task Cancel_Watching_Cancelled()
    {
        // Arrange
        Seed(Item(1, "watching"));

        // Act
        var run = await FollowUp(Env(), "cancel", "F1");

        // Assert
        (run.ExitCode, run.Stdout, Stored(0)["state"]).Should().Be((0, "F1 cancelled\n", "cancelled"));
    }
}
