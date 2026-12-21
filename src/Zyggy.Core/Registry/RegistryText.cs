using System.Globalization;
using System.Text;

namespace Zyggy.Core.Registry;

/// <summary>
/// Cleans harvested text before it reaches a registry file (spec 14, Injection): control characters (Unicode category Cc) and the
/// line and paragraph separators removed, then cut to 150 UTF-16 units without splitting a surrogate pair.
/// </summary>
internal static class RegistryText
{
    private const char LineSeparator = (char)0x2028;
    private const char ParagraphSeparator = (char)0x2029;

    /// <summary>The kinds a needs file may name (spec 70 BR-11), in the order a grant checks them.</summary>
    internal static readonly IReadOnlyList<string> JobNeedKinds = ["build", "prove", "verify", "correct"];

    /// <summary>The most sample calls per kind of a needs file (spec 70 BR-11).</summary>
    internal const int MaxNeedsPerKind = 40;

    /// <summary>The longest sample call of a needs file (spec 70 BR-11).</summary>
    internal const int MaxNeedLength = 200;

    /// <summary>Whether <paramref name="call"/> is a sample call a needs file may hold: 1 to 200 printable characters on one line.</summary>
    internal static bool IsValidNeed(string? call) =>
        call is { Length: > 0 and <= MaxNeedLength }
        && !call.Any(c => c is LineSeparator or ParagraphSeparator || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Control);

    /// <summary>Whether a needs list is valid: known kinds only, each with at most 40 valid calls.</summary>
    internal static bool IsValidNeeds(IReadOnlyDictionary<string, IReadOnlyList<string>> needs) =>
        needs.All(pair => JobNeedKinds.Contains(pair.Key, StringComparer.Ordinal) && pair.Value.Count <= MaxNeedsPerKind && pair.Value.All(IsValidNeed));

    internal static string Clean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(Math.Min(text.Length, RegistryEntry.MaxDescriptionLength + 1));
        foreach (char c in text)
        {
            if (c is LineSeparator or ParagraphSeparator || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Control)
            {
                continue;
            }

            builder.Append(c);
            if (builder.Length > RegistryEntry.MaxDescriptionLength)
            {
                break;
            }
        }

        if (builder.Length <= RegistryEntry.MaxDescriptionLength)
        {
            return builder.ToString();
        }

        int cut = RegistryEntry.MaxDescriptionLength;
        if (char.IsHighSurrogate(builder[cut - 1]))
        {
            cut--;
        }

        return builder.ToString(0, cut);
    }
}
