using System.Globalization;

namespace Zyggy.Core.Reminders;

/// <summary>A resolved due: the UTC instant, the local text the owner gave, and the kind.</summary>
internal sealed record ResolvedDue(DateTimeOffset Utc, string Local, ReminderKind Kind);

/// <summary>
/// The due rules of spec 46 Behavior: <c>YYYY-MM-DD</c> is a day reminder due at the start of that local day, <c>YYYY-MM-DDTHH:MM</c>
/// a timed one due at that local time; a local time that does not exist or exists twice on a daylight-saving change is refused;
/// a time in the past or a day before today is refused unless <c>--overdue-ok</c>, which makes it due now. A day reminder for today
/// is accepted at any hour.
/// </summary>
internal static class ReminderDue
{
    public const string FormatError = "--due must be YYYY-MM-DD or YYYY-MM-DDTHH:MM";

    public static (ResolvedDue? Due, string? Error) Resolve(string text, bool overdueOk, TimeZoneInfo zone, string zoneId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(zone);
        ResolvedDue due;
        bool past;
        if (DateOnly.TryParseExact(text, ReminderWire.DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            var midnight = day.ToDateTime(TimeOnly.MinValue);
            due = new ResolvedDue(new DateTimeOffset(midnight, zone.GetUtcOffset(midnight)).ToUniversalTime(), text, ReminderKind.Day);
            past = day < DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        }
        else if (DateTime.TryParseExact(text, ReminderWire.TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            if (zone.IsInvalidTime(local))
            {
                return (null, $"--due {text} does not exist in {zoneId} (daylight-saving change)");
            }

            if (zone.IsAmbiguousTime(local))
            {
                return (null, $"--due {text} exists twice in {zoneId} (daylight-saving change)");
            }

            due = new ResolvedDue(new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime(), text, ReminderKind.Time);
            past = due.Utc < now;
        }
        else
        {
            return (null, FormatError);
        }

        if (!past)
        {
            return (due, null);
        }

        return overdueOk
            ? (due with { Utc = now.ToUniversalTime() }, null)
            : (null, $"--due {text} is in the past (add --overdue-ok if it is already late)");
    }
}
