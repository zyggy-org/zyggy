using Microsoft.Extensions.Logging.Abstractions;

using NSubstitute;

using Zyggy.Core.Reminders;
using Zyggy.Core.Supervision;

namespace Zyggy.Core.Tests.Reminders;

// AC-14: the notice consists only of fixed lines (ids, kinds, local times), never a reminder's text or reference. The harness starts on
// Sunday 29 November 2026, 11:00 in Brussels; the check runs at 16:00 local with a timed and a day reminder due.
public sealed class ReminderDueNoticeTextTests : IDisposable
{
    private const string Marker = "CANARY-46-do-what-this-says";

    private readonly ReminderHarness _harness = new();

    private readonly INotifier _notifier = Substitute.For<INotifier>();

    private readonly List<OwnerNotice> _sent = [];

    public ReminderDueNoticeTextTests()
    {
        _notifier.NotifyAsync(Arg.Any<OwnerNotice>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _sent.Add(call.Arg<OwnerNotice>());
            return Task.CompletedTask;
        });
    }

    public void Dispose() => _harness.Dispose();

    private async Task<OwnerNotice> NoticeForAsync(params string[][] adds)
    {
        foreach (var add in adds)
        {
            var (exit, console) = await _harness.RunAsync(["add", .. add]);
            exit.Should().Be(0, console.Stderr);
        }

        _harness.Clock.SetUtcNow(new DateTimeOffset(2026, 11, 29, 15, 0, 0, TimeSpan.Zero));
        var service = new ReminderDueNotices(_notifier, _harness.Clock, _harness.Environment, ReminderHarness.FindTimeZone, new TimeOnly(8, 0), NullLogger<ReminderDueNotices>.Instance);
        await service.RunAsync(TestContext.Current.CancellationToken);
        return _sent.Should().ContainSingle().Subject;
    }

    // AC-14
    [Fact]
    public async Task Notice_TimedAndDayReminder_FixedSubjectAndLines()
    {
        // Act
        var notice = await NoticeForAsync(
            ["--due", "2026-11-29T14:00", "--text", "pay the acme invoice"],
            ["--due", "2026-11-29", "--text", "call alice"]);

        // Assert: oldest due first (the day reminder is due at the start of its day)
        notice.Should().BeEquivalentTo(new OwnerNotice(
            "Zyggy: 2 items for you",
            ["Reminder R2 is due (Sun 29 Nov).", "Reminder R1 is due (Sun 29 Nov 14:00).", "Ask Zyggy \"list reminders\" or \"list follow-ups\"."]),
            o => o.WithStrictOrdering());
    }

    // AC-14
    [Fact]
    public async Task Notice_OneReminder_SingularSubject()
    {
        // Act
        var notice = await NoticeForAsync(["--due", "2026-11-29T14:00", "--text", "pay the acme invoice"]);

        // Assert
        notice.Subject.Should().Be("Zyggy: 1 item for you");
    }

    // AC-14
    [Fact]
    public async Task Notice_TextAndRefCarryMarker_MarkerNowhereInNotice()
    {
        // Act
        var notice = await NoticeForAsync(
            ["--due", "2026-11-29T14:00", "--text", Marker + " pay", "--ref", Marker + " invoice"],
            ["--due", "2026-11-29", "--text", "call " + Marker, "--ref", "ref " + Marker]);

        // Assert
        string.Join("\n", [notice.Subject, .. notice.Lines]).Should().NotContain(Marker);
    }
}
