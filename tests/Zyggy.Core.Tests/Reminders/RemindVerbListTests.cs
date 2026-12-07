using System.Text.Json;

namespace Zyggy.Core.Tests.Reminders;

/// <summary>
/// AC-3: <c>list</c> orders open reminders by due; <c>--all</c> adds done and cancelled of the last 30 days; older closed ones are
/// dropped on the next write; <c>--json</c> emits one object per reminder.
/// </summary>
public sealed class RemindVerbListTests : IDisposable
{
    private readonly ReminderHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    // AC-3
    [Fact]
    public async Task List_Empty_SaysNoReminders()
    {
        // Act
        var (exit, console) = await _harness.RunAsync("list");

        // Assert
        (exit, console.Stdout).Should().Be((0, "no reminders\n"));
    }

    // AC-3
    [Fact]
    public async Task List_OpenReminders_OrderedByDueWithStateTextAndRef()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-20", "--text", "third");
        await _harness.RunAsync("add", "--due", "2026-12-14T14:00", "--text", "second", "--ref", "acme invoice of November");
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "first");

        // Act
        var (exit, console) = await _harness.RunAsync("list");

        // Assert
        (exit, console.Stdout).Should().Be((0,
            "R3 due Mon 14 Dec 2026 (day) open: first\n" +
            "R2 due Mon 14 Dec 2026 14:00 (time) open: second (ref: acme invoice of November)\n" +
            "R1 due Sun 20 Dec 2026 (day) open: third\n"));
    }

    // AC-3
    [Fact]
    public async Task List_Default_LeavesOutDoneAndCancelled()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "kept");
        await _harness.RunAsync("add", "--due", "2026-12-15", "--text", "paid");
        await _harness.RunAsync("add", "--due", "2026-12-16", "--text", "dropped");
        await _harness.RunAsync("done", "R2");
        await _harness.RunAsync("cancel", "R3");

        // Act
        var (_, console) = await _harness.RunAsync("list");

        // Assert
        console.Stdout.Should().Be("R1 due Mon 14 Dec 2026 (day) open: kept\n");
    }

    // AC-3
    [Fact]
    public async Task List_All_AddsDoneAndCancelled()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "kept");
        await _harness.RunAsync("add", "--due", "2026-12-15", "--text", "paid");
        await _harness.RunAsync("add", "--due", "2026-12-16", "--text", "dropped");
        await _harness.RunAsync("done", "R2");
        await _harness.RunAsync("cancel", "R3");

        // Act
        var (_, console) = await _harness.RunAsync("list", "--all");

        // Assert
        console.Stdout.Should().Be(
            "R1 due Mon 14 Dec 2026 (day) open: kept\n" +
            "R2 due Tue 15 Dec 2026 (day) done: paid\n" +
            "R3 due Wed 16 Dec 2026 (day) cancelled: dropped\n");
    }

    // AC-3: a closed reminder older than 30 days no longer lists, even before a write
    [Fact]
    public async Task List_All_ClosedMoreThan30DaysAgo_LeftOut()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "paid");
        await _harness.RunAsync("done", "R1");
        _harness.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));

        // Act
        var (_, console) = await _harness.RunAsync("list", "--all");

        // Assert
        console.Stdout.Should().Be("no reminders\n");
    }

    // AC-3: exactly 30 days still lists
    [Fact]
    public async Task List_All_ClosedExactly30DaysAgo_Listed()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "paid");
        await _harness.RunAsync("done", "R1");
        _harness.Clock.Advance(TimeSpan.FromDays(30));

        // Act
        var (_, console) = await _harness.RunAsync("list", "--all");

        // Assert
        console.Stdout.Should().Be("R1 due Mon 14 Dec 2026 (day) done: paid\n");
    }

    // AC-3
    [Fact]
    public async Task Add_ClosedMoreThan30DaysAgo_DroppedFromStore()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "paid");
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "open one");
        await _harness.RunAsync("done", "R1");
        _harness.Clock.Advance(TimeSpan.FromDays(31));

        // Act
        await _harness.RunAsync("add", "--due", "2027-01-05", "--text", "new");

        // Assert
        _harness.Items().Select(i => i["id"]).Should().Equal("R2", "R3");
    }

    // AC-3
    [Fact]
    public async Task List_Json_OneObjectPerReminder()
    {
        // Arrange
        await _harness.RunAsync("add", "--due", "2026-12-14", "--text", "first");
        await _harness.RunAsync("add", "--due", "2026-12-15T09:30", "--text", "second");

        // Act
        var (_, console) = await _harness.RunAsync("list", "--json");

        // Assert
        console.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonDocument.Parse(line).RootElement)
            .Select(o => $"{o.GetProperty("id").GetString()} {o.GetProperty("state").GetString()} {o.GetProperty("due_utc").GetString()} {o.GetProperty("text").GetString()}")
            .Should().Equal("R1 open 2026-12-13T23:00:00Z first", "R2 open 2026-12-15T08:30:00Z second");
    }

    // AC-3
    [Fact]
    public async Task List_UnknownOption_ExitsFour()
    {
        // Act
        var (exit, console) = await _harness.RunAsync("list", "--everything");

        // Assert
        (exit, console.Stderr).Should().Be((4, "remind: unexpected argument '--everything'\n"));
    }
}
