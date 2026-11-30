namespace Zyggy.Core.Configuration;

/// <summary>
/// The <c>reminders</c> section of Central's <c>node.json</c> (spec 46 Configuration): whether Central's node runs the due check, and
/// the local time a day reminder is told at. The defaults apply when the section is absent, and always on a machine that is not Central.
/// </summary>
internal sealed record ReminderSettings
{
    /// <summary>Gets <c>reminders.enabled</c>: <see langword="true"/> turns on the node's due check; off when absent.</summary>
    public bool Enabled { get; init; }

    /// <summary>Gets <c>reminders.dayNotifyAt</c>: the local time (<c>ZYGGY_TIMEZONE</c>) a day reminder is told at; 08:00 when absent.</summary>
    public TimeOnly DayNotifyAt { get; init; } = new(8, 0);
}
