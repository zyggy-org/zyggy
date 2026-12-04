using System.Text.Json;
using System.Text.Json.Nodes;

using NSubstitute;

using Zyggy.Core.M365;
using Zyggy.Core.Processes;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Core.Tests.M365;

namespace Zyggy.Core.Tests.Reminders;

// AC-16 (unit): `zyggy m365 log` on an ok send through the m365 send tool, with followups.enabled in Central's node.json, writes one
// locating follow-up from the hook JSON (to, cc, full subject, send time, session), never the body; an error status, another tool or
// followups off writes none; a store write failure leaves the action-log row and the exit code unchanged and says so in one line.
public sealed class FollowUpBounceCaptureTests : IDisposable
{
    private readonly ReminderHarness _harness = new();

    public FollowUpBounceCaptureTests()
    {
        _harness.Environment["ZYGGY_NODE_JSON"] = Path.Combine(_harness.Root, "node.json");
        WriteNodeJson(enabled: true);
    }

    public void Dispose() => _harness.Dispose();

    private string FollowUpsFile => Path.Combine(_harness.Root, "reminders", "followups.json");

    private string ActionsFile => Path.Combine(_harness.Root, "m365", "actions.jsonl");

    private static string Hook(string name) => File.ReadAllText(M365Run.Golden("fixtures", $"hook-{name}.json"));

    private void WriteNodeJson(bool enabled)
    {
        var localPath = JsonSerializer.Serialize(_harness.Root.Replace('\\', '/'));
        File.WriteAllText(_harness.Environment["ZYGGY_NODE_JSON"]!, $$"""
            {
              "tenant": "acme",
              "machine": "central",
              "signWith": "acme/1",
              "bus": { "owner": "acme-org", "repo": "acme-bus", "branch": "main", "localPath": {{localPath}}, "remote": "https://example.invalid/acme-org/acme-bus.git" },
              "poll": { "activeSeconds": 10, "idleSeconds": 60 },
              "secrets": { "root": null },
              "followups": { "enabled": {{(enabled ? "true" : "false")}} }
            }
            """);
    }

    private async Task<(int Exit, VerbConsole Console)> LogAsync(string hook)
    {
        var console = new VerbConsole(hook);
        var verb = new LogVerb(new M365VerbContext(_harness.Environment, _harness.Clock, ReminderHarness.FindTimeZone, Substitute.For<IProcessRunner>()))
        {
            FollowUpLockWait = TimeSpan.FromMilliseconds(200),
        };
        var exit = await verb.RunAsync([], console.Io, TestContext.Current.CancellationToken);
        return (exit, console);
    }

    // AC-16: one locating follow-up with what the owner approved, never the body.
    [Fact]
    public async Task Log_OkSendFollowUpsOn_OneLocatingFollowUpFromTheHook()
    {
        // Act
        var (exit, console) = await LogAsync(Hook("post-send-ok"));

        // Assert
        new { exit, console.Stderr, Store = File.ReadAllText(FollowUpsFile) }.Should().BeEquivalentTo(new
        {
            exit = 0,
            Stderr = string.Empty,
            Store = """
                {
                  "schema": 1,
                  "next": 2,
                  "items": [
                    {
                      "id": "F1",
                      "session": "00000000-0000-0000-0000-000000000000",
                      "to": [
                        "carol@example.org"
                      ],
                      "cc": [
                        "dave@example.org"
                      ],
                      "recipient_name": "N",
                      "subject": "Zyggy D7 test",
                      "sent": "2026-11-29T10:00:00Z",
                      "state": "locating"
                    }
                  ]
                }

                """.ReplaceLineEndings("\n"),
        });
    }

    // AC-16: the full subject (past the action log's 120), control characters flattened, addresses lower-cased, a second send F2.
    [Fact]
    public async Task Log_LongSubjectMixedCaseAddresses_FullSubjectLowerCasedAddresses()
    {
        // Arrange
        var subject = "Invoice 2026-118\tfor acme " + new string('x', 150);
        var hook = JsonNode.Parse(Hook("post-send-ok"))!;
        var message = hook["tool_input"]!["body"]!["Message"]!;
        message["subject"] = subject;
        message["toRecipients"]![0]!["emailAddress"]!["address"] = "Carol@Example.ORG";
        await LogAsync(Hook("post-send-ok"));

        // Act
        await LogAsync(hook.ToJsonString());

        // Assert
        using var store = JsonDocument.Parse(File.ReadAllText(FollowUpsFile));
        var second = store.RootElement.GetProperty("items")[1];
        new { Id = second.GetProperty("id").GetString(), Subject = second.GetProperty("subject").GetString(), To = second.GetProperty("to")[0].GetString() }
            .Should().BeEquivalentTo(new { Id = "F2", Subject = subject.Replace('\t', ' '), To = "carol@example.org" });
    }

