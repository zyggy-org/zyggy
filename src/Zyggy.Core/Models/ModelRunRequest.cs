using System.Collections.ObjectModel;

namespace Zyggy.Core.Models;

/// <summary>
/// One headless model session: the prompt (sent on standard input, never as an argument), where it runs and what it may do.
/// Built for the dream pass and shaped so the job runner (06) reuses it unchanged.
/// </summary>
/// <param name="Prompt">The prompt text, written to standard input.</param>
/// <param name="WorkingDirectory">The process working directory (the CLI has no <c>--cwd</c>).</param>
/// <param name="Timeout">How long the session may run before its process tree is killed; must be positive.</param>
public sealed record ModelRunRequest(string Prompt, string WorkingDirectory, TimeSpan Timeout)
{
    /// <summary>Fixed instructions appended to the system prompt (an argument; never data).</summary>
    public string? AppendSystemPrompt { get; init; }

    /// <summary>The built-in tool set (<c>--tools</c>); <see langword="null"/> keeps the runtime default, empty allows none.</summary>
    public IReadOnlyList<string>? Tools { get; init; }

    /// <summary>Tool approval rules (<c>--allowedTools</c>).</summary>
    public IReadOnlyList<string> AllowedTools { get; init; } = [];

    /// <summary>Gets the tools denied by name (<c>--disallowedTools</c>, one flag); empty for none — the 28 argument list unchanged.</summary>
    public IReadOnlyList<string> DisallowedTools { get; init; } = [];

    /// <summary>Extra directories the session may read (<c>--add-dir</c>).</summary>
    public IReadOnlyList<string> AdditionalDirectories { get; init; } = [];

    /// <summary>Maximum agentic turns (<c>--max-turns</c>).</summary>
    public int MaxTurns { get; init; } = 60;

    /// <summary>Per-session spending cap in USD (<c>--max-budget-usd</c>); <see langword="null"/> sets none.</summary>
    public decimal? MaxBudgetUsd { get; init; }

    /// <summary>A JSON Schema (draft-07) the result must satisfy (<c>--json-schema</c>); the result then requires structured output.</summary>
    public string? JsonSchema { get; init; }

    /// <summary>The model alias or name (<c>--model</c>); <see langword="null"/> keeps the default.</summary>
    public string? Model { get; init; }

    /// <summary>
    /// Whether the session must run on <see cref="Model"/> and nothing else (spec 50, a job that names its model): a session that starts
    /// another model is stopped at once, and a refused model is <see cref="Runs.RunFailureReason.ModelUnavailable"/>, never a fallback.
    /// </summary>
    public bool RequireModel { get; init; }

    /// <summary>What the session is cut off from (MCP servers, hooks, auto memory, slash commands).</summary>
    public ModelSessionIsolation Isolation { get; init; } = ModelSessionIsolation.None;

    /// <summary>
    /// An MCP configuration file loaded with <c>--strict-mcp-config --mcp-config</c> instead of the project's own servers (the m365 runs:
    /// a project-scope headersHelper does not get <c>CREDENTIALS_DIRECTORY</c>); <see langword="null"/> leaves the argument list as before.
    /// </summary>
    public string? McpConfig { get; init; }

    /// <summary>
    /// A <c>PreToolUse</c> hook for every tool call, added through <c>--settings</c> (spec 15: every job run); <see langword="null"/> leaves
    /// the argument list as before. It contradicts <see cref="ModelSessionIsolation.NoHooks"/>, which would switch it off.
    /// </summary>
    public ModelHookCommand? PreToolUseHook { get; init; }

    /// <summary>Environment additions for the model process, for example <c>ZYGGY_HOOKS=off</c>.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = ReadOnlyDictionary<string, string>.Empty;

    /// <summary>Where a transcript is kept; <see langword="null"/> keeps none (the dream). Reserved for the job runner.</summary>
    public string? TranscriptPath { get; init; }

    /// <summary>Capture cap for the model's standard output in bytes: bounds what is retained; the stream is parsed to its end (spec 06 ex-Q4).</summary>
    public int MaxCaptureBytes { get; init; } = 2 * 1024 * 1024;

    /// <summary>
    /// Cancelled when the job runner's own limit for the run is reached (spec 61: awake time, or 24 hours of wall-clock age): the session's
    /// process tree is killed and the session ends as a <see cref="Runs.RunFailureReason.Timeout"/> with its partial text, never as an
    /// exception. <see cref="CancellationToken.None"/> (the default) leaves <see cref="Timeout"/> as the only limit.
    /// </summary>
    internal CancellationToken LimitReached { get; init; }

    /// <summary>
    /// Called with the stream's observed facts after every standard-output line of the session (deliverable 65): turns so far, the time of
    /// the last line, the tool call in flight. Never model text. <see langword="null"/> (the default) observes nothing.
    /// </summary>
    internal Action<StreamFacts>? OnStreamFacts { get; init; }

    /// <summary>
    /// Called with each <c>text</c> block of an assistant event of the session, whole, after <see cref="OnStreamFacts"/> (deliverable 65
    /// slice 3): the job's own words, where its step and decided lines are read. Never a tool result, a tool input or thinking. Data only.
    /// <see langword="null"/> (the default) reads nothing.
    /// </summary>
    internal Action<string>? OnAssistantText { get; init; }
}
