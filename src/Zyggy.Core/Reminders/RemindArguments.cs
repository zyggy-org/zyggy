using System.Globalization;
using System.Text;

using Zyggy.Core.Memory;

namespace Zyggy.Core.Reminders;

/// <summary>The parsed options of one <c>zyggy remind</c> sub-verb.</summary>
internal sealed record RemindOptions(
    int? Number,
    string? Due,
    string? Text,
    string? Ref,
    bool OverdueOk,
    bool All,
    bool Json);

/// <summary>
/// The argument rules of <c>zyggy remind</c> (spec 46 CLI): per sub-verb its options, an <c>R&lt;n&gt;</c> id first for <c>change</c>,
/// <c>done</c> and <c>cancel</c>; texts with control characters flattened, <c>--text</c> at most 200 characters, <c>--ref</c> at most 120.
/// </summary>
internal static class RemindArguments
{
    public const int MaxText = 200;

    public const int MaxRef = 120;

    public static bool IsVerb(string verb) => verb is "add" or "change" or "done" or "cancel" or "list";

    public static (RemindOptions? Options, string? Error) Parse(string verb, IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var (values, flags, needsId) = Shape(verb);
        var start = 0;
        int? number = null;
        if (needsId)
        {
            if (args.Count == 0)
            {
                return Fail($"{verb} needs a reminder id");
            }

            if (!TryNumber(args[0], out var parsed))
            {
                return Fail($"'{args[0]}' is not a reminder id (R<n>)");
            }

            number = parsed;
            start = 1;
        }

        var given = new Dictionary<string, string>(StringComparer.Ordinal);
        var set = new HashSet<string>(StringComparer.Ordinal);
        for (var i = start; i < args.Count; i++)
        {
            var arg = args[i];
            if (values.Contains(arg, StringComparer.Ordinal))
            {
                if (i + 1 >= args.Count)
                {
                    return Fail($"{arg} needs a value");
                }

                given[arg] = args[++i];
            }
            else if (flags.Contains(arg, StringComparer.Ordinal))
            {
                set.Add(arg);
            }
            else
            {
                return Fail($"unexpected argument '{arg}'");
            }
        }

        string? text = null;
        if (given.TryGetValue("--text", out var rawText))
        {
            text = Flatten(rawText);
            if (text.Length == 0)
            {
                return Fail("empty --text");
            }

            if (TextCollapse.CharCount(text) > MaxText)
            {
                return Fail($"--text longer than {MaxText} characters");
            }
        }

        string? reference = null;
        if (given.TryGetValue("--ref", out var rawRef))
        {
            reference = Flatten(rawRef);
            if (TextCollapse.CharCount(reference) > MaxRef)
            {
                return Fail($"--ref longer than {MaxRef} characters");
            }
        }

        var due = given.GetValueOrDefault("--due");
        if (verb == "add" && due is null)
        {
            return Fail("--due is required");
        }

        if (verb == "add" && text is null)
        {
            return Fail("--text is required");
        }

        if (verb == "change" && due is null && text is null)
        {
            return Fail("change needs --due or --text");
        }

        return (new RemindOptions(number, due, text, reference is { Length: > 0 } ? reference : null, set.Contains("--overdue-ok"), set.Contains("--all"), set.Contains("--json")), null);
    }

    /// <summary>Every control character becomes a space, then runs of spaces become one and the ends are trimmed.</summary>
    public static string Flatten(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            builder.Append(char.IsControl(c) ? ' ' : c);
        }

        return TextCollapse.Line(builder.ToString());
    }

    // Per sub-verb: the options that take a value, the flags, and whether an R<n> id comes first.
    private static (string[] Values, string[] Flags, bool Id) Shape(string verb) => verb switch
    {
        "add" => (["--due", "--text", "--ref"], ["--overdue-ok"], false),
        "change" => (["--due", "--text"], ["--overdue-ok"], true),
        "list" => ([], ["--all", "--json"], false),
        _ => ([], [], true),
    };

    private static bool TryNumber(string id, out int number)
    {
        number = 0;
        return id.Length > 1 && id[0] == 'R' && id[1] != '0'
            && int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    private static (RemindOptions?, string?) Fail(string message) => (null, message);
}
