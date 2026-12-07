using System.Globalization;

using Microsoft.Extensions.Logging;

using Zyggy.Core.Configuration;
using Zyggy.Core.M365.Graph;
using Zyggy.Core.Supervision;
using Zyggy.Core.Verbs;

namespace Zyggy.Core.Reminders;

/// <summary>
/// Central's follow-up check (spec 46 Mail follow-ups, Follow-up states), model-free, one run per minute. A <c>locating</c> follow-up is
/// matched to its Sent Items copy — sent from 2 minutes before to <c>locateWindowMinutes</c> after the logged time, the same recipient
/// set, the same subject after trimming — and becomes <c>watching</c> with the copy's ids; none or several by the end of the window is
/// <c>unmatched</c>. A <c>watching</c> one is checked for an NDR (message class <c>REPORT.IPM.Note.NDR</c>, received after the send, in
/// its conversation, or else ending with its subject while naming no other mail sent in the window) at 2, 5, 15, 30 and 60 minutes after
/// the send, then hourly, until <c>bounceWindowHours</c>: found is <c>bounced</c>; none by the end is <c>closed</c>, decided only by a
/// successful check, so a window that ends during an outage is extended to the first one. With the owner's reply watch (slice 10) the
/// checks go on hourly until the watch's end, reading the mail's conversation in every folder (Q7): a message from a recipient received
/// after the send is <c>replied</c>, closed untold; none by the end is <c>no_reply</c>, and the bounce window's end no longer closes it.
/// <c>bounced</c>, <c>unmatched</c> and <c>no_reply</c> are told once in one fixed-text notice (ids, kinds, local times; Q3). Graph
/// metadata reads only. A failure leaves the store as it is and is logged once per streak.
/// </summary>
internal sealed partial class FollowUpBounceCheck(
    IGraphReader graph,
    INotifier notifier,
    TimeProvider clock,
    IReadOnlyDictionary<string, string?> environment,
    Func<string, TimeZoneInfo> findTimeZone,
    FollowUpSettings settings,
    ILogger<FollowUpBounceCheck> logger,
    TimeSpan? lockWait = null)
{
    private static readonly TimeSpan LocateLead = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan[] EarlyChecks = [.. new[] { 2, 5, 15, 30, 60 }.Select(m => TimeSpan.FromMinutes(m))];

    private readonly TimeSpan _lockWait = lockWait ?? TimeSpan.FromSeconds(10);

    private readonly ReminderPaths _paths = new(environment);

    private DateTimeOffset _retryAt = DateTimeOffset.MinValue;

    private bool _noticeFailing;

    private bool _graphFailing;

    private string? _checkProblem;

    private TimeSpan LocateWindow => TimeSpan.FromMinutes(settings.LocateWindowMinutes);

    private TimeSpan BounceWindow => TimeSpan.FromHours(settings.BounceWindowHours);

    /// <summary>One check: locate, look for NDRs, close, and tell the owner of what ended badly.</summary>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A task that completes when the check is done.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (Zone() is not { } zone || await SnapshotAsync(cancellationToken).ConfigureAwait(false) is not { } snapshot)
        {
            return;
        }

        var changes = await DecideAsync(snapshot, now, cancellationToken).ConfigureAwait(false);
        var untold = await ApplyAsync(changes, cancellationToken).ConfigureAwait(false);
        if (untold is null || untold.Count == 0 || now < _retryAt)
        {
            return;
        }

        try
        {
            await notifier.NotifyAsync(Notice(untold, zone), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _retryAt = now + ReminderDueNotices.Retry;
            if (!_noticeFailing)
            {
                _noticeFailing = true;
                LogNoticeRefused(ex.Message);
            }

            return;
        }

        _noticeFailing = false;
        await MarkToldAsync(untold, now, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The notice for <paramref name="untold"/>: fixed lines with ids, kinds and local times only (spec 46, Q3 option a).</summary>
    internal static OwnerNotice Notice(IReadOnlyList<FollowUp> untold, TimeZoneInfo zone) =>
        new(ReminderDueNotices.Subject(untold.Count), [.. untold.Select(f => Line(f, zone)), ReminderDueNotices.LastLine]);

    private static string Line(FollowUp item, TimeZoneInfo zone)
    {
        var sent = TimeZoneInfo.ConvertTime(item.Sent, zone).ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture);
        return item.State switch
        {
            FollowUpState.Bounced => $"Mail follow-up {item.Id}: not delivered (sent {sent}).",
            FollowUpState.NoReply => $"Mail follow-up {item.Id}: no reply in {item.ReplyDays.GetValueOrDefault().ToString(CultureInfo.InvariantCulture)} days (sent {sent}).",
            _ => $"Mail follow-up {item.Id}: cannot be followed (not found in Sent Items).",
        };
    }

    private static bool IsTold(FollowUpState state) => state is FollowUpState.Bounced or FollowUpState.Unmatched or FollowUpState.NoReply;

    private static string Iso(DateTimeOffset at) => ReminderWire.Instant(at);

    private static DateTimeOffset? Parse(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? at : null;

    private static bool Names(NdrMessage ndr, FollowUp item) =>
        item.Subject.Trim() is { Length: > 0 } subject && ndr.Subject.TrimEnd().EndsWith(subject, StringComparison.Ordinal);

    private async Task<IReadOnlyList<FollowUp>?> SnapshotAsync(CancellationToken cancellationToken)
    {
        using var held = await ReminderLock.AcquireAsync(_paths, _lockWait, cancellationToken).ConfigureAwait(false);
        if (held is null)
        {
            return null;
        }

        if (FollowUpStore.Load(_paths) is not { } document)
        {
            Report("store unreadable, check skipped: " + _paths.FollowUpsFile);
            return null;
        }

        _checkProblem = null;
        return document.Items;
    }

    // The Graph work, outside the lock: each active follow-up's next state; the run stops at the first failed read.
    private async Task<List<(FollowUp Before, FollowUp After)>> DecideAsync(IReadOnlyList<FollowUp> items, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var changes = new List<(FollowUp, FollowUp)>();
        foreach (var item in items.Where(i => i.State is FollowUpState.Locating or FollowUpState.Watching))
        {
            var next = item;
            if (next.State == FollowUpState.Locating)
            {
                var copies = await graph.SentCopiesAsync(Iso(item.Sent - LocateLead), Iso(item.Sent + LocateWindow), cancellationToken).ConfigureAwait(false);
                if (Failed(copies.Failure))
                {
                    break;
                }

                next = Located(next, copies.Value!, now);
            }

            if (next.State == FollowUpState.Watching && CheckDue(next, now))
            {
                var (watched, failed) = await WatchAsync(next, items, now, cancellationToken).ConfigureAwait(false);
                if (failed)
                {
                    if (next != item)
                    {
                        changes.Add((item, next));
                    }

                    break;
                }

                next = watched;
            }

            if (next != item)
            {
                changes.Add((item, next));
            }
        }

        return changes;
    }

    // One due check of a watching follow-up: the NDRs until a successful check has covered the bounce window, then the conversation
    // while a reply watch runs. Bounced wins over replied; no reply by the watch's end is no_reply; without a watch the bounce window's
    // end is closed. (item, true) when a read failed.
    private async Task<(FollowUp Item, bool Failed)> WatchAsync(FollowUp item, IReadOnlyList<FollowUp> items, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (item.Checked is not { } checkedAt || checkedAt < item.Sent + BounceWindow)
        {
            var ndrs = await graph.NdrsSinceAsync(Iso(item.Sent), cancellationToken).ConfigureAwait(false);
            if (Failed(ndrs.Failure))
            {
                return (item, true);
            }

            if (ndrs.Value!.Any(n => BelongsTo(n, item, items)))
            {
                return (item with { State = FollowUpState.Bounced, Closed = now }, false);
            }
        }

        if (item.ReplyUntil is not { } until)
        {
            return (now >= item.Sent + BounceWindow ? item with { State = FollowUpState.Closed, Checked = now, Closed = now } : item with { Checked = now }, false);
        }

        if (item.ConversationId is { Length: > 0 } conversation)
        {
            var messages = await graph.ConversationAsync(conversation, cancellationToken).ConfigureAwait(false);
            if (Failed(messages.Failure))
            {
                return (item, true);
            }

            var recipients = item.Recipients;
            if (messages.Value!.Any(m => recipients.Contains(m.From) && Parse(m.Received) is { } received && received > item.Sent))
            {
                return (item with { State = FollowUpState.Replied, Checked = now, Closed = now }, false);
            }
        }

        return (now >= until ? item with { State = FollowUpState.NoReply, Checked = now, Closed = now } : item with { Checked = now }, false);
    }

    private FollowUp Located(FollowUp item, IReadOnlyList<SentCopy> copies, DateTimeOffset now)
    {
        var from = item.Sent - LocateLead;
        var to = item.Sent + LocateWindow;
        var recipients = item.Recipients;
        var matches = copies
            .Where(c => Parse(c.Sent) is { } sent && sent >= from && sent <= to
                && c.Subject.Trim() == item.Subject.Trim()
                && recipients.SetEquals(c.To.Concat(c.Cc)))
            .ToList();
        return matches.Count == 1
            ? item with { State = FollowUpState.Watching, ConversationId = matches[0].ConversationId, InternetMessageId = matches[0].InternetMessageId }
            : now >= to ? item with { State = FollowUpState.Unmatched, Closed = now } : item;
    }

    // Due when a check time (2, 5, 15, 30, 60 minutes, then every hour, the bounce window's end and the reply watch's end, up to the later
    // of the two ends) has passed since the last successful check.
    private bool CheckDue(FollowUp item, DateTimeOffset now)
    {
        var elapsed = now - item.Sent;
        var watch = item.ReplyUntil is { } until ? until - item.Sent : TimeSpan.Zero;
        var horizon = watch > BounceWindow ? watch : BounceWindow;
        var last = EarlyChecks
            .Append(TimeSpan.FromHours(Math.Floor(elapsed.TotalHours)))
            .Append(BounceWindow)
            .Append(watch)
            .Where(p => p >= EarlyChecks[0] && p <= elapsed && p <= horizon)
            .DefaultIfEmpty(TimeSpan.MinValue)
            .Max();
        return last != TimeSpan.MinValue && (item.Checked is not { } checkedAt || item.Sent + last > checkedAt);
    }

    // Received after the send, and in the mail's conversation, or else ending with its subject while naming no other mail of the window.
    private bool BelongsTo(NdrMessage ndr, FollowUp item, IReadOnlyList<FollowUp> items) =>
        Parse(ndr.Received) is { } received && received > item.Sent
        && ((ndr.ConversationId.Length > 0 && ndr.ConversationId == item.ConversationId)
            || (Names(ndr, item) && !items.Any(o => o.Number != item.Number && (o.Sent - item.Sent).Duration() <= BounceWindow && Names(ndr, o))));

    private bool Failed(GraphFailure? failure)
    {
        if (failure is null)
        {
            _graphFailing = false;
            return false;
        }

        if (!_graphFailing)
        {
            _graphFailing = true;
            LogGraphFailed(failure.Message);
        }

        return true;
    }

    // Each change is applied only when the stored follow-up is still as it was read (a cancel or a reply watch in between wins); the
    // untold ones are returned.
    private async Task<IReadOnlyList<FollowUp>?> ApplyAsync(List<(FollowUp Before, FollowUp After)> changes, CancellationToken cancellationToken)
    {
        using var held = await ReminderLock.AcquireAsync(_paths, _lockWait, cancellationToken).ConfigureAwait(false);
        if (held is null || FollowUpStore.Load(_paths) is not { } document)
        {
            return null;
        }

        var items = document.Items
            .Select(i => changes.FirstOrDefault(c => c.Before.Number == i.Number) is ({ } before, { } after)
                && before.State == i.State && before.Checked == i.Checked && before.ReplyUntil == i.ReplyUntil ? after : i)
            .ToList();
        if (changes.Count > 0)
        {
            FollowUpStore.Save(_paths, document with { Items = items });
        }

        return [.. items.Where(i => IsTold(i.State) && i.Told is null).OrderBy(i => i.Number)];
    }

    private async Task MarkToldAsync(IReadOnlyList<FollowUp> told, DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var held = await ReminderLock.AcquireAsync(_paths, _lockWait, cancellationToken).ConfigureAwait(false);
        if (held is null || FollowUpStore.Load(_paths) is not { } document)
        {
            return;
        }

        var numbers = told.Select(i => i.Number).ToHashSet();
        var items = document.Items
            .Select(i => numbers.Contains(i.Number) && IsTold(i.State) && i.Told is null ? i with { Told = now } : i)
            .ToList();
        FollowUpStore.Save(_paths, document with { Items = items });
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

    [LoggerMessage(Level = LogLevel.Error, Message = "follow-ups: {Problem}")]
    private partial void LogCheckSkipped(string problem);

    [LoggerMessage(Level = LogLevel.Error, Message = "follow-ups: Graph read failed, tried again at the next check: {Detail}")]
    private partial void LogGraphFailed(string detail);

    [LoggerMessage(Level = LogLevel.Error, Message = "follow-ups: notice refused, tried again in a minute: {Detail}")]
    private partial void LogNoticeRefused(string detail);
}
