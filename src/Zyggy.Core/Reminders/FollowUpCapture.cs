using System.Text.Json;
using System.Text.RegularExpressions;

using Zyggy.Core.Configuration;
using Zyggy.Core.M365.Guard;

namespace Zyggy.Core.Reminders;

/// <summary>
/// The bounce watch <c>zyggy m365 log</c> adds after a send (spec 46 Mail follow-ups, Q2): when Central's <c>node.json</c> sets
/// <c>followups.enabled</c> and the action-log row is an <c>ok</c> <c>send-shared-mailbox-mail</c>, one <c>locating</c> follow-up with the
/// to and cc addresses (lower-cased, separately), the full subject (≤ 255 code points, control characters flattened), the row's time and
/// the hook's <c>session_id</c> — from the hook's <c>tool_input</c>, never from the row, and never the body.
/// </summary>
internal static partial class FollowUpCapture
{
    private const string SendTool = "send-shared-mailbox-mail";

    private const int SubjectCodePoints = 255;

    /// <summary>Adds the follow-up; the problem when it could not be recorded, else <see langword="null"/> (also when none is due).</summary>
    public static async Task<string?> AddAsync(
        JsonElement hook, string row, DateTimeOffset now, IReadOnlyDictionary<string, string?> environment, TimeSpan lockWait, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(environment);
        if (!IsOkSend(row) || !Enabled(environment))
        {
            return null;
        }

        var paths = new ReminderPaths(environment);
        try
        {
            using var held = await ReminderLock.AcquireAsync(paths, lockWait, cancellationToken).ConfigureAwait(false);
            if (held is null)
            {
                return "store locked by another writer: " + paths.LockFile;
            }

            if (FollowUpStore.Load(paths) is not { } document)
            {
                return "store unreadable: " + paths.FollowUpsFile;
            }

            var item = FromHook(hook, document.Next, now);
            FollowUpStore.Save(paths, new FollowUpDocument(document.Next + 1, [.. document.Items, item]));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }
    }

    private static bool IsOkSend(string row)
    {
        using var document = JsonDocument.Parse(row);
        var root = document.RootElement;
        return root.GetProperty("tool").GetString() == SendTool && root.GetProperty("status").GetString() == "ok";
    }

    // Central's node.json: followups.enabled; a missing or refused file, or another machine, means off.
    private static bool Enabled(IReadOnlyDictionary<string, string?> environment)
    {
        var read = NodeConfigurationReader.Read(NodeConfigurationReader.ResolvePath(null, environment));
        return read.IsOk && read.Configuration!.FollowUps.Enabled;
    }

    private static FollowUp FromHook(JsonElement hook, int number, DateTimeOffset now)
    {
        var input = hook.TryGetProperty("tool_input", out var i) ? i : default;
        var body = JsonView.Of(input)?.Get("body");
        var message = JsonView.Of(JsonView.Of(body)?.CiGet("message"));
        var session = hook.TryGetProperty("session_id", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString()! : string.Empty;
        var subject = message?.CiGet("subject") is { ValueKind: JsonValueKind.String } text ? text.GetString()! : string.Empty;
        var flat = Controls().Replace(subject, " ");
        return new FollowUp(
            number,
            session,
            Addresses(message?.CiGet("torecipients")),
            Addresses(message?.CiGet("ccrecipients")),
            string.Concat(flat.EnumerateRunes().Take(SubjectCodePoints).Select(r => r.ToString())),
            now,
            FollowUpState.Locating);
    }

    private static List<string> Addresses(JsonElement? recipients) =>
        recipients is { ValueKind: JsonValueKind.Array } list
            ? [.. list.EnumerateArray()
                .Select(r => JsonView.Of(JsonView.Of(r)?.Get("emailAddress"))?.Get("address"))
                .Where(a => a is { ValueKind: JsonValueKind.String })
                .Select(a => Controls().Replace(a!.Value.GetString()!, " ").ToLowerInvariant())]
            : [];

    [GeneratedRegex("[\\u0000-\\u001f\\u007f-\\u009f]", RegexOptions.CultureInvariant)]
    private static partial Regex Controls();
}
