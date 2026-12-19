using Zyggy.Core.Models;

namespace Zyggy.Core.Tests.Models;

/// <summary>Spec 70 slice 1 (AC-1): the reader sums each assistant message's usage once, its last line counting, for a run without a result line.</summary>
public sealed class StreamJsonReaderUsageTests
{
    private static string Assistant(string? id, int input, int output, int cacheWrite, int cacheRead) =>
        "{\"type\":\"assistant\",\"message\":{" + (id is null ? string.Empty : "\"id\":\"" + id + "\",")
        + "\"content\":[],\"usage\":{\"input_tokens\":" + input + ",\"output_tokens\":" + output
        + ",\"cache_creation_input_tokens\":" + cacheWrite + ",\"cache_read_input_tokens\":" + cacheRead + "}}}";

    [Fact]
    public void Accept_SameMessageOnTwoLinesThenAnother_EachMessageCountedOnceWithItsLastUsage()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);
        var at = DateTimeOffset.UnixEpoch;

        // Act
        reader.Accept(Assistant("a", 2, 2, 100, 0), at);
        reader.Accept(Assistant("a", 2, 7, 100, 0), at);
        reader.Accept("""{"type":"user","message":{"content":[]}}""", at);
        reader.Accept(Assistant("b", 30, 40, 5, 100), at);

        // Assert
        new { reader.SawAssistant, reader.StreamInputTokens, reader.StreamOutputTokens, reader.StreamCacheWriteTokens, reader.StreamCacheReadTokens, reader.StreamTurns }
            .Should().BeEquivalentTo(new { SawAssistant = true, StreamInputTokens = 32L, StreamOutputTokens = 47L, StreamCacheWriteTokens = 105L, StreamCacheReadTokens = 100L, StreamTurns = 2 });
    }

    [Fact]
    public void Accept_TwoLinesWithoutMessageId_CountedAsTwoMessages()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        reader.Accept(Assistant(null, 1, 10, 0, 0));
        reader.Accept(Assistant(null, 1, 20, 0, 0));

        // Assert
        new { reader.StreamInputTokens, reader.StreamOutputTokens }.Should().BeEquivalentTo(new { StreamInputTokens = 2L, StreamOutputTokens = 30L });
    }

    [Fact]
    public void Accept_NoAssistantLine_NothingSeenAndSumsZero()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        reader.Accept("""{"type":"system","subtype":"init","model":"m"}""");

        // Assert
        new { reader.SawAssistant, reader.StreamInputTokens }.Should().BeEquivalentTo(new { SawAssistant = false, StreamInputTokens = 0L });
    }
}
