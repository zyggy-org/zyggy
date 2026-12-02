namespace Zyggy.Core.Jobs.Hook;

/// <summary>
/// What a job's model is offered (spec 62 Behavior §6): the built-in tools its <c>allowed_tools</c> name, plus a fixed, closed list
/// of session tools (Q8) that act only on the session's own state and touch no file, process or network.
/// </summary>
internal static class JobToolSet
{
    /// <summary>The session tools (spec 62 Q8): the hook allows them without a rule, and every job with rules is offered them.</summary>
    public static IReadOnlyList<string> SessionTools { get; } = ["SubagentHandback", "TodoWrite", "TaskCreate", "TaskUpdate", "TaskGet", "TaskList"];

    /// <summary>Whether <paramref name="tool"/> is one of the <see cref="SessionTools"/>, by its exact name.</summary>
    public static bool IsSessionTool(string tool) => SessionTools.Contains(tool, StringComparer.Ordinal);

    /// <summary>
    /// The <c>--tools</c> list: each built-in tool a well-formed rule names, once, in rule order, then the session tools not named yet.
    /// An <c>mcp__</c> rule names no built-in tool (<c>--tools</c> limits built-in tools only).
    /// </summary>
    public static IReadOnlyList<string> Offered(IEnumerable<string> rules) =>
        [.. rules.Select(ToolRule.Parse).OfType<ToolRule>().Select(r => r.Tool).Where(t => !IsMcp(t)).Concat(SessionTools).Distinct(StringComparer.Ordinal)];

    /// <summary>Whether a well-formed rule names an MCP tool or server; without one the job loads no MCP server (spec 62 Q9).</summary>
    public static bool NamesMcp(IEnumerable<string> rules) =>
        rules.Select(ToolRule.Parse).OfType<ToolRule>().Any(r => IsMcp(r.Tool));

    private static bool IsMcp(string tool) => tool.StartsWith("mcp__", StringComparison.Ordinal);
}