    // AC-16: the subject is kept to 255 code points.
    [Fact]
    public async Task Log_SubjectOver255_Cut()
    {
        // Arrange
        var hook = JsonNode.Parse(Hook("post-send-ok"))!;
        hook["tool_input"]!["body"]!["Message"]!["subject"] = new string('s', 300);

        // Act
        await LogAsync(hook.ToJsonString());

        // Assert
        using var store = JsonDocument.Parse(File.ReadAllText(FollowUpsFile));
        store.RootElement.GetProperty("items")[0].GetProperty("subject").GetString().Should().Be(new string('s', 255));
    }

    // AC-16: an error status, another action tool or a tool that is not an action tool starts no follow-up.
    [Theory]
    [InlineData("post-send-error")]
    [InlineData("post-move-ok")]
    [InlineData("other-tool")]
    public async Task Log_NotAnOkSend_NoFollowUp(string fixture)
    {
        // Act
        await LogAsync(Hook(fixture));

        // Assert
        File.Exists(FollowUpsFile).Should().BeFalse();
    }

    // AC-16: followups.enabled false starts none.
    [Fact]
    public async Task Log_FollowUpsOff_NoFollowUp()
    {
        // Arrange
        WriteNodeJson(enabled: false);

        // Act
        await LogAsync(Hook("post-send-ok"));

        // Assert
        File.Exists(FollowUpsFile).Should().BeFalse();
    }

    // AC-16: a store that cannot be written leaves the row and exit 0, with one stderr line.
    [Fact]
    public async Task Log_StoreUnwritable_RowKeptExitZeroOneLine()
    {
        // Arrange: a file where the reminders directory should be
        File.WriteAllText(Path.Combine(_harness.Root, "reminders"), "not a directory");

        // Act
        var (exit, console) = await LogAsync(Hook("post-send-ok"));

        // Assert
        new { exit, Rows = File.ReadAllLines(ActionsFile).Length, StartsRight = console.Stderr.StartsWith("m365-log: follow-up not recorded: ", StringComparison.Ordinal), Lines = console.Stderr.Count(c => c == '\n') }
            .Should().BeEquivalentTo(new { exit = 0, Rows = 1, StartsRight = true, Lines = 1 });
    }

    // AC-16: a hook without a session or a subject stores them empty; control characters in an address are flattened.
    [Fact]
    public async Task Log_NoSessionNoSubjectControlInAddress_EmptyAndFlattened()
    {
        // Arrange
        var hook = JsonNode.Parse(Hook("post-send-ok"))!.AsObject();
        hook.Remove("session_id");
        var message = hook["tool_input"]!["body"]!["Message"]!.AsObject();
        message.Remove("subject");
        message["toRecipients"]![0]!["emailAddress"]!["address"] = "Carol\u0001@Example.org";

        // Act
        await LogAsync(hook.ToJsonString());

        // Assert
        using var store = JsonDocument.Parse(File.ReadAllText(FollowUpsFile));
        var item = store.RootElement.GetProperty("items")[0];
        new { Session = item.GetProperty("session").GetString(), Subject = item.GetProperty("subject").GetString(), To = item.GetProperty("to")[0].GetString() }
            .Should().BeEquivalentTo(new { Session = string.Empty, Subject = string.Empty, To = "carol @example.org" });
    }

    // AC-9 (owner decision, slice 12): the first recipient's display name is kept for the brief, trimmed, control characters flattened,
    // cut to 120 code points; the first recipient is the first to entry with an address, else the first cc entry.
    [Fact]
    public async Task Log_FirstRecipientNamed_NameTrimmedAndFlattened()
    {
        // Arrange
        var hook = JsonNode.Parse(Hook("post-send-ok"))!;
        hook["tool_input"]!["body"]!["Message"]!["toRecipients"]![0]!["emailAddress"]!["name"] = "  Carol\u0001Example ";

        // Act
        await LogAsync(hook.ToJsonString());

        // Assert
        using var store = JsonDocument.Parse(File.ReadAllText(FollowUpsFile));
        store.RootElement.GetProperty("items")[0].GetProperty("recipient_name").GetString().Should().Be("Carol Example");
    }

