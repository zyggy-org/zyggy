using System.Text;

using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Brief;

/// <summary>
/// Spec 46 slice 4, AC-10 (I, in process): <c>zyggy m365 brief</c> reads the reminder store under <c>ZYGGY_STATE_DIR</c> by the binary
/// alone. A day reminder for tomorrow is absent from today's brief and present in tomorrow's, and in <c>zyggy brief show</c>; nothing
/// the model runs receive (the mail run's <c>mail.json</c>, prompts, arguments and stdin) carries a reminder text. The canned Graph
/// fixtures fit one weekday (Tuesday 2026-10-06), so the two-day sequence runs over a weekend, which makes no Graph call.
/// </summary>
public sealed class BriefRemindersTests : IDisposable
{
    private const string Marker = "pay the acme invoice canary-46";
    private const string RefMarker = "INV-46-canary";
    private const string DraftsRoute = "mailFolders/drafts/messages\\?\\$filter";
    private const string ReplyDraft = """{"id":"d1","subject":"RE: Invoice 2026-41","toRecipients":[{"emailAddress":{"name":"Carol","address":"carol@example.org"}}],"ccRecipients":[],"bccRecipients":[],"conversationId":"c1","createdDateTime":"2026-10-06T08:31:00Z","changeKey":"CK1","isDraft":true,"body":{"contentType":"text","content":"Dear Carol, I will call tomorrow.\n"}}""";

    private static readonly DateTimeOffset Tuesday = new(2026, 10, 6, 8, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Saturday = new(2026, 10, 10, 8, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Sunday = new(2026, 10, 11, 8, 30, 0, TimeSpan.Zero);

    private readonly M365RunHarness _run = new();
    private readonly List<string> _mailInputs = [];

    public BriefRemindersTests()
    {
        File.WriteAllText(Path.Combine(_run.State, "mail-watermark"), "2026-10-06T04:30:00Z\n");
        File.WriteAllText(Path.Combine(_run.State, "replied-2026-10-06.ids"), "m1\n");
        File.WriteAllText(Path.Combine(_run.State, "brief-2026-10-05.json"), """{"date":"2026-10-05","window_start":"2026-10-05T04:30:00Z","drafts":[{"id":"d5","kind":"reply","subject":"RE: Old thread","recipients":[]}],"replied_ids":[],"audit":"ok","reasons":[]}""");
        _run.Graph.Once("GET", DraftsRoute, 200, "{\"value\":[" + ReplyDraft + "]}");
    }

    private string BriefDirectory => Path.Combine(_run.Fixture.StateDirectory, "brief");

    public void Dispose() => _run.Dispose();

    // One open day reminder R1 due on `day`, written as `zyggy remind add` stores it (ZYGGY_TIMEZONE is UTC in the fixture).
    private void ReminderDueOn(string day)
    {
        var directory = Path.Combine(_run.Fixture.StateDirectory, "reminders");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "reminders.json"), $$"""
            {"schema":1,"next":2,"items":[{"id":"R1","text":"{{Marker}}","ref":"{{RefMarker}}","due_utc":"{{day}}T00:00:00Z","due_local":"{{day}}","kind":"day","state":"open","created":"2026-10-01T09:00:00Z","changed":"2026-10-01T09:00:00Z"}]}
            """);
    }

    // The mail run's input file is read while its run directory (the prompt's last word) still exists: Act runs before the brief removes it.
    private ActingModelRunner WeekdayModel() => _run.Model(
        call => call == 0 ? "m365-brief-mail-ok" : "brief-ideas-ok",
        act: (request, _, call) =>
        {
            if (call == 0)
            {
                _mailInputs.Add(File.ReadAllText(Path.Combine(request.Prompt.Split(' ')[^1], "mail.json")));
            }
        });

    private Task<(int Exit, VerbConsole Console)> BriefAsync(ActingModelRunner model, DateTimeOffset at) =>
        _run.RunAsync(model, ["brief"], TestContext.Current.CancellationToken, new FakeTimeProvider(at));

    private string Markdown(string date) => File.ReadAllText(Path.Combine(BriefDirectory, $"brief-{date}.md"));

    // AC-10: on a weekday, the day before its due day the reminder is not in the brief.
    [Fact]
    public async Task Brief_WeekdayBeforeDueDay_NoRemindersSection()
    {
        // Arrange
        ReminderDueOn("2026-10-07");

        // Act
        var (exit, console) = await BriefAsync(WeekdayModel(), Tuesday);

        // Assert
        exit.Should().Be(0, console.Stderr + console.Stdout);
        Markdown("2026-10-06").Should().NotContain("## Reminders and follow-ups").And.NotContain(Marker);
    }

