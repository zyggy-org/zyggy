using System.Text.Json;

using Zyggy.Core.Runs;

namespace Zyggy.Core.Models;

/// <summary>The outcome of one model session.</summary>
/// <param name="Outcome">Succeeded or failed.</param>
/// <param name="Reason">The closed §9 reason when failed.</param>
/// <param name="FailureDetail">A token from <see cref="ModelFailureDetail"/> when failed.</param>
/// <param name="ResultText">The result event's <c>result</c> text.</param>
/// <param name="StructuredOutput">The schema-validated output when a schema was given.</param>
/// <param name="CostUsd">The result's <c>total_cost_usd</c> (a client-side estimate).</param>
/// <param name="NumTurns">The result's <c>num_turns</c>.</param>
/// <param name="Duration">Wall-clock duration of the process.</param>
/// <param name="Model">The model named by the session's init event.</param>
/// <param name="InputTokens">Input tokens from the result's usage.</param>
/// <param name="OutputTokens">Output tokens from the result's usage.</param>
/// <param name="ExitCode">The process exit code, when it exited.</param>
/// <param name="PermissionDenials">How many tool calls were denied.</param>
public sealed record ModelRunResult(
    ModelRunOutcome Outcome,
    RunFailureReason? Reason,
    string? FailureDetail,
    string? ResultText,
    JsonElement? StructuredOutput,
    decimal? CostUsd,
    int? NumTurns,
    TimeSpan Duration,
    string? Model,
    long? InputTokens,
    long? OutputTokens,
    int? ExitCode,
    int PermissionDenials)
{
    /// <summary>Gets the names of the denied tools (<c>permission_denials[].tool_name</c>), in the order reported.</summary>
    public IReadOnlyList<string> PermissionDenialTools { get; init; } = [];

    /// <summary>Gets the cache-write tokens from the result's usage (<c>cache_creation_input_tokens</c>, spec 60), or <see langword="null"/> when absent.</summary>
    public long? CacheWriteTokens { get; init; }

    /// <summary>Gets the cache-read tokens from the result's usage (<c>cache_read_input_tokens</c>, spec 60), or <see langword="null"/> when absent.</summary>
    public long? CacheReadTokens { get; init; }

    /// <summary>
    /// Gets the text of the stream's last assistant message (at most 2,000 characters), or <see langword="null"/> when none: the §6
    /// summary fallback when a run has no result text (a timeout, a crash).
    /// </summary>
    public string? LastAssistantText { get; init; }

    /// <summary>
    /// Gets a value indicating whether the token counts and turns were counted by the node from the stream's <c>assistant</c> lines
    /// because the run gave no <c>result</c> line (spec 70, BR-1); the cost is then absent.
    /// </summary>
    public bool UsageFromStream { get; init; }
}
