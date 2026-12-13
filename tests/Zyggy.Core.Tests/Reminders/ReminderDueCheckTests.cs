using Microsoft.Extensions.Logging;

using Zyggy.Core.Reminders;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Reminders;

// Spec 67 AC-18 (BR-17), and spec 46 AC-11/AC-13 for the timing: Central's due check moves an open reminder to due at its time and
// sends nothing; a fake clock and the store on disk. The harness starts on Sunday 29 November 2026, 11:00 in Brussels (10:00 UTC);
// dayNotifyAt is 08:00 local.
public sealed class ReminderDueCheckTests : IDisposable
{
    private readonly ReminderHarness _harness = new();

    private readonly RecordingLogger<ReminderDueCheck> _log = new();

    public void Dispose() => _harness.Dispose();

    private ReminderDueCheck Service(TimeSpan? lockWait = null) =>
        new(_harness.Clock, _harness.Environment, ReminderHarness.FindTimeZone, new TimeOnly(8, 0), _log, lockWait);

    private async Task AddAsync(params string[] args)
    {
        var (exit, console) = await _harness.RunAsync(["add", .. args]);
        exit.Should().Be(0, console.Stderr);
    }

    /// <summary>Moves the clock to <paramref name="utc"/> (later than now), runs one check and returns the first reminder's stored state.</summary>
    private async Task<string> StateAtAsync(ReminderDueCheck service, DateTimeOffset utc)
    {
        _harness.Clock.SetUtcNow(utc);
        await service.RunAsync(TestContext.Current.CancellationToken);
        return StoredState(0);
    }

    private static DateTimeOffset Utc(int day, int hour, int minute = 0) => new(2026, 11, day, hour, minute, 0, TimeSpan.Zero);

    private string StoredState(int index) => _harness.Items()[index]["state"];

    // AC-18: a timed reminder stays open until its local time and is due from then on, and stays due.
    [Fact]
    public async Task Run_TimedReminder_DueFromItsTime()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        var service = Service();

        // Act: 13:59, 14:00 and 14:05 local
        string[] states = [await StateAtAsync(service, Utc(29, 12, 59)), await StateAtAsync(service, Utc(29, 13, 0)), await StateAtAsync(service, Utc(29, 13, 5))];

