using System.Globalization;
using System.Text;

namespace Zyggy.Core.Jobs;

/// <summary>
/// The job's own account of a running model job (deliverable 65 slice 3): its <c>ZYGGY-STEP:</c> and <c>ZYGGY-DECIDED:</c> lines, read from
/// the text blocks of its assistant events only. A marker counts only at the very start of a line. A line is flattened (control and line
/// separator characters become blanks, runs of blanks one, a <c>"</c> becomes <c>'</c>), checked against the secret patterns as a whole,
/// then cut (step 160, decided 240 characters). A line that matches a secret, line 201 and later, and every line of a mail job are not
/// kept and count as withheld. The body holds the newest 5 step and the newest 20 decided lines, in the order they were written.
/// Nothing here acts on what a line says: the lines are data.
/// </summary>
/// <param name="isSecret">Whether a text matches a secret pattern.</param>
/// <param name="mailJob">Whether the run is a mail job: then no line is kept.</param>
internal sealed class ProgressLines(Func<string, bool> isSecret, bool mailJob)
{
    /// <summary>The longest step line kept, in characters.</summary>
    public const int StepMax = 160;

    /// <summary>The longest decided line kept, in characters.</summary>
    public const int DecidedMax = 240;

    /// <summary>The most marker lines read per job; later ones count as withheld.</summary>
    public const int ReadMax = 200;

    /// <summary>The newest step lines the body holds.</summary>
    public const int StepsKept = 5;

    /// <summary>The newest decided lines the body holds.</summary>
    public const int DecidedKept = 20;

    private const string StepMarker = "ZYGGY-STEP:";
    private const string DecidedMarker = "ZYGGY-DECIDED:";

    private const string TestsMarker = "ZYGGY-TESTS:";

    private readonly Queue<(long Order, string Line)> _steps = new();
    private readonly Queue<(long Order, string Line)> _decided = new();
    private long _order;
    private int _read;

    /// <summary>Gets every decided line kept so far.</summary>
    public int DecidedTotal { get; private set; }

    /// <summary>Gets the marker lines not kept: a secret, over the count, or a mail job's.</summary>
    public int Withheld { get; private set; }

    /// <summary>Gets the numbers of the newest kept <c>ZYGGY-TESTS:</c> line (spec 67 BR-4), or <see langword="null"/> for none.</summary>
    public (int Passed, int Failed)? Tests { get; private set; }

    /// <summary>Gets the record's body: the kept lines, <c>step|decided &lt;HH:mm&gt;Z &lt;text&gt;</c>, each ended by a line break; empty for none.</summary>
    public string Body
    {
        get
        {
            var sb = new StringBuilder();
            foreach ((_, string line) in _steps.Concat(_decided).OrderBy(l => l.Order))
            {
                sb.Append(line).Append('\n');
            }

            return sb.ToString();
        }
    }

    /// <summary>Reads one text block of an assistant event, written at <paramref name="at"/>.</summary>
    /// <param name="text">The text block.</param>
    /// <param name="at">When it was read.</param>
    public void Accept(string text, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (string raw in text.Split('\n'))
        {
            if (raw.StartsWith(TestsMarker, StringComparison.Ordinal))
            {
                AcceptTests(raw[TestsMarker.Length..]);
                continue;
            }

            (string Label, int Max, Queue<(long, string)> Kept, int Keep)? kind =
                raw.StartsWith(StepMarker, StringComparison.Ordinal) ? ("step", StepMax, _steps, StepsKept)
                : raw.StartsWith(DecidedMarker, StringComparison.Ordinal) ? ("decided", DecidedMax, _decided, DecidedKept)
                : null;
            if (kind is not { } k)
            {
                continue;
            }

            string content = raw[(k.Label == "step" ? StepMarker.Length : DecidedMarker.Length)..];
            string flat = Flatten(content);
            if (flat.Length == 0)
            {
                continue;
            }

            if (++_read > ReadMax || mailJob || isSecret(content) || isSecret(flat))
            {
                Withheld++;
                continue;
            }

            string cut = flat.Length > k.Max ? flat[..k.Max].TrimEnd() : flat;
            k.Kept.Enqueue((_order++, k.Label + " " + at.ToUniversalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + "Z " + cut));
            if (k.Kept.Count > k.Keep)
            {
                k.Kept.Dequeue();
            }

            if (k.Label == "decided")
            {
                DecidedTotal++;
            }
        }
    }

    // Spec 67 BR-4: `<n> passed, <n> failed, <what ran>`, read, bounded, screened and withheld like a step line; only the two numbers are
    // kept, never the text. A line that does not parse gives nothing and counts as withheld only when it held a secret.
    private void AcceptTests(string content)
    {
        string flat = Flatten(content);
        if (flat.Length == 0)
        {
            return;
        }

        bool secret = isSecret(content) || isSecret(flat);
        (int, int)? numbers = ParseTests(flat);
        if (numbers is null && !secret)
        {
            return;
        }

        if (++_read > ReadMax || mailJob || secret)
        {
            Withheld++;
            return;
        }

        Tests = numbers;
    }

    private static (int, int)? ParseTests(string flat)
    {
        string[] parts = flat.Split(',', 3, StringSplitOptions.TrimEntries);
        return parts.Length >= 2 && Count(parts[0], "passed") is { } passed && Count(parts[1], "failed") is { } failed ? (passed, failed) : null;
    }

    private static int? Count(string part, string word)
    {
        string[] words = part.Split(' ');
        return words.Length == 2 && words[1] == word && words[0].Length is > 0 and <= 9 && words[0].All(char.IsAsciiDigit)
            ? int.Parse(words[0], NumberStyles.None, CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>
    /// One line of blanks: control, line separator and bidirectional control characters (embeddings, overrides, isolates and marks, which
    /// could reorder what a terminal shows) become blanks, runs of blanks one, a <c>"</c> a <c>'</c>; trimmed.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The flat text.</returns>
    internal static string Flatten(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            char next = char.IsControl(c) || char.IsWhiteSpace(c) || IsBidiControl(c) ? ' ' : c == '"' ? '\'' : c;
            if (next != ' ' || (sb.Length > 0 && sb[^1] != ' '))
            {
                sb.Append(next);
            }
        }

        return sb.ToString().TrimEnd();
    }

    // The Unicode bidirectional formatting characters: ALM, LRM, RLM, LRE..RLO, LRI..PDI.
    private static bool IsBidiControl(char c) => c is '؜' or '‎' or '‏' or (>= '‪' and <= '‮') or (>= '⁦' and <= '⁩');
}
