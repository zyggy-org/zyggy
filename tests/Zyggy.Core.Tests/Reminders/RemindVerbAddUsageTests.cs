namespace Zyggy.Core.Tests.Reminders;

/// <summary>
/// AC-2: a timed reminder in the past or a day before today without <c>--overdue-ok</c>, a malformed form, a local time that does
/// not exist or exists twice on a DST change, a text over 200 characters, an unknown option → exit 4, nothing stored; a day
/// reminder for today is accepted at any hour. The clock stands at Sunday 29 November 2026, 11:00 in Brussels.
/// </summary>
public sealed class RemindVerbAddUsageTests : IDisposable
{
    private readonly ReminderHarness _harness = new();

    public static TheoryData<string[], string> Refused() => new()
    {
        { ["--due", "2026-11-29T10:59", "--text", "t"], "--due 2026-11-29T10:59 is in the past (add --overdue-ok if it is already late)" },
        { ["--due", "2026-11-28", "--text", "t"], "--due 2026-11-28 is in the past (add --overdue-ok if it is already late)" },
        { ["--due", "2026-12-14 14:00", "--text", "t"], "--due must be YYYY-MM-DD or YYYY-MM-DDTHH:MM" },
        { ["--due", "14/12/2026", "--text", "t"], "--due must be YYYY-MM-DD or YYYY-MM-DDTHH:MM" },
        { ["--due", "2026-13-01", "--text", "t"], "--due must be YYYY-MM-DD or YYYY-MM-DDTHH:MM" },
        { ["--due", "2026-12-14T25:00", "--text", "t"], "--due must be YYYY-MM-DD or YYYY-MM-DDTHH:MM" },
        { ["--due", "2026-12-14T14:00:00", "--text", "t"], "--due must be YYYY-MM-DD or YYYY-MM-DDTHH:MM" },
        { ["--due", "2027-03-28T02:30", "--text", "t"], "--due 2027-03-28T02:30 does not exist in Europe/Brussels (daylight-saving change)" },
        { ["--due", "2027-10-31T02:30", "--text", "t"], "--due 2027-10-31T02:30 exists twice in Europe/Brussels (daylight-saving change)" },
        { ["--due", "2026-12-14", "--text", new string('a', 201)], "--text longer than 200 characters" },
        { ["--due", "2026-12-14", "--text", "t", "--ref", new string('r', 121)], "--ref longer than 120 characters" },
        { ["--due", "2026-12-14", "--text", " \t "], "empty --text" },
        { ["--due", "2026-12-14", "--text", "t", "--repeat", "weekly"], "unexpected argument '--repeat'" },
        { ["--due", "2026-12-14"], "--text is required" },
        { ["--text", "t"], "--due is required" },
        { ["--due"], "--due needs a value" },
    };

    public void Dispose() => _harness.Dispose();

    // AC-2
    [Theory]
    [MemberData(nameof(Refused))]
    public async Task Add_Refused_ExitsFourOneLineNothingStored(string[] args, string message)
    {
        // Act
        var (exit, console) = await _harness.RunAsync(["add", .. args]);

        // Assert
        (exit, console.Stdout, console.Stderr, _harness.StoreExists).Should().Be((4, string.Empty, "remind: " + message + "\n", false));
    }

    // AC-2: a day reminder for today is accepted at any time of day
    [Fact]
    public async Task Add_DayReminderForTodayLateEvening_Accepted()
    {
        // Arrange: 23:50 in Brussels
        _harness.Clock.SetUtcNow(new DateTimeOffset(2026, 11, 29, 22, 50, 0, TimeSpan.Zero));

        // Act
        var (exit, console) = await _harness.RunAsync("add", "--due", "2026-11-29", "--text", "today still");

        // Assert
        (exit, console.Stdout).Should().Be((0, "R1 due Sun 29 Nov 2026 (day)\n"));
    }

    // AC-2: today in the zone, not in UTC — at 00:30 in Brussels the UTC date is still the day before, which is past locally
    [Fact]
    public async Task Add_DayBeforeLocalTodayThatIsTodayInUtc_Refused()
    {
        // Arrange: Monday 30 November 00:30 in Brussels = Sunday 23:30 UTC
        _harness.Clock.SetUtcNow(new DateTimeOffset(2026, 11, 29, 23, 30, 0, TimeSpan.Zero));

        // Act
        var (exit, _) = await _harness.RunAsync("add", "--due", "2026-11-29", "--text", "yesterday locally");

        // Assert
        exit.Should().Be(4);
    }

    // AC-2: the time now itself is not in the past
    [Fact]
    public async Task Add_TimedReminderAtThisMinute_Accepted()
    {
        // Act
        var (exit, _) = await _harness.RunAsync("add", "--due", "2026-11-29T11:00", "--text", "now");

        // Assert
        exit.Should().Be(0);
    }

    // AC-2: the limits themselves are accepted
    [Fact]
    public async Task Add_Text200AndRef120Characters_Accepted()
    {
        // Arrange: words, because a long letter run is what the long-opaque-token pattern refuses
        var text = string.Join(' ', Enumerable.Range(1, 25).Select(i => $"word{i:000}")) + "x";
        var reference = string.Join(' ', Enumerable.Range(1, 15).Select(i => $"ref{i:0000}")) + "x";

        // Act
        var (exit, _) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", text, "--ref", reference);

        // Assert
        exit.Should().Be(0);
    }
}
