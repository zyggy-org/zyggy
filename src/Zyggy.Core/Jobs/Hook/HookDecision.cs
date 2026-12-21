namespace Zyggy.Core.Jobs.Hook;

/// <summary>
/// The job hook's answer for one tool call (spec 15): allowed, or denied under one of four rules with a one-line detail.
/// </summary>
/// <param name="Allowed">Whether the call may run.</param>
/// <param name="Rule">Empty when allowed; else <see cref="NotAllowedRule"/>, <see cref="WriteOutsideRule"/>, <see cref="NetworkRule"/>, <see cref="ReadOutsideRule"/>, <see cref="OutlookActionRule"/> or <see cref="HookErrorRule"/>.</param>
/// <param name="Detail">The command or path the decision is about, one line, at most <see cref="MaxDetail"/> characters.</param>
internal sealed record HookDecision(bool Allowed, string Rule, string Detail)
{
    public const string NotAllowedRule = "not in allowed_tools";

    public const string WriteOutsideRule = "write outside the project";

    public const string NetworkRule = "network program";

    /// <summary>The rule of a read a read root refuses (deliverable 18): a file-tool read, or a shell command naming a path, outside every root.</summary>
    public const string ReadOutsideRule = "read outside the read root";

    public const string HookErrorRule = "hook error";

    /// <summary>The rule of a shell command that names an outlook action (spec 58 slice 7, AC-11): never in a job, whatever the rules say.</summary>
    public const string OutlookActionRule = "outlook action in a job";

    /// <summary>
    /// The rule of a shell command that calls <c>zyggy outlook</c> in a job that is not a mail job, on a work machine (spec 58, owner
    /// correction 2026-11-23): only a job whose <c>allowed_tools</c> explicitly grant the outlook verbs may read work mail.
    /// </summary>
    public const string OutlookReadRule = "outlook outside a mail job";

    /// <summary>
    /// The rule of a shell command that runs <c>zyggy mandate extend</c> (spec 70, BR-10): the owner's alone, refused in every job and
    /// supervisor run before any allow rule is read; no tool list unblocks it.
    /// </summary>
    public const string MandateExtendRule = "mandate extend: the owner's";

    public const int MaxDetail = 120;

    /// <summary>Spec 67 BR-2: the sentence that ends a refusal under every rule but <see cref="NotAllowedRule"/>.</summary>
    public const string SafetyRuleSource = "Source: a node safety rule. No grant unblocks it.";

    /// <summary>Spec 67 BR-2: the sentence that ends a refusal under <see cref="NotAllowedRule"/>, naming every tool it refused.</summary>
    /// <param name="tools">The refused tools, already joined (<c>Agent, WebFetch</c>).</param>
    /// <returns>The sentence.</returns>
    public static string ToolListSource(string tools) =>
        $"Source: this job's tool list. Unblock: the sender adds {tools} to the job's allowed tools (under a mandate: to its tool ceiling).";

    /// <summary>Spec 67 BR-2: where a refusal under <paramref name="rule"/> of <paramref name="tool"/> comes from and what unblocks it.</summary>
    /// <param name="rule">The rule the call was refused under.</param>
    /// <param name="tool">The refused tool, one line.</param>
    /// <returns>The tool-list sentence for <see cref="NotAllowedRule"/>, else <see cref="SafetyRuleSource"/>.</returns>
    public static string SourceOf(string rule, string tool) => rule == NotAllowedRule ? ToolListSource(tool) : SafetyRuleSource;

    public static HookDecision Allow { get; } = new(true, string.Empty, string.Empty);

    public static HookDecision Deny(string rule, string detail) => new(false, rule, OneLine(detail));

    /// <summary>Folds line breaks and tabs to spaces and cuts the text at <see cref="MaxDetail"/> characters.</summary>
    public static string OneLine(string text)
    {
        var folded = text.Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\t', ' ');
        return folded.Length <= MaxDetail ? folded : folded[..MaxDetail];
    }
}
