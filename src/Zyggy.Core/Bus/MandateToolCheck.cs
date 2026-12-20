using System.Globalization;
using System.Text.Json;

using Zyggy.Core.Jobs.Hook;

namespace Zyggy.Core.Bus;

/// <summary>
/// Spec 70 BR-11: which of the work's calls a mandate's ceiling does not cover. For build, prove, verify and correct, in that order, the
/// templates' own calls (first) and the target's published needs are judged with the job hook's own policy: a shell line must be allowed
/// as the hook would allow it, a tool name must have a rule. Pure; nothing here adds or removes a tool.
/// </summary>
internal static class MandateToolCheck
{
    private static readonly IReadOnlyList<string> Kinds = ["build", "prove", "verify", "correct"];

    private static readonly IReadOnlyList<string> WritingCalls = ["Bash: git add -A", "Bash: git commit -m x", "Edit", "Write"];

    private const string GitShowShown = "Bash: git show <commit>:<path>";

    /// <summary>Every missing need, <c>&lt;kind&gt;: &lt;call&gt;</c>, kinds in BR-11's order, each kind's calls in the order checked.</summary>
    /// <param name="ceiling">The mandate's <c>allowed_tools</c>.</param>
    /// <param name="spec">The mandate's spec path, or <see langword="null"/>.</param>
    /// <param name="specCommit">The mandate's spec commit, or <see langword="null"/>.</param>
    /// <param name="needs">The target project's published needs per kind; empty when none are published.</param>
    internal static IReadOnlyList<string> Missing(
        IReadOnlyList<string> ceiling,
        string? spec,
        string? specCommit,
        IReadOnlyDictionary<string, IReadOnlyList<string>> needs)
    {
        // The policy judges a command, not a place: the run directory is only where a relative path would resolve.
        var policy = new JobHookPolicy(Path.GetTempPath(), ceiling, ignoreCase: OperatingSystem.IsWindows() || OperatingSystem.IsMacOS());
        var rules = ceiling.Select(ToolRule.Parse).OfType<ToolRule>().ToList();
        string gitShow = "Bash: git show " + (specCommit ?? "HEAD") + ":" + (spec ?? "README.md");
        var missing = new List<string>();
        foreach (string kind in Kinds)
        {
            var calls = new List<(string Judged, string Shown)> { (gitShow, GitShowShown) };
            if (kind != "verify")
            {
                calls.AddRange(WritingCalls.Select(c => (c, c)));
            }

            if (needs.TryGetValue(kind, out IReadOnlyList<string>? published))
            {
                calls.AddRange(published.Select(c => (c, c)));
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach ((string judged, string shown) in calls)
            {
                if (seen.Add(shown) && !Covered(policy, rules, judged))
                {
                    missing.Add(kind + ": " + shown);
                }
            }
        }

        return missing;
    }

    /// <summary>The list as a mandate records it (spec 70 D8): at most 40 entries, the 40th <c>and &lt;n&gt; more</c> when more are missing.</summary>
    /// <param name="missing">Every missing need.</param>
    internal static IReadOnlyList<string> Recorded(IReadOnlyList<string> missing)
    {
        const int Max = Envelope.MandateFields.MissingNeedsMax;
        return missing.Count <= Max
            ? missing
            : [.. missing.Take(Max - 1), "and " + (missing.Count - (Max - 1)).ToString(CultureInfo.InvariantCulture) + " more"];
    }

    private static bool Covered(JobHookPolicy policy, List<ToolRule> rules, string call)
    {
        int colon = call.IndexOf(": ", StringComparison.Ordinal);
        string tool = colon < 0 ? call : call[..colon];
        if (colon < 0 || tool is not ("Bash" or "PowerShell"))
        {
            return rules.Exists(r => r.Names(call));
        }

        using JsonDocument input = JsonDocument.Parse(JsonSerializer.Serialize(new Dictionary<string, string> { ["command"] = call[(colon + 2)..] }));
        return policy.Decide(tool, input.RootElement, null).Allowed;
    }
}
