namespace Zyggy.Core.Envelope;

/// <summary>
/// The fields of a <c>progress</c> envelope (deliverable 65, BR-1): what the node that runs a model job observed of it, without trusting any
/// model text. Numbers are written in invariant culture and times in UTC. <see cref="Tool"/> and <see cref="ToolSince"/> come together or
/// not at all; <see cref="LinesWithheld"/> is written only when it has a value.
/// </summary>
/// <param name="Seq">The <c>seq</c>: 1 for the job's first record, one more for each later one.</param>
/// <param name="Started">The <c>started</c> timestamp: when the run started.</param>
/// <param name="ElapsedMinutes">The <c>elapsed_minutes</c>: the awake minutes the run has used, 0 or more.</param>
/// <param name="LimitMinutes">The <c>limit_minutes</c>: the awake minutes the run may use, 1 or more.</param>
/// <param name="Turns">The <c>turns</c>: the estimated turns so far (<c>user</c> events seen + 1), 0 or more.</param>
/// <param name="MaxTurns">The <c>max_turns</c>: the run's <c>--max-turns</c>, 1 or more.</param>
/// <param name="LastActivity">The <c>last_activity</c> timestamp: when the run's last stream line arrived.</param>
/// <param name="Blocked">The <c>blocked</c> count: the run's tool calls the job hook refused so far, 0 or more.</param>
/// <param name="DecidedTotal">The <c>decided_total</c>: every decided line kept so far, 0 or more.</param>
/// <param name="Tool">The <c>tool</c> in flight: its name when it matches <c>[A-Za-z0-9_]{1,64}</c>, otherwise <c>other</c>.</param>
/// <param name="ToolSince">The <c>tool_since</c> timestamp: since when <see cref="Tool"/> is in flight.</param>
/// <param name="LinesWithheld">The <c>lines_withheld</c>: the job's lines that were not published, when any.</param>
public sealed record ProgressFields(
    int Seq,
    DateTimeOffset Started,
    int ElapsedMinutes,
    int LimitMinutes,
    int Turns,
    int MaxTurns,
    DateTimeOffset LastActivity,
    int Blocked,
    int DecidedTotal = 0,
    string? Tool = null,
    DateTimeOffset? ToolSince = null,
    int? LinesWithheld = null)
{
    /// <summary>Gets the <c>commits</c> (spec 67 BR-4): the commits on a worktree job's branch since its start point; written only when known.</summary>
    public int? Commits { get; init; }

    /// <summary>Gets the <c>files_touched</c> (spec 67 BR-4): files committed, changed or new since the start point, ignored ones left out; written only when known.</summary>
    public int? FilesTouched { get; init; }

    /// <summary>Gets the <c>tests_passed</c> (spec 67 BR-4): from the job's newest kept <c>ZYGGY-TESTS:</c> line; with <see cref="TestsFailed"/> or neither.</summary>
    public int? TestsPassed { get; init; }

    /// <summary>Gets the <c>tests_failed</c> (spec 67 BR-4): from the job's newest kept <c>ZYGGY-TESTS:</c> line; with <see cref="TestsPassed"/> or neither.</summary>
    public int? TestsFailed { get; init; }
}

/// <summary>The shape rules of a <c>progress</c> record (deliverable 65, BR-1 and BR-4), shared by the parser and the node that writes one.</summary>
internal static class ProgressRules
{
    /// <summary>The name a tool in flight is published as when its own name breaks <see cref="IsToolName"/>.</summary>
    public const string OtherTool = "other";

    /// <summary>BR-4: the most lines a record's body holds.</summary>
    public const int BodyLinesMax = 25;

    /// <summary>BR-4: the most characters of one body line.</summary>
    public const int BodyLineMax = 260;

    private const int ToolNameMax = 64;

    /// <summary>Whether <paramref name="name"/> is 1–64 characters of <c>[A-Za-z0-9_]</c>.</summary>
    public static bool IsToolName(string? name) =>
        name is { Length: > 0 and <= ToolNameMax } && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>The name a tool in flight is published as: its own when it is a tool name, otherwise <see cref="OtherTool"/>.</summary>
    public static string PublishedTool(string? name) => IsToolName(name) ? name! : OtherTool;

    /// <summary>
    /// Deliverable 65 slice 3: the job's lines of a record's body, oldest first, each as its kind (<c>step</c> or <c>decided</c>), its
    /// <c>HH:mmZ</c> time and its text flattened again for printing (one line, a <c>"</c> as <c>'</c>), so the quotes a verb prints around it
    /// cannot be closed from inside. A line of another shape is left out. Data only: nothing acts on a line.
    /// </summary>
    /// <param name="body">The record's body.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<(string Kind, string Time, string Text)> Lines(string body)
    {
        var lines = new List<(string, string, string)>();
        foreach (string line in body.Split('\n'))
        {
            string[] parts = line.Split(' ', 3);
            if (parts.Length == 3 && (parts[0] is "step" or "decided") && IsTime(parts[1]) && Jobs.ProgressLines.Flatten(parts[2]) is { Length: > 0 } text)
            {
                lines.Add((parts[0], parts[1], text));
            }
        }

        return lines;
    }

    private static bool IsTime(string text) =>
        text.Length == 6 && char.IsAsciiDigit(text[0]) && char.IsAsciiDigit(text[1]) && text[2] == ':' && char.IsAsciiDigit(text[3]) && char.IsAsciiDigit(text[4]) && text[5] == 'Z';

    /// <summary>Whether <paramref name="body"/> is empty or at most 25 lines of at most 260 characters, each ended by a line break.</summary>
    public static bool IsBody(string body)
    {
        if (body.Length == 0)
        {
            return true;
        }

        if (!body.EndsWith('\n'))
        {
            return false;
        }

        string[] lines = body[..^1].Split('\n');
        return lines.Length <= BodyLinesMax && lines.All(l => l.Length <= BodyLineMax && !l.Contains('\r', StringComparison.Ordinal));
    }
}
