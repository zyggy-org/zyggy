using System.Globalization;

namespace Zyggy.Core.Reminders;

/// <summary>A reminder's kind (spec 46 Behavior): due at the start of a local day, or at a local time.</summary>
internal enum ReminderKind
{
    Day,
    Time,
}

/// <summary>A reminder's state (spec 46 Reminder states).</summary>
internal enum ReminderState
{
    Open,
    Due,
    Notified,
    Done,
    Cancelled,
}

/// <summary>
/// One stored reminder (spec 46 Storage): <c>R&lt;number&gt;</c>, the owner's text and optional reference, the due as a UTC instant
/// with the local text the owner saw, its kind and state, and its times.
/// </summary>
internal sealed record Reminder(
    int Number,
    string Text,
    string? Ref,
    DateTimeOffset DueUtc,
    string DueLocal,
    ReminderKind Kind,
    ReminderState State,
    DateTimeOffset Created,
    DateTimeOffset Changed,
    DateTimeOffset? Notified,
    DateTimeOffset? Closed)
{
    public string Id => "R" + Number.ToString(CultureInfo.InvariantCulture);

    public bool IsClosed => State is ReminderState.Done or ReminderState.Cancelled;

    /// <summary>The local day the reminder is due on, from <see cref="DueLocal"/> (its date part for a timed reminder).</summary>
    public DateOnly LocalDay => DateOnly.ParseExact(DueLocal[..10], ReminderWire.DayFormat, CultureInfo.InvariantCulture);

    /// <summary>The due as the owner reads it: <c>Mon 14 Dec 2026</c>, or <c>Mon 14 Dec 2026 14:00</c> for a timed reminder.</summary>
    public string DueDisplay => Kind == ReminderKind.Day
        ? DateOnly.ParseExact(DueLocal, ReminderWire.DayFormat, CultureInfo.InvariantCulture).ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture)
        : DateTime.ParseExact(DueLocal, ReminderWire.TimeFormat, CultureInfo.InvariantCulture).ToString("ddd d MMM yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary><c>R&lt;n&gt; due &lt;weekday&gt; &lt;local due&gt; (&lt;day|time&gt;)</c>, the line <c>add</c> prints.</summary>
    public string DueLine => $"{Id} due {DueDisplay} ({ReminderWire.ToWire(Kind)})";

    /// <summary>
    /// The line <c>list</c> and <c>change</c> print: the due line, the state and the text, then the reference. A reminder an older node
    /// stored as <c>notified</c> reads <c>due</c> (spec 67 BR-17); the store and <c>--json</c> keep the stored word.
    /// </summary>
    public string ListLine => $"{DueLine} {ReminderWire.ToWire(State == ReminderState.Notified ? ReminderState.Due : State)}: {Text}" + (Ref is null ? string.Empty : $" (ref: {Ref})");
}

/// <summary>The store's strings for kinds, states and times (spec 46 Storage).</summary>
internal static class ReminderWire
{
    public const string DayFormat = "yyyy-MM-dd";

    public const string TimeFormat = "yyyy-MM-dd'T'HH:mm";

    public const string InstantFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    public static string ToWire(ReminderKind kind) => kind == ReminderKind.Day ? "day" : "time";

    public static string ToWire(ReminderState state) => state switch
    {
        ReminderState.Open => "open",
        ReminderState.Due => "due",
        ReminderState.Notified => "notified",
        ReminderState.Done => "done",
        _ => "cancelled",
    };

    public static bool TryKind(string? text, out ReminderKind kind)
    {
        kind = text == "time" ? ReminderKind.Time : ReminderKind.Day;
        return text is "day" or "time";
    }

    public static bool TryState(string? text, out ReminderState state)
    {
        (var known, state) = text switch
        {
            "open" => (true, ReminderState.Open),
            "due" => (true, ReminderState.Due),
            "notified" => (true, ReminderState.Notified),
            "done" => (true, ReminderState.Done),
            "cancelled" => (true, ReminderState.Cancelled),
            _ => (false, ReminderState.Open),
        };
        return known;
    }

    public static string Instant(DateTimeOffset at) => at.UtcDateTime.ToString(InstantFormat, CultureInfo.InvariantCulture);

    public static bool TryInstant(string? text, out DateTimeOffset at) =>
        DateTimeOffset.TryParseExact(text, InstantFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out at);
}
