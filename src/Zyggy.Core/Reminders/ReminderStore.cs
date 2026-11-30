using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Zyggy.Core.Reminders;

/// <summary>The reminders file's content: the next number and the items.</summary>
internal sealed record ReminderDocument(int Next, IReadOnlyList<Reminder> Items)
{
    public static ReminderDocument Empty { get; } = new(1, []);
}

/// <summary>
/// <c>reminders.json</c> (spec 46 Storage): <c>{schema:1, next, items:[…]}</c>, written whole through a temporary file and a rename,
/// 0600 in a 0700 directory on Linux. A missing file is the empty store; an unreadable one or a newer schema is never overwritten.
/// </summary>
internal static class ReminderStore
{
    public const int Schema = 1;

    private static readonly JsonWriterOptions Indented = new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly JsonWriterOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The document, or <see langword="null"/> when the file is unreadable, invalid or of a newer schema.</summary>
    public static ReminderDocument? Load(ReminderPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!File.Exists(paths.RemindersFile))
        {
            return ReminderDocument.Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(paths.RemindersFile));
            return Parse(document.RootElement);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Writes the document whole: a temporary file in the same directory, then a rename over the store.</summary>
    /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
    public static void Save(ReminderPaths paths, ReminderDocument document)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(document);
        WriteWhole(paths, paths.RemindersFile, ToJson(document));
    }

    /// <summary>Writes <paramref name="content"/> to <paramref name="file"/> in the store's directory, whole: a temporary file, then a rename.</summary>
    /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
    public static void WriteWhole(ReminderPaths paths, string file, string content)
    {
        ArgumentNullException.ThrowIfNull(paths);
        EnsureDirectory(paths);
        var temp = file + ".zyggy-tmp-" + Ulid.NewUlid();
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(temp, options))
            {
                stream.Write(Encoding.UTF8.GetBytes(content));
            }

            File.Move(temp, file, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    /// <summary>The store's directory, created 0700 on Linux.</summary>
    public static void EnsureDirectory(ReminderPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(paths.StateDirectory);
            return;
        }

        const UnixFileMode Directory0700 = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(paths.StateDirectory, Directory0700);
        File.SetUnixFileMode(paths.StateDirectory, Directory0700);
    }

    /// <summary>The whole store as indented JSON.</summary>
    public static string ToJson(ReminderDocument document)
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

    /// <summary>One reminder as one compact JSON object (<c>list --json</c>).</summary>
    public static string ToJsonLine(Reminder item)
    {
        ArgumentNullException.ThrowIfNull(item);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Compact))
        {
            Write(writer, item);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void Write(Utf8JsonWriter writer, Reminder item)
    {
        writer.WriteStartObject();
        writer.WriteString("id", item.Id);
        writer.WriteString("text", item.Text);
        if (item.Ref is not null)
        {
            writer.WriteString("ref", item.Ref);
        }

        writer.WriteString("due_utc", ReminderWire.Instant(item.DueUtc));
        writer.WriteString("due_local", item.DueLocal);
        writer.WriteString("kind", ReminderWire.ToWire(item.Kind));
        writer.WriteString("state", ReminderWire.ToWire(item.State));
        writer.WriteString("created", ReminderWire.Instant(item.Created));
        writer.WriteString("changed", ReminderWire.Instant(item.Changed));
        if (item.Notified is { } notified)
        {
            writer.WriteString("notified", ReminderWire.Instant(notified));
        }

        if (item.Closed is { } closed)
        {
            writer.WriteString("closed", ReminderWire.Instant(closed));
        }

        writer.WriteEndObject();
    }

    private static ReminderDocument? Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var version) || version != Schema
            || !root.TryGetProperty("next", out var nextElement) || nextElement.ValueKind != JsonValueKind.Number || !nextElement.TryGetInt32(out var next) || next < 1
            || !root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var list = new List<Reminder>();
        foreach (var element in items.EnumerateArray())
        {
            if (ParseItem(element) is not { } item || item.Number >= next)
            {
                return null;
            }

            list.Add(item);
        }

        return new ReminderDocument(next, list);
    }

    private static Reminder? ParseItem(JsonElement item)
    {
        string? Text(string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        if (item.ValueKind != JsonValueKind.Object
            || Text("id") is not { Length: > 1 } id || id[0] != 'R' || !int.TryParse(id.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) || number < 1
            || Text("text") is not { } text
            || !ReminderWire.TryInstant(Text("due_utc"), out var dueUtc)
            || Text("due_local") is not { } dueLocal
            || !ReminderWire.TryKind(Text("kind"), out var kind)
            || !ReminderWire.TryState(Text("state"), out var state)
            || !ReminderWire.TryInstant(Text("created"), out var created)
            || !ReminderWire.TryInstant(Text("changed"), out var changed))
        {
            return null;
        }

        DateTimeOffset? notified = ReminderWire.TryInstant(Text("notified"), out var n) ? n : null;
        DateTimeOffset? closed = ReminderWire.TryInstant(Text("closed"), out var c) ? c : null;
        return new Reminder(number, text, Text("ref"), dueUtc, dueLocal, kind, state, created, changed, notified, closed);
    }
}
