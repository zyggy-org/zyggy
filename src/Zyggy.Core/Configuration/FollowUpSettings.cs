namespace Zyggy.Core.Configuration;

/// <summary>
/// The <c>followups</c> section of Central's <c>node.json</c> (spec 46 Configuration): whether <c>zyggy m365 log</c> adds a bounce watch
/// after an ok send and Central's node checks it, and the windows of that check. The defaults apply when the section is absent, and
/// always on a machine that is not Central.
/// </summary>
internal sealed record FollowUpSettings
{
    /// <summary>Gets <c>followups.enabled</c>: off when absent.</summary>
    public bool Enabled { get; init; }

    /// <summary>Gets <c>followups.locateWindowMinutes</c> (1–60, default 10): how long after the send the Sent Items copy is looked for.</summary>
    public int LocateWindowMinutes { get; init; } = 10;

    /// <summary>Gets <c>followups.bounceWindowHours</c> (1–168, default 48): how long after the send the Inbox is checked for an NDR.</summary>
    public int BounceWindowHours { get; init; } = 48;

    /// <summary>Gets <c>followups.maxReplyDays</c> (1–365, default 60): the longest reply watch.</summary>
    public int MaxReplyDays { get; init; } = 60;
}
