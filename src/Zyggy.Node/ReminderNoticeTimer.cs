using Zyggy.Core.Reminders;

namespace Zyggy.Node;

/// <summary>
/// Spec 46 slice 6: Central's due check on the node service — one run at start (what came due while the node was down becomes due at
/// once), then one a minute. Registered only on Central with <c>reminders.enabled</c>, with or without an M365 instance; nothing is sent
/// (spec 67 BR-17): a due reminder is shown by <c>zyggy remind list</c> and the brief. Slice 9: with <c>followups.enabled</c> and an M365
/// instance the same tick then runs the follow-up check, over a Graph reader opened on its first run; a reader that does not open is
/// logged once and tried again at the next tick.
/// </summary>
internal sealed partial class ReminderNoticeTimer(
    ReminderDueCheck check,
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
        try
        {
            while (true)
            {
                await check.RunAsync(stoppingToken).ConfigureAwait(false);
                if (FollowUps() is { } followUps)
                {
                    await followUps.RunAsync(stoppingToken).ConfigureAwait(false);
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

        (FollowUpBounceCheck? followUps, string? error) = openFollowUps();
        if (followUps is null && error != _openError)
        {
            LogFollowUpsOff(error);
        }

        _openError = error;
        return _followUps = followUps;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "follow-ups: check off, the Graph reader did not open (tried again each minute): {Error}")]
    private partial void LogFollowUpsOff(string? error);
}
