namespace Zyggy.Core.Tests.Reminders;

/// <summary>Spec 46 AC-7: <c>zyggy remind repair</c> names the store it sets aside after the clock, and repairs only an unreadable one.</summary>
public sealed class RemindVerbRepairTests : IDisposable
{
    private readonly ReminderHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    // AC-7: the set-aside name carries the UTC time of the repair; the new store is empty.
    [Fact]
    public async Task Repair_CorruptStore_SetAsideUnderUtcNameEmptyStore()
    {
        // Arrange
        _harness.WriteStore("{ not json");
        var aside = _harness.StoreFile + ".corrupt-20261129T100000Z";

        // Act
        var (exit, console) = await _harness.RunAsync("repair");

        // Assert
        (exit, console.Stdout, File.ReadAllText(aside), _harness.StoreText()).Should().Be(
            (0, $"{_harness.StoreFile} set aside as {aside}; an empty store started\n", "{ not json", "{\n  \"schema\": 1,\n  \"next\": 1,\n  \"items\": []\n}\n"));
    }

    // AC-7: a missing store has nothing to repair and is not created.
    [Fact]
    public async Task Repair_NoStore_ExitThreeNothingWritten()
    {
        // Act
        var (exit, console) = await _harness.RunAsync("repair");

        // Assert
        (exit, console.Stderr, _harness.StoreExists).Should().Be((3, $"remind: nothing to repair: {_harness.StoreFile} is missing\n", false));
    }

    // AC-7: a readable store has nothing to repair and is left as it is.
    [Fact]
    public async Task Repair_ReadableStore_ExitThreeUntouched()
    {
        // Arrange
        const string readable = """{"schema":1,"next":1,"items":[]}""";
        _harness.WriteStore(readable);

        // Act
        var (exit, console) = await _harness.RunAsync("repair");

        // Assert
        (exit, console.Stderr, _harness.StoreText()).Should().Be((3, $"remind: nothing to repair: {_harness.StoreFile} is readable\n", readable));
    }

    // AC-7: a repair that cannot get the writers' lock changes nothing.
    [Fact]
    public async Task Repair_LockHeldThroughTheWait_ExitThreeBusyUntouched()
    {
        // Arrange
        _harness.WriteStore("{ not json");
        _harness.LockWait = TimeSpan.FromMilliseconds(100);
        using var other = _harness.HoldLock();

        // Act
        var (exit, console) = await _harness.RunAsync("repair");

        // Assert
        (exit, console.Stderr, _harness.StoreText()).Should().Be((3, $"remind: store busy: {_harness.LockFile}\n", "{ not json"));
    }

    // AC-7: repair needs no time zone (the store, not a due time, is broken).
    [Fact]
    public async Task Repair_NoTimeZone_StillRepairs()
    {
        // Arrange
        _harness.WriteStore("{ not json");
        _harness.Environment.Remove("ZYGGY_TIMEZONE");

        // Act
        var (exit, _) = await _harness.RunAsync("repair");

        // Assert
        exit.Should().Be(0);
    }

    // AC-7: repair takes no arguments.
    [Fact]
    public async Task Repair_WithArgument_ExitFour()
    {
        // Act
        var (exit, console) = await _harness.RunAsync("repair", "--force");

        // Assert
        (exit, console.Stderr).Should().Be((4, "remind: unexpected argument '--force' (usage: zyggy remind repair)\n"));
    }
}
