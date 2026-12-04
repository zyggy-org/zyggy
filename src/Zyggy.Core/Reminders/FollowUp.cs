namespace Zyggy.Core.Reminders;

/// <summary>A follow-up's state (spec 46, Follow-up states).</summary>
internal enum FollowUpState
{
    Locating,
    Watching,
    Bounced,
    Replied,
    NoReply,
    Closed,
    Unmatched,
    Cancelled,
}

/// <summary>
/// One watched mail (spec 46 Storage, <c>followups.json</c>): the recipients, the full subject and the send time the owner approved at
/// the send tool's permission prompt, never the body; the Sent Items copy's ids once located; when it was last checked, told and closed.
/// </summary>
internal sealed record FollowUp(
    int Number,
    string Session,
    IReadOnlyList<string> To,
    IReadOnlyList<string> Cc,
    string Subject,
    DateTimeOffset Sent,
    FollowUpState State)
{
    /// <summary>Gets the id, <c>F&lt;n&gt;</c>.</summary>
    public string Id => "F" + Number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets the first recipient's display name as the send named it, for the brief (which shows a name, never an address);
    /// <see langword="null"/> when the send named none.
    /// </summary>
    public string? RecipientName { get; init; }

    /// <summary>Gets the Sent Items copy's <c>conversationId</c>, once located.</summary>
    public string? ConversationId { get; init; }

    /// <summary>Gets the Sent Items copy's <c>internetMessageId</c>, once located.</summary>
    public string? InternetMessageId { get; init; }

    /// <summary>Gets the days of the owner's reply watch, counted from the send; <see langword="null"/> without one.</summary>
    public int? ReplyDays { get; init; }

    /// <summary>Gets the end of the reply watch: the send plus <see cref="ReplyDays"/> days.</summary>
    public DateTimeOffset? ReplyUntil { get; init; }

    /// <summary>Gets the time of the last successful check.</summary>
    public DateTimeOffset? Checked { get; init; }

    /// <summary>Gets the time the owner was told of this follow-up's end state.</summary>
    public DateTimeOffset? Told { get; init; }

    /// <summary>Gets the time the follow-up reached an end state.</summary>
    public DateTimeOffset? Closed { get; init; }

    /// <summary>Gets the recipient set (to ∪ cc), lower-cased.</summary>
    public IReadOnlySet<string> Recipients => To.Concat(Cc).ToHashSet(StringComparer.Ordinal);

    /// <summary>Gets whether the follow-up is still followed: <c>locating</c> or <c>watching</c>.</summary>
    public bool IsActive => State is FollowUpState.Locating or FollowUpState.Watching;
}

/// <summary>The store's strings for follow-up states (spec 46 Storage).</summary>
internal static class FollowUpWire
{
    public static string ToWire(FollowUpState state) => state switch
    {
        FollowUpState.Locating => "locating",
        FollowUpState.Watching => "watching",
        FollowUpState.Bounced => "bounced",
        FollowUpState.Replied => "replied",
        FollowUpState.NoReply => "no_reply",
        FollowUpState.Closed => "closed",
        FollowUpState.Unmatched => "unmatched",
        _ => "cancelled",
    };

    public static bool TryState(string? text, out FollowUpState state)
    {
        (var known, state) = text switch
        {
            "locating" => (true, FollowUpState.Locating),
            "watching" => (true, FollowUpState.Watching),
            "bounced" => (true, FollowUpState.Bounced),
            "replied" => (true, FollowUpState.Replied),
            "no_reply" => (true, FollowUpState.NoReply),
            "closed" => (true, FollowUpState.Closed),
            "unmatched" => (true, FollowUpState.Unmatched),
            "cancelled" => (true, FollowUpState.Cancelled),
            _ => (false, FollowUpState.Locating),
        };
        return known;
    }
}
