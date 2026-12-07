namespace Zyggy.Core.Tests.Reminders;

/// <summary>
/// AC-4: <c>change</c> sets a new due and/or text and a notified reminder becomes open again; <c>done</c> and <c>cancel</c> close;
/// an unknown id → exit 6.
/// </summary>
public sealed class RemindVerbChangeTests : IDisposable
{
    private const string NotifiedStore =
        """
        {"schema":1,"next":2,"items":[{"id":"R1","text":"call acme","due_utc":"2026-11-29T08:00:00Z","due_local":"2026-11-29T09:00","kind":"time","state":"notified","created":"2026-11-28T10:00:00Z","changed":"2026-11-28T10:00:00Z","notified":"2026-11-29T08:00:00Z"}]}
        """;

    private readonly ReminderHarness _harness = new();

    public static TheoryData<string[]> UnknownId() => new()
    {
        { ["change", "R9", "--text", "x"] },
        { ["done", "R9"] },
        { ["cancel", "R9"] },
    };

    public void Dispose() => _harness.Dispose();

    // AC-4
    [Fact]
    public async Task Change_Due_PrintsChangedLineAndStoresNewDue()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay the acme invoice");
        _harness.Clock.Advance(TimeSpan.FromHours(1));

        // Act
        var (exit, console) = await _harness.RunAsync("change", "R1", "--due", "2026-12-10T16:00");

        // Assert
        (exit, console.Stdout, _harness.Items()[0]["due_utc"], _harness.Items()[0]["kind"], _harness.Items()[0]["changed"])
            .Should().Be((0, "R1 due Thu 10 Dec 2026 16:00 (time) open: pay the acme invoice\n", "2026-12-10T15:00:00Z", "time", "2026-11-29T11:00:00Z"));
    }

    // AC-4
    [Fact]
    public async Task Change_Text_KeepsDue()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay the invoice");

        // Act
        var (_, console) = await _harness.RunAsync("change", "R1", "--text", "pay the acme invoice");

        // Assert
        console.Stdout.Should().Be("R1 due Mon 14 Dec 2026 (day) open: pay the acme invoice\n");
    }

    // AC-4
    [Fact]
    public async Task Change_NotifiedReminder_OpenAgainWithoutNotifiedTime()
    {
        // Arrange
        _harness.WriteStore(NotifiedStore);

        // Act
        await _harness.RunAsync("change", "R1", "--due", "2026-12-01T09:00");

        // Assert
        (_harness.Items()[0]["state"], _harness.Items()[0].ContainsKey("notified")).Should().Be(("open", false));
    }

    // AC-4: changing only the text of a notified reminder does not bring its notice back
    [Fact]
    public async Task Change_TextOfNotifiedReminder_StaysNotified()
    {
        // Arrange
        _harness.WriteStore(NotifiedStore);

        // Act
        await _harness.RunAsync("change", "R1", "--text", "call acme back");

        // Assert
        (_harness.Items()[0]["state"], _harness.Items()[0]["text"]).Should().Be(("notified", "call acme back"));
    }

    // AC-4
    [Fact]
    public async Task Change_NothingToChange_ExitsFour()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");

        // Act
        var (exit, console) = await _harness.RunAsync("change", "R1");

        // Assert
        (exit, console.Stderr).Should().Be((4, "remind: change needs --due or --text\n"));
    }

    // AC-4: a new due in the past is refused like add's
    [Fact]
    public async Task Change_DueInThePast_ExitsFourUnchanged()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");

        // Act
        var (exit, _) = await _harness.RunAsync("change", "R1", "--due", "2026-11-01");

        // Assert
        (exit, _harness.Items()[0]["due_local"]).Should().Be((4, "2026-12-14"));
    }

    // AC-4
    [Fact]
    public async Task Done_OpenReminder_PrintsDoneAndClosesIt()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");

        // Act
        var (exit, console) = await _harness.RunAsync("done", "R1");

        // Assert
        (exit, console.Stdout, _harness.Items()[0]["state"], _harness.Items()[0]["closed"]).Should().Be((0, "R1 done\n", "done", "2026-11-29T10:00:00Z"));
    }

    // AC-4
    [Fact]
    public async Task Cancel_NotifiedReminder_PrintsCancelledAndClosesIt()
    {
        // Arrange
        _harness.WriteStore(NotifiedStore);

        // Act
        var (exit, console) = await _harness.RunAsync("cancel", "R1");

        // Assert
        (exit, console.Stdout, _harness.Items()[0]["state"]).Should().Be((0, "R1 cancelled\n", "cancelled"));
    }

    // AC-4: a closed reminder is not changed or closed again
    [Fact]
    public async Task Done_AlreadyCancelled_ExitsSixNamingTheState()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");
        await _harness.RunAsync("cancel", "R1");

        // Act
        var (exit, console) = await _harness.RunAsync("done", "R1");

        // Assert
        (exit, console.Stderr, _harness.Items()[0]["state"]).Should().Be((6, "remind: R1 is cancelled\n", "cancelled"));
    }

    // AC-4
    [Theory]
    [MemberData(nameof(UnknownId))]
    public async Task UnknownId_ExitsSixNothingChanged(string[] args)
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay");
        var before = _harness.StoreText();

        // Act
        var (exit, console) = await _harness.RunAsync(args);

        // Assert
        (exit, console.Stderr, _harness.StoreText()).Should().Be((6, "remind: unknown reminder R9\n", before));
    }

    // AC-4: an id that is not R<n> is a usage error
    [Fact]
    public async Task Done_MalformedId_ExitsFour()
    {
        // Act
        var (exit, console) = await _harness.RunAsync("done", "F1");

        // Assert
        (exit, console.Stderr).Should().Be((4, "remind: 'F1' is not a reminder id (R<n>)\n"));
    }
}