        // Assert
        states.Should().Equal("open", "due", "due");
    }

    // AC-18: a day reminder becomes due at dayNotifyAt of its day.
    [Fact]
    public async Task Run_DayReminder_DueAtDayNotifyAt()
    {
        // Arrange
        await AddAsync("--due", "2026-11-30", "--text", "call alice");
        var service = Service();

        // Act: 07:59 and 08:00 local on Monday 30 November
        string[] states = [await StateAtAsync(service, Utc(30, 6, 59)), await StateAtAsync(service, Utc(30, 7, 0))];

        // Assert
        states.Should().Equal("open", "due");
    }

    // AC-18: a day reminder for today added after dayNotifyAt is due at the next check.
    [Fact]
    public async Task Run_DayReminderForTodayAddedAfterDayNotifyAt_DueAtNextCheck()
    {
        // Arrange: it is 11:00 local
        await AddAsync("--due", "2026-11-29", "--text", "call alice");

        // Act
        string state = await StateAtAsync(Service(), Utc(29, 10, 1));

        // Assert
        state.Should().Be("due");
    }

    // AC-18 (spec 46 AC-13): a node down over the due times makes every missed reminder due on start, and the later one stays open.
    [Fact]
    public async Task Run_FirstCheckAfterDueTimesPassed_EveryMissedReminderDue()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "first");
        await AddAsync("--due", "2026-11-29T15:00", "--text", "second");
        await AddAsync("--due", "2026-11-29T20:00", "--text", "later");

        // Act
        await StateAtAsync(Service(), Utc(29, 16, 0));

        // Assert
        new[] { StoredState(0), StoredState(1), StoredState(2) }.Should().Equal("due", "due", "open");
    }

    // AC-18: a reminder done before its time stays done.
    [Fact]
    public async Task Run_ReminderDoneBeforeItsTime_StaysDone()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        (await _harness.RunAsync("done", "R1")).Exit.Should().Be(0);

        // Act
        string state = await StateAtAsync(Service(), Utc(29, 13, 0));

        // Assert
        state.Should().Be("done");
    }

    // AC-18: a due reminder moved to a new due is open again and due again at its new time.
    [Fact]
    public async Task Run_DueReminderChangedToNewDue_DueAgainAtNewDue()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        var service = Service();
        await StateAtAsync(service, Utc(29, 13, 0));
        (await _harness.RunAsync("change", "R1", "--due", "2026-11-29T16:00")).Exit.Should().Be(0);

        // Act: 15:30 and 16:00 local
        string[] states = [await StateAtAsync(service, Utc(29, 14, 30)), await StateAtAsync(service, Utc(29, 15, 0))];

        // Assert
        states.Should().Equal("open", "due");
    }

    // AC-18 (Edge cases): a reminder an older node stored as notified is never rewritten.
    [Fact]
    public async Task Run_StoredNotified_StoreUnchanged()
    {
        // Arrange
        string store = """{"schema":1,"next":2,"items":[{"id":"R1","text":"pay the acme invoice","due_utc":"2026-11-28T13:00:00Z","due_local":"2026-11-28T14:00","kind":"time","state":"notified","created":"2026-11-27T10:00:00Z","changed":"2026-11-27T10:00:00Z","notified":"2026-11-28T13:00:00Z"}]}""";
        _harness.WriteStore(store);

        // Act
        await StateAtAsync(Service(), Utc(29, 13, 0));

        // Assert
        _harness.StoreText().Should().Be(store);
    }

    // AC-18: while another writer holds the store's lock the check changes nothing.
    [Fact]
    public async Task Run_StoreLockHeld_StaysOpen()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        var service = Service(lockWait: TimeSpan.FromMilliseconds(100));
        using var held = _harness.HoldLock();

        // Act
        _harness.Clock.SetUtcNow(Utc(29, 13, 0));
        await service.RunAsync(TestContext.Current.CancellationToken);

        // Assert
        StoredState(0).Should().Be("open");
    }

    // Spec 46 Failure modes: an unreadable store is left untouched and logged once.
    [Fact]
    public async Task Run_StoreUnreadable_FileUntouchedLoggedOnce()
    {
        // Arrange
        _harness.WriteStore("{ not json");
        var service = Service();
        _harness.Clock.SetUtcNow(Utc(29, 13, 0));

        // Act
        await service.RunAsync(TestContext.Current.CancellationToken);
        await service.RunAsync(TestContext.Current.CancellationToken);

        // Assert
        (_harness.StoreText(), _log.AtLevel(LogLevel.Error).Select(e => e.Message).Single())
            .Should().Be(("{ not json", "reminders: store unreadable, check skipped: " + _harness.StoreFile));
    }

    // Spec 46 Failure modes: without ZYGGY_TIMEZONE (missing or empty) or with an unknown one the node does not check, and logs it once.
    [Theory]
    [InlineData(null, "ZYGGY_TIMEZONE is not set")]
    [InlineData("", "ZYGGY_TIMEZONE is not set")]
    [InlineData("Mars/Olympus", "ZYGGY_TIMEZONE 'Mars/Olympus' is not a known time zone")]
    public async Task Run_TimeZoneMissingOrUnknown_StaysOpenLoggedOnce(string? zone, string logged)
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        _harness.Environment["ZYGGY_TIMEZONE"] = zone;
        var service = Service();
        await StateAtAsync(service, Utc(29, 13, 0));

        // Act
        string state = await StateAtAsync(service, Utc(29, 13, 1));

        // Assert
        (state, _log.AtLevel(LogLevel.Error).Select(e => e.Message).Single()).Should().Be(("open", $"reminders: {logged}, check skipped"));
    }
}
