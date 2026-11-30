using Zyggy.Core.Reminders;

namespace Zyggy.Node;

/// <summary>
/// Spec 46 slice 6: Central's due check on the node service — one run at start (what came due while the node was down is told at once),
/// then one a minute. Registered only on Central with <c>reminders.enabled</c>. Without an owner channel (no M365 instance on Central)
/// there is no notice: the node logs once that notices are off and the brief still shows what is due.
/// </summary>
internal sealed partial class ReminderNoticeTimer(ReminderDueNotices? notices, TimeProvider clock, ILogger<ReminderNoticeTimer> logger) : BackgroundService
{
    /// <summary>The wait between two checks.</summary>
    internal static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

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
                await Task.Delay(Tick, clock, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // A normal stop.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "reminders: notices off, no M365 instance on this node (the brief still shows due reminders)")]
    private partial void LogNoticesOff();
}
