using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Zyggy.Core.Models;

namespace Zyggy.Core.Jobs;

/// <summary>
/// The §6 report summary: the REPORT section of the result text (from the first heading line <c>REPORT</c>, any Markdown level, to
/// the end), else the whole result text, else the last assistant text, else <c>(no output)</c> — at most 2,000 UTF-16 code units,
/// never cut inside a surrogate pair. A cut report summary ends with the cut line of spec 62 §2 (<see cref="Cut"/>); a fetch or command
/// body is cut with a trailing <c>…</c> (<see cref="Truncate"/>).
/// </summary>
internal static partial class ReportSummary
{
    public const int MaxCharacters = 2000;

    public const string NoOutput = "(no output)";

    /// <summary>
    /// The whole REPORT text, uncut (spec 59 AC-3); <see cref="Cut"/> makes the summary from it (spec 62 §2) and attaches it when the
    /// summary was cut.
    /// </summary>
    public static string ExtractWhole(ModelRunResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.ResultText?.Replace("\r", "", StringComparison.Ordinal) is { Length: > 0 } text)
        {
            var heading = ReportHeading().Match(text);
            return heading.Success ? text[heading.Index..] : text;
        }

        return result.LastAssistantText is { Length: > 0 } last ? last : NoOutput;
    }

    /// <summary>
    /// Spec 62 §2 (AC-5): the report's summary from the whole REPORT text, and the attachment that carries the whole text when the summary
    /// is cut and the text fits in <paramref name="maxAttachmentBytes"/>. A cut summary is the first 2,000 UTF-16 code units (one fewer
    /// rather than split a surrogate pair), then one line of its own: <c>[cut: &lt;shown&gt; of &lt;total&gt; characters shown; …]</c> naming
    /// <c>report.md</c> and <c>zyggy report &lt;id&gt; --file</c>, or saying the rest was not kept when the text is above the cap.
    /// </summary>
    public static ReportText Cut(string whole, string id, int maxAttachmentBytes)
    {
        ArgumentNullException.ThrowIfNull(whole);
        if (whole.Length <= MaxCharacters)
        {
            return new ReportText(whole, null);
        }

        var shown = char.IsHighSurrogate(whole[MaxCharacters - 1]) ? MaxCharacters - 1 : MaxCharacters;
        var bytes = Encoding.UTF8.GetBytes(whole);
        var kept = bytes.Length <= maxAttachmentBytes;
        var rest = kept
            ? $"the whole text is attached as report.md — zyggy report {id} --file"
            : string.Create(CultureInfo.InvariantCulture, $"the rest was not kept (above {maxAttachmentBytes} bytes)");
        var head = whole[..shown];
        var line = string.Create(CultureInfo.InvariantCulture, $"[cut: {shown} of {whole.Length} characters shown; {rest}]");
        return new ReportText(head + (head.EndsWith('\n') ? string.Empty : "\n") + line, kept ? new Bus.ReportAttachment("report.md", bytes) : null);
    }

    public static string Truncate(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length <= MaxCharacters)
        {
            return text;
        }

        var keep = MaxCharacters - 1;
        if (char.IsHighSurrogate(text[keep - 1]))
        {
            keep--;
        }

        return string.Concat(text.AsSpan(0, keep), "…");
    }

    [GeneratedRegex(@"^(#+[ \t]*)?REPORT[ \t]*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex ReportHeading();
}

/// <summary>The report's summary and, when the summary was cut and the whole text could be kept, <c>report.md</c> (spec 62 §2).</summary>
/// <param name="Summary">The summary, ending with the cut line when cut.</param>
/// <param name="Attachment">The whole text as <c>report.md</c>, or <see langword="null"/>.</param>
internal sealed record ReportText(string Summary, Bus.ReportAttachment? Attachment);
