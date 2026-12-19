using System.Text;
using System.Text.Json;

namespace Zyggy.Core.Models;

/// <summary>
/// What the node observes of a running stream (deliverable 65), never model text: the estimated turns (<c>user</c> events + 1), the time of
/// the last line, and the tool call in flight (published name and since when), both or neither.
/// </summary>
internal sealed record StreamFacts(int Turns, DateTimeOffset LastActivity, string? Tool, DateTimeOffset? ToolSince);

/// <summary>
/// Reads a Claude Code <c>stream-json</c> output line by line: the model from the <c>system/init</c> event and every
/// field of the final <c>result</c> event, and the text of the last <c>assistant</c> message (at most
/// <see cref="MaxAssistantTextLength"/> characters). Lines that are not JSON objects are ignored; a result line that cannot be
/// read is marked, never thrown. Output beyond the byte cap marks <see cref="OutputTooLarge"/>, yet every line is still parsed,
/// so a late <c>result</c> is read (spec 06 ex-Q4); memory held is bounded by the last text, not by the stream.
/// </summary>
internal sealed class StreamJsonReader(int maxBytes)
{
    public const int MaxAssistantTextLength = 2000;

    private long _bytes;

    public bool OutputTooLarge { get; private set; }

    public bool SawResult { get; private set; }

    public bool ResultUnparseable { get; private set; }

    public string? Model { get; private set; }

    public bool IsError { get; private set; }

    public string? Subtype { get; private set; }

    public string? ResultText { get; private set; }

    public JsonElement? StructuredOutput { get; private set; }

    public decimal? CostUsd { get; private set; }

    public int? NumTurns { get; private set; }

    public long? DurationMs { get; private set; }

    public long? InputTokens { get; private set; }

    public long? OutputTokens { get; private set; }

    /// <summary>Gets the result usage's <c>cache_creation_input_tokens</c> (spec 60).</summary>
    public long? CacheWriteTokens { get; private set; }

    /// <summary>Gets the result usage's <c>cache_read_input_tokens</c> (spec 60).</summary>
    public long? CacheReadTokens { get; private set; }

    public int PermissionDenials { get; private set; }

    public IReadOnlyList<string> PermissionDenialTools { get; private set; } = [];

    /// <summary>Gets the concatenated <c>text</c> blocks of the last assistant message that had any, at most 2,000 characters.</summary>
    public string? LastAssistantText { get; private set; }

    /// <summary>
    /// Gets the <c>error</c> code of the last assistant event that carried one: Claude Code's own API-error message, for example
    /// <c>model_not_found</c> when it refuses a model (spec 50 Q5, captured in <c>tools/fake-claude/scenarios/model-refused.jsonl</c>).
    /// </summary>
    public string? AssistantError { get; private set; }

    /// <summary>Gets the facts of the stream so far (deliverable 65); <see langword="null"/> before the first line read with its time.</summary>
    public StreamFacts? Facts { get; private set; }

    /// <summary>
    /// Gets the <c>text</c> blocks of the assistant event of the last line read by <see cref="Accept(string, DateTimeOffset)"/>, whole and in
    /// order (deliverable 65 slice 3); empty for any other line. Never a tool result, a tool input or thinking.
    /// </summary>
    public IReadOnlyList<string> LineTexts { get; private set; } = [];

    /// <summary>Reads one line received at <paramref name="at"/>: as <see cref="Accept(string)"/>, and the facts of deliverable 65.</summary>
    public void Accept(string line, DateTimeOffset at)
    {
        _at = at;
        LineTexts = [];
        Accept(line);
        (string Id, string Name, DateTimeOffset Since)? oldest = _open.Count == 0 ? null : _open[0];
        Facts = new StreamFacts(_userEvents + 1, at, oldest is { } open ? Envelope.ProgressRules.PublishedTool(open.Name) : null, oldest?.Since);
    }

    // Deliverable 65: the tool calls not answered yet, oldest first, and the user events counted so far (the turn estimate, Q7).
    private readonly List<(string Id, string Name, DateTimeOffset Since)> _open = [];
    private int _userEvents;
    private DateTimeOffset _at;

    public void Accept(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        _bytes += Encoding.UTF8.GetByteCount(line) + 1;
        if (_bytes > maxBytes)
        {
            OutputTooLarge = true;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            if (LooksLikeResult(line))
            {
                SawResult = true;
                ResultUnparseable = true;
            }

            return;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
            {
                return;
            }

            switch (type.GetString())
            {
                case "system" when root.TryGetProperty("model", out var model) && model.ValueKind == JsonValueKind.String:
                    Model = model.GetString();
                    break;
                case "assistant":
                    ReadAssistant(root);
                    ReadToolCalls(root, "tool_use", "id", call => _open.Add((call.Id, call.Name, _at)));
                    break;
                case "user":
                    _userEvents++;
                    ReadToolCalls(root, "tool_result", "tool_use_id", answer => _open.RemoveAll(o => o.Id == answer.Id));
                    break;
                case "result":
                    SawResult = true;
                    ResultUnparseable = !TryReadResult(root);
                    break;
            }
        }
    }

