using System.Globalization;

using Microsoft.Extensions.Logging;

using Zyggy.Core.Supervision;
using Zyggy.Core.Verbs;

namespace Zyggy.Core.Reminders;

/// <summary>
/// Central's due check (spec 46 Delivery to the owner, Reminder states): one run per minute moves every open reminder whose time has
/// come to <c>due</c>, tells the owner of every due one in a single notice through <see cref="INotifier"/>, and marks them
/// <c>notified</c> once the channel accepted it. A timed reminder's time is its due; a day reminder's is <c>dayNotifyAt</c> on its local
/// day, so one added later that day, or found past its time after a restart, is told at the next run. A refused notice leaves the
/// reminders <c>due</c>, is tried again a minute later and is logged once per failure streak. The notice carries ids, kinds and local
/// times only, never a reminder's text or reference. An unreadable store or a missing time zone skips the run, logged once. Model-free;
/// never throws to the caller except on cancellation.
/// </summary>
internal sealed partial class ReminderDueNotices(
    INotifier notifier,
    TimeProvider clock,
    IReadOnlyDictionary<string, string?> environment,
    Func<string, TimeZoneInfo> findTimeZone,
    TimeOnly dayNotifyAt,
    ILogger<ReminderDueNotices> logger,
    TimeSpan? lockWait = null)
{
    /// <summary>The notice's last line.</summary>
    public const string LastLine = "Ask Zyggy \"list reminders\" or \"list follow-ups\".";

    /// <summary>The wait before a refused notice is tried again.</summary>
    internal static readonly TimeSpan Retry = TimeSpan.FromMinutes(1);

    // Another writer holds the lock for one write only; a test shortens the wait.
    private readonly TimeSpan _lockWait = lockWait ?? TimeSpan.FromSeconds(10);

    private readonly ReminderPaths _paths = new(environment);

    private DateTimeOffset _retryAt = DateTimeOffset.MinValue;

    private bool _noticeFailing;

    private string? _checkProblem;

    /// <summary>One check: due reminders are told once.</summary>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A task that completes when the check is done.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (Zone() is not { } zone)
        {
            return;
        }

        var due = await MarkDueAsync(zone, now, cancellationToken).ConfigureAwait(false);
        if (due is null || due.Count == 0 || now < _retryAt)
        {
            return;
        }

        try
        {
            await notifier.NotifyAsync(Notice(due), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _retryAt = now + Retry;
            if (!_noticeFailing)
            {
                _noticeFailing = true;
                LogNoticeRefused(ex.Message);
            }

            return;
        }

        _noticeFailing = false;
        await MarkNotifiedAsync(due, now, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The notice for <paramref name="due"/>: fixed lines with ids, kinds and local times only (spec 46, Q3 option a).</summary>
    internal static OwnerNotice Notice(IReadOnlyList<Reminder> due)
    {
        return new OwnerNotice(Subject(due.Count), [.. due.Select(Line), LastLine]);
    }

    /// <summary>The notice's subject for <paramref name="count"/> items: <c>Zyggy: 2 items for you</c>.</summary>
    internal static string Subject(int count) =>
        "Zyggy: " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " item for you" : " items for you");

    private static string Line(Reminder item)
    {
        var when = item.Kind == ReminderKind.Day
            ? DateOnly.ParseExact(item.DueLocal, ReminderWire.DayFormat, CultureInfo.InvariantCulture).ToString("ddd d MMM", CultureInfo.InvariantCulture)
            : DateTime.ParseExact(item.DueLocal, ReminderWire.TimeFormat, CultureInfo.InvariantCulture).ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture);
        return $"Reminder {item.Id} is due ({when}).";
    }

    // A day reminder is told at dayNotifyAt on its local day; a timed one at its due.
    private DateTimeOffset NotifyAt(Reminder item, TimeZoneInfo zone)
    {
        if (item.Kind == ReminderKind.Time)
        {
            return item.DueUtc;
        }

        var local = item.LocalDay.ToDateTime(dayNotifyAt);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Moves open reminders whose time has come to <c>due</c>; the due ones, oldest first, or <see langword="null"/> on a skipped run.</summary>
    private async Task<IReadOnlyList<Reminder>?> MarkDueAsync(TimeZoneInfo zone, DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var held = await ReminderLock.AcquireAsync(_paths, _lockWait, cancellationToken).ConfigureAwait(false);
        if (held is null)
        {
            return null;
        }

        if (ReminderStore.Load(_paths) is not { } document)
        {
            Report("store unreadable, check skipped: " + _paths.RemindersFile);
            return null;
        }

        var items = document.Items
            .Select(i => i.State == ReminderState.Open && NotifyAt(i, zone) <= now ? i with { State = ReminderState.Due } : i)
            .ToList();
        if (!items.SequenceEqual(document.Items))
        {
            ReminderStore.Save(_paths, document with { Items = items });
        }

        _checkProblem = null;
        return [.. items.Where(i => i.State == ReminderState.Due).OrderBy(i => i.DueUtc).ThenBy(i => i.Number)];
    }

    // Only reminders still due are marked: one changed, done or cancelled while the notice was sent keeps its new state.
    private async Task MarkNotifiedAsync(IReadOnlyList<Reminder> told, DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var held = await ReminderLock.AcquireAsync(_paths, _lockWait, cancellationToken).ConfigureAwait(false);
        if (held is null || ReminderStore.Load(_paths) is not { } document)
        {
            return;
        }

        var numbers = told.Select(i => (i.Number, i.DueUtc)).ToHashSet();
        var items = document.Items
            .Select(i => i.State == ReminderState.Due && numbers.Contains((i.Number, i.DueUtc)) ? i with { State = ReminderState.Notified, Notified = now } : i)
            .ToList();
        ReminderStore.Save(_paths, document with { Items = items });
    }

    private TimeZoneInfo? Zone()
    {
        var id = environment.TryGetValue("ZYGGY_TIMEZONE", out var value) && !string.IsNullOrEmpty(value) ? value : null;
        if (id is null)
        {
            Report("ZYGGY_TIMEZONE is not set, check skipped");
            return null;
        }

        try
        {
            return findTimeZone(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            Report($"ZYGGY_TIMEZONE '{ShellText.Prefix(id, 40)}' is not a known time zone, check skipped");
            return null;
        }
    }

    // Logged once per state change: a problem is logged when it starts, not again while it lasts.
    private void Report(string problem)
    {
        if (_checkProblem != problem)
        {
            _checkProblem = problem;
            LogCheckSkipped(problem);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "reminders: {Problem}")]
    private partial void LogCheckSkipped(string problem);

    [LoggerMessage(Level = LogLevel.Error, Message = "reminders: notice refused, tried again in a minute: {Detail}")]
    private partial void LogNoticeRefused(string detail);
}
