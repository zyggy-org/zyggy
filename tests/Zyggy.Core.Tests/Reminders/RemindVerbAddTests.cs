namespace Zyggy.Core.Tests.Reminders;

/// <summary>
/// AC-1: <c>remind add</c> with a day or a local date-time stores an open reminder with UTC due and local text and prints
/// <c>R&lt;n&gt; due &lt;weekday&gt; &lt;local due&gt; (&lt;day|time&gt;)</c>; ids rise and are never reused after done or cancel.
/// </summary>
public sealed class RemindVerbAddTests : IDisposable
{
    private readonly ReminderHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    // AC-1
    [Fact]
    public async Task Add_DayReminder_PrintsIdWeekdayAndKind()
    {
        // Act
        var (exit, console) = await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay the acme invoice (due 15 Dec)");

        // Assert
        (exit, console.Stdout, console.Stderr).Should().Be((0, "R1 due Mon 14 Dec 2026 (day)\n", string.Empty));
    }

    // AC-1
    [Fact]
    public async Task Add_DayReminder_StoresOpenWithUtcStartOfLocalDay()
    {
        // Act
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay the acme invoice");

        // Assert
        _harness.Items().Should().ContainSingle().Which.Should().Contain(new Dictionary<string, string>
        {
            ["id"] = "R1",
            ["text"] = "pay the acme invoice",
            ["due_utc"] = "2026-12-13T23:00:00Z",
            ["due_local"] = "2026-12-14",
            ["kind"] = "day",
            ["state"] = "open",
            ["created"] = "2026-11-29T10:00:00Z",
            ["changed"] = "2026-11-29T10:00:00Z",
        });
    }

    // AC-1
    [Fact]
    public async Task Add_TimedReminder_PrintsTimeAndStoresUtc()
    {
        // Act
        var (_, console) = await _harness.RunAsync("add", "--due", "2026-12-14T14:00", "--text", "call acme");

        // Assert
        (console.Stdout, _harness.Items()[0]["due_utc"], _harness.Items()[0]["due_local"], _harness.Items()[0]["kind"])
            .Should().Be(("R1 due Mon 14 Dec 2026 14:00 (time)\n", "2026-12-14T13:00:00Z", "2026-12-14T14:00", "time"));
    }

    // AC-1: the offset is the one of the due date, not of today
    [Fact]
    public async Task Add_TimedReminderInSummerTime_UsesSummerOffset()
    {
        // Act
        await _harness.RunAsync("add", "--due", "2027-06-01T09:00", "--text", "renew the acme contract");

        // Assert
        _harness.Items()[0]["due_utc"].Should().Be("2027-06-01T07:00:00Z");
    }

    // AC-1
    [Fact]
    public async Task Add_WithRef_StoresRef()
    {
        // Act
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "pay the invoice", "--ref", "acme invoice of November");

        // Assert
        _harness.Items()[0]["ref"].Should().Be("acme invoice of November");
    }

    // AC-1
    [Fact]
    public async Task Add_AfterDoneAndCancel_IdsRiseAndAreNeverReused()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "one");
        await _harness.RunAsync("add", "--due", "2026-12-15", "--text", "two");
        await _harness.RunAsync("done", "R2");
        await _harness.RunAsync("cancel", "R1");

        // Act
        var (_, console) = await _harness.RunAsync("add", "--due", "2026-12-16", "--text", "three");

        // Assert
        console.Stdout.Should().Be("R3 due Wed 16 Dec 2026 (day)\n");
    }

    // AC-2: "remind me of this, it is already late" — then it is due now
    [Fact]
    public async Task Add_PastTimeWithOverdueOk_StoredDueNow()
    {
        // Act
        var (exit, _) = await _harness.RunAsync("add", "--due", "2026-11-28T09:00", "--text", "late already", "--overdue-ok");

        // Assert
        (exit, _harness.Items()[0]["due_utc"], _harness.Items()[0]["due_local"]).Should().Be((0, "2026-11-29T10:00:00Z", "2026-11-28T09:00"));
    }
}
