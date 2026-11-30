using Microsoft.Extensions.Logging;

using NSubstitute;

using Zyggy.Core.Reminders;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Reminders;

// AC-11, AC-12, AC-13: Central's node notifies a due reminder once, through a substituted INotifier, a fake clock and the store on
// disk. The harness starts on Sunday 29 November 2026, 11:00 in Brussels (10:00 UTC); dayNotifyAt is 08:00 local.
public sealed class ReminderDueNoticesTests : IDisposable
{
    private readonly ReminderHarness _harness = new();

    private readonly INotifier _notifier = Substitute.For<INotifier>();

    private readonly RecordingLogger<ReminderDueNotices> _log = new();

    private readonly List<(DateTimeOffset At, OwnerNotice Notice)> _sent = [];

    private bool _failing;

    public ReminderDueNoticesTests()
    {
        _notifier.NotifyAsync(Arg.Any<OwnerNotice>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            if (_failing)
            {
                throw new InvalidOperationException("mailbox unreachable");
            }

            _sent.Add((_harness.Clock.GetUtcNow(), call.Arg<OwnerNotice>()));
            return Task.CompletedTask;
        });
    }

    public void Dispose() => _harness.Dispose();

    private ReminderDueNotices Service(TimeSpan? lockWait = null) =>
        new(_notifier, _harness.Clock, _harness.Environment, ReminderHarness.FindTimeZone, new TimeOnly(8, 0), _log, lockWait);

    private async Task AddAsync(params string[] args)
    {
        var (exit, console) = await _harness.RunAsync(["add", .. args]);
        exit.Should().Be(0, console.Stderr);
    }

    /// <summary>Moves the clock to <paramref name="utc"/> (later than now) and runs one check.</summary>
    private async Task CheckAtAsync(ReminderDueNotices service, DateTimeOffset utc)
    {
        _harness.Clock.SetUtcNow(utc);
        await service.RunAsync(TestContext.Current.CancellationToken);
    }

    private static DateTimeOffset Utc(int day, int hour, int minute = 0, int second = 0) => new(2026, 11, day, hour, minute, second, TimeSpan.Zero);

    private string StoredState(int index) => _harness.Items()[index]["state"];

    // AC-11: a timed reminder is notified at its local time, once.
    [Fact]
    public async Task Run_TimedReminder_NotifiedOnceAtItsTime()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        var service = Service();

        // Act: 13:59, 14:00 and 14:01 local
        await CheckAtAsync(service, Utc(29, 12, 59));
        await CheckAtAsync(service, Utc(29, 13, 0));
        await CheckAtAsync(service, Utc(29, 13, 1));

        // Assert
        _sent.Select(s => s.At).Should().Equal(Utc(29, 13, 0));
    }

    // AC-11: a day reminder is notified once at dayNotifyAt of its day.
    [Fact]
    public async Task Run_DayReminder_NotifiedOnceAtDayNotifyAt()
    {
        // Arrange
        await AddAsync("--due", "2026-11-30", "--text", "call alice");
        var service = Service();

        // Act: 07:59, 08:00 and 08:01 local on Monday 30 November
        await CheckAtAsync(service, Utc(30, 6, 59));
        await CheckAtAsync(service, Utc(30, 7, 0));
        await CheckAtAsync(service, Utc(30, 7, 1));

        // Assert
        _sent.Select(s => s.At).Should().Equal(Utc(30, 7, 0));
    }

    // AC-11: a day reminder for today added after dayNotifyAt is notified at the next check.
    [Fact]
    public async Task Run_DayReminderForTodayAddedAfterDayNotifyAt_NotifiedAtNextCheck()
    {
        // Arrange: it is 11:00 local
        await AddAsync("--due", "2026-11-29", "--text", "call alice");
        var service = Service();

        // Act
        await CheckAtAsync(service, Utc(29, 10, 1));

        // Assert
        _sent.Select(s => s.At).Should().Equal(Utc(29, 10, 1));
    }

    // AC-11: reminders due in the same minute share one notice.
    [Fact]
    public async Task Run_TwoRemindersDueTheSameMinute_OneNoticeWithBoth()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "first");
        await AddAsync("--due", "2026-11-29T14:00", "--text", "second");
        var service = Service();

        // Act
        await CheckAtAsync(service, Utc(29, 13, 0));

        // Assert: by number within the same due
        _sent.Should().ContainSingle().Which.Notice.Lines.Should().Equal(
            "Reminder R1 is due (Sun 29 Nov 14:00).",
            "Reminder R2 is due (Sun 29 Nov 14:00).",
            ReminderDueNotices.LastLine);
    }

    // AC-11: a reminder the owner marks done while its notice is being sent stays done.
    [Fact]
    public async Task Run_ReminderDoneWhileNoticeSent_StaysDone()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        _notifier.NotifyAsync(Arg.Any<OwnerNotice>(), Arg.Any<CancellationToken>()).Returns(async _ => await _harness.RunAsync("done", "R1"));

        // Act
        await CheckAtAsync(Service(), Utc(29, 13, 0));

        // Assert
        StoredState(0).Should().Be("done");
    }

    // AC-11: while another writer holds the store's lock the check waits for the next run and changes nothing.
    [Fact]
    public async Task Run_StoreLockHeld_NoNoticeStoreUnchanged()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        var service = Service(lockWait: TimeSpan.FromMilliseconds(100));
        using var held = _harness.HoldLock();

        // Act
        await CheckAtAsync(service, Utc(29, 13, 0));

        // Assert
        _sent.Should().BeEmpty();
    }

    // AC-12: a cancelled run stops; it is not taken for a refused notice.
    [Fact]
    public async Task Run_CancelledWhileNotifying_Throws()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        using var cancel = new CancellationTokenSource();
        _notifier.NotifyAsync(Arg.Any<OwnerNotice>(), Arg.Any<CancellationToken>()).Returns<Task>(_ =>
        {
            cancel.Cancel();
            throw new OperationCanceledException(cancel.Token);
        });
        _harness.Clock.SetUtcNow(Utc(29, 13, 0));

        // Act
        var run = () => Service().RunAsync(cancel.Token);

        // Assert
        await run.Should().ThrowAsync<OperationCanceledException>();
    }

    // AC-11: a notified reminder is kept as notified in the store.
    [Fact]
    public async Task Run_NoticeAccepted_StoredAsNotified()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");

        // Act
        await CheckAtAsync(Service(), Utc(29, 13, 0));

        // Assert
        _harness.Items()[0].Should().Contain("state", "notified").And.Contain("notified", "2026-11-29T13:00:00Z");
    }

    // AC-11: nothing is notified twice across a restart.
    [Fact]
    public async Task Run_RestartAfterNotice_NotNotifiedAgain()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        await CheckAtAsync(Service(), Utc(29, 13, 0));

        // Act: a new service over the same store, as after a node restart
        await CheckAtAsync(Service(), Utc(29, 13, 5));

        // Assert
        _sent.Should().ContainSingle();
    }

    // AC-11: a reminder done before its time is never notified.
    [Fact]
    public async Task Run_ReminderDoneBeforeItsTime_NotNotified()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        (await _harness.RunAsync("done", "R1")).Exit.Should().Be(0);

        // Act
        await CheckAtAsync(Service(), Utc(29, 13, 0));

        // Assert
        _sent.Should().BeEmpty();
    }

    // AC-11: a notified reminder changed to a new due is notified again at its new due.
    [Fact]
    public async Task Run_NotifiedReminderChangedToNewDue_NotifiedAgainAtNewDue()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        var service = Service();
        await CheckAtAsync(service, Utc(29, 13, 0));
        (await _harness.RunAsync("change", "R1", "--due", "2026-11-29T16:00")).Exit.Should().Be(0);

        // Act
        await CheckAtAsync(service, Utc(29, 15, 0));

        // Assert
        _sent.Select(s => s.At).Should().Equal(Utc(29, 13, 0), Utc(29, 15, 0));
    }

    // AC-12: a refused notice leaves the reminder due.
    [Fact]
    public async Task Run_NoticeRefused_ReminderStaysDue()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        _failing = true;

        // Act
        await CheckAtAsync(Service(), Utc(29, 13, 0));

        // Assert
        StoredState(0).Should().Be("due");
    }

    // AC-12: a refused notice is retried a minute later, not before.
    [Fact]
    public async Task Run_NoticeRefused_RetriedAMinuteLater()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        var service = Service();
        _failing = true;
        await CheckAtAsync(service, Utc(29, 13, 0));
        _failing = false;

        // Act: half a minute later, then a minute later
        await CheckAtAsync(service, Utc(29, 13, 0, 30));
        await CheckAtAsync(service, Utc(29, 13, 1));

        // Assert
        _sent.Select(s => s.At).Should().Equal(Utc(29, 13, 1));
    }

    // AC-12: a failure streak is logged once.
    [Fact]
    public async Task Run_NoticeRefusedThreeTimes_LoggedOnce()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        var service = Service();
        _failing = true;

        // Act
        await CheckAtAsync(service, Utc(29, 13, 0));
        await CheckAtAsync(service, Utc(29, 13, 1));
        await CheckAtAsync(service, Utc(29, 13, 2));

        // Assert
        _log.AtLevel(LogLevel.Error).Should().ContainSingle().Which.Message.Should().Contain("mailbox unreachable");
    }

    // AC-12: a new failure streak after a success is logged again.
    [Fact]
    public async Task Run_NewFailureStreakAfterSuccess_LoggedAgain()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "first");
        await AddAsync("--due", "2026-11-29T15:00", "--text", "second");
        var service = Service();
        _failing = true;
        await CheckAtAsync(service, Utc(29, 13, 0));
        _failing = false;
        await CheckAtAsync(service, Utc(29, 13, 1));
        _failing = true;

        // Act
        await CheckAtAsync(service, Utc(29, 14, 0));

        // Assert
        _log.AtLevel(LogLevel.Error).Should().HaveCount(2);
    }

    // AC-13: a node down over the due times notifies every missed reminder on start, in one notice.
    [Fact]
    public async Task Run_FirstCheckAfterDueTimesPassed_OneNoticeWithEveryMissedReminder()
    {
        // Arrange: two reminders due while the node was down, one still ahead
        await AddAsync("--due", "2026-11-29T14:00", "--text", "first");
        await AddAsync("--due", "2026-11-29T15:00", "--text", "second");
        await AddAsync("--due", "2026-11-29T20:00", "--text", "later");
        _harness.Clock.SetUtcNow(Utc(29, 16, 0));

        // Act
        await Service().RunAsync(TestContext.Current.CancellationToken);

        // Assert
        _sent.Should().ContainSingle().Which.Notice.Lines.Should().Equal(
            "Reminder R1 is due (Sun 29 Nov 14:00).",
            "Reminder R2 is due (Sun 29 Nov 15:00).",
            ReminderDueNotices.LastLine);
    }

    // AC-13: a reminder left due by a notice refused before a restart is notified on start.
    [Fact]
    public async Task Run_RestartWithReminderLeftDue_NotifiedOnStart()
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        _failing = true;
        await CheckAtAsync(Service(), Utc(29, 13, 0));
        _failing = false;

        // Act: a new service, before the old one's retry minute
        await CheckAtAsync(Service(), Utc(29, 13, 0, 10));

        // Assert
        _sent.Select(s => s.At).Should().Equal(Utc(29, 13, 0, 10));
    }

    // Spec 46 Failure modes: an unreadable store is left untouched, nothing is notified, and it is logged once.
    [Fact]
    public async Task Run_StoreUnreadable_NoNoticeFileUntouchedLoggedOnce()
    {
        // Arrange
        _harness.WriteStore("{ not json");
        var service = Service();

        // Act
        await CheckAtAsync(service, Utc(29, 13, 0));
        await CheckAtAsync(service, Utc(29, 13, 1));

        // Assert
        (_sent.Count, _harness.StoreText(), _log.AtLevel(LogLevel.Error).Select(e => e.Message).Single())
            .Should().Be((0, "{ not json", "reminders: store unreadable, check skipped: " + _harness.StoreFile));
    }

    // Spec 46 Failure modes: without ZYGGY_TIMEZONE (missing or empty) or with an unknown one the node does not check, and logs it once.
    [Theory]
    [InlineData(null, "ZYGGY_TIMEZONE is not set")]
    [InlineData("", "ZYGGY_TIMEZONE is not set")]
    [InlineData("Mars/Olympus", "ZYGGY_TIMEZONE 'Mars/Olympus' is not a known time zone")]
    public async Task Run_TimeZoneMissingOrUnknown_NoNoticeLoggedOnce(string? zone, string logged)
    {
        // Arrange
        await AddAsync("--due", "2026-11-29T14:00", "--text", "pay the acme invoice");
        _harness.Environment["ZYGGY_TIMEZONE"] = zone;
        var service = Service();

        // Act
        await CheckAtAsync(service, Utc(29, 13, 0));
        await CheckAtAsync(service, Utc(29, 13, 1));

        // Assert
        (_sent.Count, _log.AtLevel(LogLevel.Error).Select(e => e.Message).Single()).Should().Be((0, $"reminders: {logged}, check skipped"));
    }
}