    // Deliverable 65: each content block of the given type with a string id, its name (a tool_use's) or empty; never its input or content.
    private static void ReadToolCalls(JsonElement root, string blockType, string idProperty, Action<(string Id, string Name)> seen)
    {
        if (!root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object
            || !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind == JsonValueKind.Object && String(block, "type") == blockType
                && block.TryGetProperty(idProperty, out var id) && id.ValueKind == JsonValueKind.String)
            {
                var name = block.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()! : string.Empty;
                seen((id.GetString()!, name));
            }
        }
    }

    // Spec 70 (BR-1): per message id the last usage seen, so a message spread over several lines counts once; a line without an id
    // counts as its own message.
    private readonly Dictionary<string, (long Input, long Output, long CacheWrite, long CacheRead)> _streamUsage = new(StringComparer.Ordinal);

    /// <summary>Gets a value indicating whether the stream showed at least one <c>assistant</c> line (spec 70, BR-1).</summary>
    public bool SawAssistant { get; private set; }

    /// <summary>Gets the stream's input tokens: per message id the last <c>usage</c> seen, summed (spec 70, BR-1).</summary>
    public long StreamInputTokens =>
        _streamUsage.Values.Sum(u => u.Input);

    /// <summary>Gets the node's turn estimate of the stream: <c>user</c> events + 1 (spec 65, used by spec 70 BR-1).</summary>
    public int StreamTurns => _userEvents + 1;

    /// <summary>Gets the stream's output tokens, summed as <see cref="StreamInputTokens"/>.</summary>
    public long StreamOutputTokens => _streamUsage.Values.Sum(u => u.Output);

    /// <summary>Gets the stream's cache-write tokens, summed as <see cref="StreamInputTokens"/>.</summary>
    public long StreamCacheWriteTokens => _streamUsage.Values.Sum(u => u.CacheWrite);

    /// <summary>Gets the stream's cache-read tokens, summed as <see cref="StreamInputTokens"/>.</summary>
    public long StreamCacheReadTokens => _streamUsage.Values.Sum(u => u.CacheRead);

    private void ReadUsage(JsonElement message)
    {
        if (!message.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var id = message.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String
            ? i.GetString()!
            : "line:" + _streamUsage.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _streamUsage[id] = (Count(usage, "input_tokens"), Count(usage, "output_tokens"), Count(usage, "cache_creation_input_tokens"), Count(usage, "cache_read_input_tokens"));
    }

    private static long Count(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n) && n > 0 ? n : 0;

    private void ReadAssistant(JsonElement root)
    {
        SawAssistant = true;
        if (root.TryGetProperty("message", out var withUsage) && withUsage.ValueKind == JsonValueKind.Object)
        {
            ReadUsage(withUsage);
        }

        if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
        {
            AssistantError = error.GetString();
        }

        if (!root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object
            || !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var texts = content.EnumerateArray()
            .Where(b => b.ValueKind == JsonValueKind.Object && String(b, "type") == "text" && b.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
            .Select(b => b.GetProperty("text").GetString()!)
            .ToList();
        if (texts.Count == 0)
        {
            return;
        }

        LineTexts = texts;
        var text = string.Join('\n', texts);
        LastAssistantText = text.Length > MaxAssistantTextLength ? text[..MaxAssistantTextLength] : text;
    }

    private static bool LooksLikeResult(string line) =>
        line.Replace(" ", "", StringComparison.Ordinal).Contains("\"type\":\"result\"", StringComparison.Ordinal);

    private bool TryReadResult(JsonElement root)
    {
        try
        {
            IsError = root.TryGetProperty("is_error", out var isError) && isError.GetBoolean();
            Subtype = String(root, "subtype");
            ResultText = String(root, "result");
            CostUsd = root.TryGetProperty("total_cost_usd", out var cost) && cost.ValueKind != JsonValueKind.Null ? cost.GetDecimal() : null;
            NumTurns = root.TryGetProperty("num_turns", out var turns) && turns.ValueKind != JsonValueKind.Null ? turns.GetInt32() : null;
            DurationMs = root.TryGetProperty("duration_ms", out var ms) && ms.ValueKind != JsonValueKind.Null ? ms.GetInt64() : null;
            if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
            {
                InputTokens = usage.TryGetProperty("input_tokens", out var input) ? input.GetInt64() : null;
                OutputTokens = usage.TryGetProperty("output_tokens", out var output) ? output.GetInt64() : null;
                CacheWriteTokens = usage.TryGetProperty("cache_creation_input_tokens", out var cacheWrite) && cacheWrite.ValueKind != JsonValueKind.Null ? cacheWrite.GetInt64() : null;
                CacheReadTokens = usage.TryGetProperty("cache_read_input_tokens", out var cacheRead) && cacheRead.ValueKind != JsonValueKind.Null ? cacheRead.GetInt64() : null;
            }

            PermissionDenials = root.TryGetProperty("permission_denials", out var denials) && denials.ValueKind == JsonValueKind.Array
                ? denials.GetArrayLength()
                : 0;
            PermissionDenialTools = denials.ValueKind == JsonValueKind.Array
                ? [.. denials.EnumerateArray().Where(d => d.ValueKind == JsonValueKind.Object && d.TryGetProperty("tool_name", out var n) && n.ValueKind == JsonValueKind.String).Select(d => d.GetProperty("tool_name").GetString()!)]
                : [];
            StructuredOutput = root.TryGetProperty("structured_output", out var structured) && structured.ValueKind != JsonValueKind.Null
                ? structured.Clone()
                : null;
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    private static string? String(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() : null;
}
