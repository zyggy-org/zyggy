using Zyggy.Core.Reminders;

namespace Zyggy.Node;

/// <summary>
/// Spec 46 slice 6: Central's due check on the node service — one run at start (what came due while the node was down is told at once),
/// then one a minute. Registered only on Central with <c>reminders.enabled</c>. Without an owner channel (no M365 instance on Central)
/// there is no notice: the node logs once that notices are off and the brief still shows what is due. Slice 9: with
/// <c>followups.enabled</c> the same tick then runs the follow-up check, over a Graph reader opened on its first run; a reader that does
/// not open is logged once and tried again at the next tick.
/// </summary>
internal sealed partial class ReminderNoticeTimer(
    ReminderDueNotices? notices,
    TimeProvider clock,
    ILogger<ReminderNoticeTimer> logger,
    Func<(FollowUpBounceCheck? Check, string? Error)>? openFollowUps = null) : BackgroundService
{
    /// <summary>The wait between two checks.</summary>
    internal static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    private FollowUpBounceCheck? _followUps;

    private string? _openError;

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (notices is null)
        {
            LogNoticesOff();
            return;
        }

        try
        {
            while (true)
            {
                await notices.RunAsync(stoppingToken).ConfigureAwait(false);
                if (FollowUps() is { } check)
                {
                    await check.RunAsync(stoppingToken).ConfigureAwait(false);
                }

                await Task.Delay(Tick, clock, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // A normal stop.
        }
    }

    private FollowUpBounceCheck? FollowUps()
    {
        if (_followUps is not null || openFollowUps is null)
        {
            return _followUps;
        }

        (FollowUpBounceCheck? check, string? error) = openFollowUps();
        if (check is null && error != _openError)
        {
            LogFollowUpsOff(error);
        }

        _openError = error;
        return _followUps = check;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "reminders: notices off, no M365 instance on this node (the brief still shows due reminders)")]
    private partial void LogNoticesOff();

    [LoggerMessage(Level = LogLevel.Error, Message = "follow-ups: check off, the Graph reader did not open (tried again each minute): {Error}")]
    private partial void LogFollowUpsOff(string? error);
}
