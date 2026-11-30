using Zyggy.Core.Reminders;

namespace Zyggy.Core.Brief;

/// <summary>
/// The follow-ups the brief lists (spec 46 Delivery to the owner): those told to the owner since the previous brief — <c>bounced</c>,
/// <c>no_reply</c> and <c>unmatched</c> — in id order, with the send time in the brief's zone.
/// </summary>
internal static class BriefFollowUps
{
    public static IReadOnlyList<FollowUpLine> ToldSince(IEnumerable<FollowUp> items, DateTimeOffset since, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(zone);
        return
        [
            .. items
                .Where(f => f.State is FollowUpState.Bounced or FollowUpState.NoReply or FollowUpState.Unmatched && f.Told is { } told && told >= since)
                .OrderBy(f => f.Number)
                .Select(f => new FollowUpLine(f.Id, f.State, f.ReplyDays, f.To.Concat(f.Cc).FirstOrDefault() ?? string.Empty, f.Subject, TimeZoneInfo.ConvertTime(f.Sent, zone).DateTime)),
        ];
    }
}