    // AC-9 (owner decision, slice 12): a to entry without an address does not count; the first cc entry is the first recipient.
    [Fact]
    public async Task Log_NoToAddress_FirstCcNameKept()
    {
        // Arrange
        var hook = JsonNode.Parse(Hook("post-send-ok"))!;
        var message = hook["tool_input"]!["body"]!["Message"]!.AsObject();
        message["toRecipients"] = new JsonArray(new JsonObject { ["emailAddress"] = new JsonObject { ["name"] = "Nobody" } });
        message["ccRecipients"]![0]!["emailAddress"]!["name"] = "Dave Example";

        // Act
        await LogAsync(hook.ToJsonString());

        // Assert
        using var store = JsonDocument.Parse(File.ReadAllText(FollowUpsFile));
        store.RootElement.GetProperty("items")[0].GetProperty("recipient_name").GetString().Should().Be("Dave Example");
    }

    // AC-16, AC-9 (owner decision, slice 12): a send that names no recipient address still starts its follow-up, with no name.
    [Fact]
    public async Task Log_NoRecipientAddress_FollowUpWithoutName()
    {
        // Arrange
        var hook = JsonNode.Parse(Hook("post-send-ok"))!;
        var message = hook["tool_input"]!["body"]!["Message"]!.AsObject();
        message.Remove("toRecipients");
        message.Remove("ccRecipients");

        // Act
        await LogAsync(hook.ToJsonString());

        // Assert
        using var store = JsonDocument.Parse(File.ReadAllText(FollowUpsFile));
        var item = store.RootElement.GetProperty("items")[0];
        new { Id = item.GetProperty("id").GetString(), Named = item.TryGetProperty("recipient_name", out _) }.Should().BeEquivalentTo(new { Id = "F1", Named = false });
    }

    // AC-9 (owner decision, slice 12): a name over 120 code points is cut.
    [Fact]
    public async Task Log_NameOver120_Cut()
    {
        // Arrange
        var hook = JsonNode.Parse(Hook("post-send-ok"))!;
        hook["tool_input"]!["body"]!["Message"]!["toRecipients"]![0]!["emailAddress"]!["name"] = new string('n', 130);

        // Act
        await LogAsync(hook.ToJsonString());

        // Assert
        using var store = JsonDocument.Parse(File.ReadAllText(FollowUpsFile));
        store.RootElement.GetProperty("items")[0].GetProperty("recipient_name").GetString().Should().Be(new string('n', 120));
    }

    // AC-9 (owner decision, slice 12): a first recipient without a name, or with a blank one, keeps no name (another recipient's name
    // is never taken for it).
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Log_FirstRecipientUnnamed_NoName(string? name)
    {
        // Arrange
        var hook = JsonNode.Parse(Hook("post-send-ok"))!;
        hook["tool_input"]!["body"]!["Message"]!["toRecipients"]![0]!["emailAddress"]!["name"] = name;

        // Act
        await LogAsync(hook.ToJsonString());

        // Assert
        using var store = JsonDocument.Parse(File.ReadAllText(FollowUpsFile));
        store.RootElement.GetProperty("items")[0].TryGetProperty("recipient_name", out _).Should().BeFalse();
    }

    // AC-16: while another writer holds the store's lock past the wait, the row and exit 0 stay, with one stderr line.
    [Fact]
    public async Task Log_StoreLocked_RowKeptExitZeroOneLine()
    {
        // Arrange
        using var held = _harness.HoldLock();

        // Act
        var (exit, console) = await LogAsync(Hook("post-send-ok"));

        // Assert
        new { exit, Rows = File.ReadAllLines(ActionsFile).Length, console.Stderr }
            .Should().BeEquivalentTo(new { exit = 0, Rows = 1, Stderr = "m365-log: follow-up not recorded: store locked by another writer: " + _harness.LockFile + "\n" });
    }

    // AC-16: an empty store whose next id is 1 is readable; the new follow-up is F1.
    [Fact]
    public async Task Log_EmptyStoreNextOne_F1Added()
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_harness.Root, "reminders"));
        File.WriteAllText(FollowUpsFile, """{"schema":1,"next":1,"items":[]}""");

        // Act
        await LogAsync(Hook("post-send-ok"));

        // Assert
        using var store = JsonDocument.Parse(File.ReadAllText(FollowUpsFile));
        store.RootElement.GetProperty("items")[0].GetProperty("id").GetString().Should().Be("F1");
    }

    // AC-16: an unreadable store is never overwritten; the row and exit 0 stay.
    [Fact]
    public async Task Log_StoreUnreadable_StoreUntouchedExitZeroOneLine()
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_harness.Root, "reminders"));
        File.WriteAllText(FollowUpsFile, "{ not json");

        // Act
        var (exit, console) = await LogAsync(Hook("post-send-ok"));

        // Assert
        new { exit, Store = File.ReadAllText(FollowUpsFile), console.Stderr }
            .Should().BeEquivalentTo(new { exit = 0, Store = "{ not json", Stderr = "m365-log: follow-up not recorded: store unreadable: " + FollowUpsFile + "\n" });
    }
}
