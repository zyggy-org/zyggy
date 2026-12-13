using Microsoft.Extensions.Logging;

using Zyggy.Core.Verbs;

namespace Zyggy.Core.Reminders;

/// <summary>
/// Central's due check (spec 46 Reminder states; spec 67 BR-17, no owner mail): one run per minute moves every open reminder whose time
/// has come to <c>due</c>, where it stays until the owner marks it done, cancels it or moves it. A timed reminder's time is its due; a day
/// reminder's is <c>dayNotifyAt</c> on its local day, so one added later that day, or found past its time after a restart, becomes due at
/// the next run. Nothing is sent: the owner sees a due reminder in <c>zyggy remind list</c> and in the brief. A reminder an older node
/// stored as <c>notified</c> is never rewritten. An unreadable store or a missing time zone skips the run, logged once. Model-free; never
/// throws to the caller except on cancellation.
/// </summary>
internal sealed partial class ReminderDueCheck(
    TimeProvider clock,
    IReadOnlyDictionary<string, string?> environment,
    Func<string, TimeZoneInfo> findTimeZone,
    TimeOnly dayNotifyAt,
    ILogger<ReminderDueCheck> logger,
    TimeSpan? lockWait = null)
{
    // Another writer holds the lock for one write only; a test shortens the wait.
    private readonly TimeSpan _lockWait = lockWait ?? TimeSpan.FromSeconds(10);

    private readonly ReminderPaths _paths = new(environment);

    private string? _checkProblem;

    /// <summary>One check: open reminders whose time has come become due.</summary>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A task that completes when the check is done.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (Zone() is not { } zone)
        {
            return;
        }

        using var held = await ReminderLock.AcquireAsync(_paths, _lockWait, cancellationToken).ConfigureAwait(false);
        if (held is null)
        {
            return;
        }

        if (ReminderStore.Load(_paths) is not { } document)
        {
            Report("store unreadable, check skipped: " + _paths.RemindersFile);
            return;
        }

        _checkProblem = null;
        var items = document.Items
            .Select(i => i.State == ReminderState.Open && DueAt(i, zone) <= now ? i with { State = ReminderState.Due } : i)
            .ToList();
        if (!items.SequenceEqual(document.Items))
        {
            ReminderStore.Save(_paths, document with { Items = items });
        }
    }

    // A day reminder becomes due at dayNotifyAt on its local day; a timed one at its due.
    private DateTimeOffset DueAt(Reminder item, TimeZoneInfo zone)
    {
        if (item.Kind == ReminderKind.Time)
        {
            return item.DueUtc;
        }

        var local = item.LocalDay.ToDateTime(dayNotifyAt);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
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
}
