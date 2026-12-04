using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Zyggy.Core.Reminders;

/// <summary>The follow-ups file's content: the next number and the items.</summary>
internal sealed record FollowUpDocument(int Next, IReadOnlyList<FollowUp> Items)
{
    public static FollowUpDocument Empty { get; } = new(1, []);
}

/// <summary>
/// <c>followups.json</c> (spec 46 Storage): <c>{schema:1, next, items:[…]}</c> beside <c>reminders.json</c>, under the same lock, written
/// whole through a temporary file and a rename. A missing file is the empty store; an unreadable one or a newer schema is never overwritten.
/// </summary>
internal static class FollowUpStore
{
    public const int Schema = 1;

    private static JsonWriterOptions Indented => new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The document, or <see langword="null"/> when the file is unreadable, invalid or of a newer schema.</summary>
    public static FollowUpDocument? Load(ReminderPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!File.Exists(paths.FollowUpsFile))
        {
            return FollowUpDocument.Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(paths.FollowUpsFile));
            return Parse(document.RootElement);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Writes the document whole.</summary>
    /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
    public static void Save(ReminderPaths paths, FollowUpDocument document)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(document);
        ReminderStore.WriteWhole(paths, paths.FollowUpsFile, ToJson(document));
    }

    /// <summary>The whole store as indented JSON.</summary>
    public static string ToJson(FollowUpDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Indented))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", Schema);
            writer.WriteNumber("next", document.Next);
            writer.WriteStartArray("items");
            foreach (var item in document.Items)
            {
                Write(writer, item);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>One follow-up as one line of JSON, the store's fields (<c>zyggy followup list --json</c>).</summary>
    public static string ToJsonLine(FollowUp item)
    {
        ArgumentNullException.ThrowIfNull(item);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            Write(writer, item);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void Write(Utf8JsonWriter writer, FollowUp item)
    {
        static void Optional(Utf8JsonWriter writer, string name, string? value)
        {
            if (value is not null)
            {
                writer.WriteString(name, value);
            }
        }

        writer.WriteStartObject();
        writer.WriteString("id", item.Id);
        writer.WriteString("session", item.Session);
        writer.WriteStartArray("to");
        foreach (var address in item.To)
        {
            writer.WriteStringValue(address);
        }

        writer.WriteEndArray();
        writer.WriteStartArray("cc");
        foreach (var address in item.Cc)
        {
            writer.WriteStringValue(address);
        }

        writer.WriteEndArray();
        Optional(writer, "recipient_name", item.RecipientName);
        writer.WriteString("subject", item.Subject);
        writer.WriteString("sent", ReminderWire.Instant(item.Sent));
        writer.WriteString("state", FollowUpWire.ToWire(item.State));
        Optional(writer, "conversation_id", item.ConversationId);
        Optional(writer, "internet_message_id", item.InternetMessageId);
        if (item.ReplyDays is { } days)
        {
            writer.WriteNumber("reply_days", days);
        }

        Optional(writer, "reply_until", item.ReplyUntil is { } u ? ReminderWire.Instant(u) : null);
        Optional(writer, "checked", item.Checked is { } c ? ReminderWire.Instant(c) : null);
        Optional(writer, "told", item.Told is { } t ? ReminderWire.Instant(t) : null);
        Optional(writer, "closed", item.Closed is { } d ? ReminderWire.Instant(d) : null);
        writer.WriteEndObject();
    }

    private static FollowUpDocument? Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var version) || version != Schema
            || !root.TryGetProperty("next", out var nextElement) || nextElement.ValueKind != JsonValueKind.Number || !nextElement.TryGetInt32(out var next) || next < 1
            || !root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var list = new List<FollowUp>();
        foreach (var element in items.EnumerateArray())
        {
            if (ParseItem(element) is not { } item || item.Number >= next)
            {
                return null;
            }

            list.Add(item);
        }

        return new FollowUpDocument(next, list);
    }

    private static FollowUp? ParseItem(JsonElement item)
    {
        string? Text(string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        DateTimeOffset? Time(string name) => ReminderWire.TryInstant(Text(name), out var at) ? at : null;

        if (item.ValueKind != JsonValueKind.Object
            || Text("id") is not { Length: > 1 } id || id[0] != 'F' || !int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1
            || Text("session") is not { } session
            || Addresses(item, "to") is not { } to
            || Addresses(item, "cc") is not { } cc
            || Text("subject") is not { } subject
            || !ReminderWire.TryInstant(Text("sent"), out var sent)
            || !FollowUpWire.TryState(Text("state"), out var state)
            || !TryReplyWatch(item, out var replyDays, out var replyUntil))
        {
            return null;
        }

        return new FollowUp(number, session, to, cc, subject, sent, state)
        {
            RecipientName = Text("recipient_name"),
            ConversationId = Text("conversation_id"),
            InternetMessageId = Text("internet_message_id"),
            ReplyDays = replyDays,
            ReplyUntil = replyUntil,
            Checked = Time("checked"),
            Told = Time("told"),
            Closed = Time("closed"),
        };
    }

    // The optional reply watch: absent, or reply_days a positive whole number and reply_until an instant; anything else is unreadable.
    private static bool TryReplyWatch(JsonElement item, out int? days, out DateTimeOffset? until)
    {
        days = null;
        until = null;
        if (item.TryGetProperty("reply_days", out var daysElement))
        {
            if (daysElement.ValueKind != JsonValueKind.Number || !daysElement.TryGetInt32(out var value) || value < 1)
            {
                return false;
            }

            days = value;
        }

        if (item.TryGetProperty("reply_until", out var untilElement))
        {
            if (untilElement.ValueKind != JsonValueKind.String || !ReminderWire.TryInstant(untilElement.GetString(), out var at))
            {
                return false;
            }

            until = at;
        }

        return true;
    }

    private static List<string>? Addresses(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var list = new List<string>();
        foreach (var address in value.EnumerateArray())
        {
            if (address.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            list.Add(address.GetString()!);
        }

        return list;
    }
}