    // AC-10: on its due day the brief shows it, and nothing the mail run's or the ideas run's model receives carries its text or reference.
    [Fact]
    public async Task Brief_WeekdayDueDay_InBriefButNotInAnyModelInput()
    {
        // Arrange
        ReminderDueOn("2026-10-06");
        var model = WeekdayModel();

        // Act
        var (exit, console) = await BriefAsync(model, Tuesday);

        // Assert
        exit.Should().Be(0, console.Stderr + console.Stdout);
        var seen = new StringBuilder();
        foreach (var call in Enumerable.Range(0, model.Calls))
        {
            seen.Append(Encoding.UTF8.GetString(File.ReadAllBytes(model.StdinCapture(call))));
            seen.AppendJoin('\n', FakeClaude.ReadCapture(model.ArgumentsCapture(call)).Arguments);
            seen.Append(model.Requests[call].Prompt).Append(model.Requests[call].AppendSystemPrompt);
        }

        seen.AppendJoin('\n', _mailInputs);
        (model.Calls, _mailInputs.Count).Should().Be((2, 1), "both runs were made and the mail input was read");
        Markdown("2026-10-06").Should().Contain(
            "\n\n## Reminders and follow-ups\n- R1 today, due Tue 6 Oct 2026 (day): " + Marker + " (ref: " + RefMarker + ")\n\n## Mail\n");
        seen.ToString().Should().NotContain(Marker).And.NotContain(RefMarker);
    }

    // Spec 46 Failure modes: an unreadable store does not fail the brief; its section says why, and the file is left as it was.
    [Fact]
    public async Task Brief_UnreadableStore_SectionSaysUnavailable_FileUntouched()
    {
        // Arrange
        var directory = Path.Combine(_run.Fixture.StateDirectory, "reminders");
        Directory.CreateDirectory(directory);
        var store = Path.Combine(directory, "reminders.json");
        File.WriteAllText(store, "{ not json");

        // Act
        var (exit, console) = await BriefAsync(_run.Model(_ => "brief-ideas-ok"), Saturday);

        // Assert
        exit.Should().Be(0, console.Stderr + console.Stdout);
        Markdown("2026-10-10").Should().Contain("\n\n## Reminders and follow-ups\n- Reminders unavailable: store unreadable: " + store + "\n\n## For the long run\n");
        File.ReadAllText(store).Should().Be("{ not json");
    }

    // Spec 46 Failure modes (slice 11): the follow-up store is read too; when both stores are unreadable the note names both files.
    [Fact]
    public async Task Brief_BothStoresUnreadable_SectionNamesBothFiles()
    {
        // Arrange
        var directory = Path.Combine(_run.Fixture.StateDirectory, "reminders");
        Directory.CreateDirectory(directory);
        var reminders = Path.Combine(directory, "reminders.json");
        var followUps = Path.Combine(directory, "followups.json");
        File.WriteAllText(reminders, "{ not json");
        File.WriteAllText(followUps, "{ not json");

        // Act
        var (exit, console) = await BriefAsync(_run.Model(_ => "brief-ideas-ok"), Saturday);

        // Assert
        exit.Should().Be(0, console.Stderr + console.Stdout);
        Markdown("2026-10-10").Should().Contain("\n\n## Reminders and follow-ups\n- Reminders unavailable: store unreadable: " + reminders + ", " + followUps + "\n\n## For the long run\n");
    }

    // AC-10: a day reminder for tomorrow is absent from today's brief and present in tomorrow's and in `zyggy brief show`; the
    // ideas run, the only model run of a weekend brief, never receives it.
    [Fact]
    public async Task Brief_TodayThenTomorrow_ReminderOnlyInTomorrowsBriefAndShow()
    {
        // Arrange
        ReminderDueOn("2026-10-11");
        var saturday = await BriefAsync(_run.Model(_ => "brief-ideas-ok"), Saturday);
        saturday.Exit.Should().Be(0, saturday.Console.Stderr);
        var model = _run.Model(_ => "brief-ideas-ok");

        // Act
        var (exit, console) = await BriefAsync(model, Sunday);

        // Assert
        exit.Should().Be(0, console.Stderr + console.Stdout);
        Markdown("2026-10-10").Should().NotContain(Marker);
        Markdown("2026-10-11").Should().StartWith(
            "Zyggy — morning brief 2026-10-11 (weekend)\n\n## Reminders and follow-ups\n- R1 today, due Sun 11 Oct 2026 (day): " + Marker + " (ref: " + RefMarker + ")\n\n## For the long run\n");
        Encoding.UTF8.GetString(File.ReadAllBytes(model.StdinCapture(0))).Should().NotContain(Marker);
        var show = await ZyggyCli.RunAsync(["brief", "show", "2026-10-11"], _run.Fixture.Env(), null, _run.Fixture.Root, TestContext.Current.CancellationToken);
        show.ExitCode.Should().Be(0, show.Stderr);
        show.Stdout.Should().Contain("- R1 today, due Sun 11 Oct 2026 (day): " + Marker);
    }
}
