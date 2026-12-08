using Zyggy.Core.Models;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Models;

public sealed class StreamJsonReaderTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    // Spec 65 AC-2: the facts of a running stream, one row per case. Three answered calls and Bash in flight: turn 4, Bash since its line;
    // Bash answered too: turn 5, no tool; a 70-character name and a name with a blank are published as "other".
    public static TheoryData<string, string[], int, string?, int?> Streams => new()
    {
        { "Bash in flight", [Use("a", "Read"), Answer("a"), Use("b", "Grep"), Answer("b"), Use("c", "Glob"), Answer("c"), Use("d", "Bash")], 4, "Bash", 6 },
        { "Bash answered", [Use("a", "Read"), Answer("a"), Use("b", "Grep"), Answer("b"), Use("c", "Glob"), Answer("c"), Use("d", "Bash"), Answer("d")], 5, null, null },
        { "long name", [Use("a", new string('x', 70))], 1, "other", 0 },
        { "name with a blank", [Answer("z"), Use("a", "Bash rm")], 2, "other", 1 },
        { "the oldest call open stays shown", [Use("a", "Bash"), Use("b", "Read"), Answer("b")], 2, "Bash", 0 },
    };

    // Spec 65 AC-2: turns are user events + 1, the tool in flight is a tool_use not yet answered with the time of its line, and the last
    // activity is the time of the last line of any kind.
    [Theory]
    [MemberData(nameof(Streams))]
    public void Accept_StreamWithToolCalls_FactsAsObserved(string because, string[] lines, int turns, string? tool, int? sinceLine)
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        for (int i = 0; i < lines.Length; i++)
        {
            reader.Accept(lines[i], T0.AddSeconds(i));
        }

        // Assert
        reader.Facts.Should().Be(
            new StreamFacts(turns, T0.AddSeconds(lines.Length - 1), tool, sinceLine is { } n ? T0.AddSeconds(n) : null), because);
    }

    // Spec 65 AC-2 (Q7): the one real capture gives turn 4, as its result's num_turns; a line that is not JSON still counts as activity.
    [Fact]
    public void Accept_DoneCaptureThenNoise_TurnFourActiveAtTheLastLine()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);
        string[] capture = File.ReadAllLines(Path.Combine(RepoRoot.Find(), "tools", "fake-claude", "scenarios", "done.jsonl"));

        // Act
        foreach (string line in capture)
        {
            reader.Accept(line, T0);
        }

        reader.Accept("not json", T0.AddMinutes(1));

        // Assert
        reader.Facts.Should().Be(new StreamFacts(4, T0.AddMinutes(1), null, null));
    }

    // Spec 65 slice 3 (AC-9): the progress-lines scenario hands over only its text blocks, each whole; the markers in the thinking block,
    // the tool input and the tool result are never among them.
    [Fact]
    public void Accept_ProgressLinesScenario_OnlyTextBlocksHandedOver()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);
        string[] scenario = File.ReadAllLines(Path.Combine(RepoRoot.Find(), "tools", "fake-claude", "scenarios", "progress-lines.jsonl"));
        var texts = new List<string>();

        // Act
        foreach (string line in scenario)
        {
            reader.Accept(line, T0);
            texts.AddRange(reader.LineTexts);
        }

        // Assert
        texts.Should().Equal(
            "ZYGGY-DECIDED: which folder -> tests/unit, because the spec names it",
            "Read the README.\nZYGGY-STEP: slice 2: writing tests",
            "## REPORT\n\n**summary**\n- Read the README.\n\n**files_changed**\n- none\n\n**open_questions**\n- none");
    }

    // Spec 65 AC-2: before any line there are no facts.
    [Fact]
    public void Facts_NoLineYet_Null()
    {
        // Act
        var reader = new StreamJsonReader(1024 * 1024);

        // Assert
        reader.Facts.Should().BeNull();
    }

    private static string Use(string id, string name) =>
        $$$"""{"type":"assistant","message":{"role":"assistant","content":[{"type":"tool_use","id":"{{{id}}}","name":"{{{name}}}","input":{}}]}}""";

    private static string Answer(string id) =>
        $$$"""{"type":"user","message":{"role":"user","content":[{"type":"tool_result","tool_use_id":"{{{id}}}","content":"ok"}]}}""";

    [Fact]
    public void Accept_ResultSuccess_ReadsTotalCostTurnsDurationTokensStructuredOutputAndModelFromInit()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        reader.Accept(StreamLines.Init("fake-model-1"));
        reader.Accept(StreamLines.Assistant());
        reader.Accept(StreamLines.Result(structuredOutputJson: """{"ok":true}"""));

        // Assert
        reader.SawResult.Should().BeTrue();
        reader.ResultUnparseable.Should().BeFalse();
        reader.Model.Should().Be("fake-model-1");
        reader.CostUsd.Should().Be(0.0123m);
        reader.NumTurns.Should().Be(2);
        reader.DurationMs.Should().Be(1500);
        reader.InputTokens.Should().Be(100);
        reader.OutputTokens.Should().Be(20);
        reader.IsError.Should().BeFalse();
        reader.Subtype.Should().Be("success");
        reader.ResultText.Should().Be("done");
        reader.StructuredOutput!.Value.GetProperty("ok").GetBoolean().Should().BeTrue();
    }

    // Spec 60 AC-1: the cache counts of the result's usage are kept.
    [Fact]
    public void Accept_ResultWithCacheUsage_ReadsCacheWriteAndCacheReadTokens()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        reader.Accept("""{"type":"result","subtype":"error_max_turns","is_error":true,"num_turns":61,"usage":{"input_tokens":66,"cache_creation_input_tokens":25000,"cache_read_input_tokens":49279,"output_tokens":626}}""");

        // Assert
        new { reader.NumTurns, reader.InputTokens, reader.OutputTokens, reader.CacheWriteTokens, reader.CacheReadTokens }
            .Should().BeEquivalentTo(new { NumTurns = 61, InputTokens = 66L, OutputTokens = 626L, CacheWriteTokens = 25000L, CacheReadTokens = 49279L });
    }

    // Spec 60 AC-1: a usage without cache counts leaves them absent.
    [Fact]
    public void Accept_ResultWithoutCacheUsage_CacheTokensNull()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        reader.Accept(StreamLines.Result());

        // Assert
        new { reader.CacheWriteTokens, reader.CacheReadTokens }.Should().BeEquivalentTo(new { CacheWriteTokens = (long?)null, CacheReadTokens = (long?)null });
    }

    [Fact]
    public void Accept_CostUsdOnly_LeavesCostNull()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        reader.Accept(StreamLines.Result(withTotalCost: false, withLegacyCost: true));

        // Assert
        reader.SawResult.Should().BeTrue();
        reader.CostUsd.Should().BeNull();
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("")]
    [InlineData("[1,2,3]")]
    public void Accept_NonJsonLine_IsIgnored(string line)
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        reader.Accept(line);
        reader.Accept(StreamLines.Result());

        // Assert
        reader.SawResult.Should().BeTrue();
        reader.ResultUnparseable.Should().BeFalse();
    }

    [Theory]
    [InlineData("""{"type":"result","subtype":"success","total_cost_usd": oops""")]
    [InlineData("""{"type":"result","subtype":"success","is_error":"maybe"}""")]
    [InlineData("""{"type":"result","subtype":"success","is_error":false,"total_cost_usd":"cheap"}""")]
    public void Accept_ResultLineUnparseable_MarksUnparseable(string line)
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        reader.Accept(line);

        // Assert
        reader.ResultUnparseable.Should().BeTrue();
    }

    [Fact]
    public void Accept_BytesBeyondCap_MarksOutputTooLarge()
    {
        // Arrange
        var reader = new StreamJsonReader(64);

        // Act
        reader.Accept(StreamLines.Init());
        reader.Accept(StreamLines.Result());

        // Assert
        reader.OutputTooLarge.Should().BeTrue();
    }

    [Fact]
    public void Accept_PermissionDenials_CountsThem()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        reader.Accept(StreamLines.Result(permissionDenials: 3));

        // Assert
        reader.PermissionDenials.Should().Be(3);
    }

    [Fact]
    public void Accept_TwoAssistantMessages_KeepsOnlyTheLastText()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);

        // Act
        reader.Accept(StreamLines.Assistant("first"));
        reader.Accept(StreamLines.Assistant("second"));

        // Assert
        reader.LastAssistantText.Should().Be("second");
    }

    [Fact]
    public void Accept_AssistantWithTwoTextBlocks_Concatenated()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);
        const string Line = """{"type":"assistant","message":{"content":[{"type":"text","text":"one"},{"type":"tool_use","name":"Read"},{"type":"text","text":"two"}]}}""";

        // Act
        reader.Accept(Line);

        // Assert
        reader.LastAssistantText.Should().Be("one\ntwo");
    }

    [Fact]
    public void Accept_AssistantToolUseOnly_LastTextUnchanged()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);
        reader.Accept(StreamLines.Assistant("kept"));

        // Act
        reader.Accept("""{"type":"assistant","message":{"content":[{"type":"tool_use","name":"Read","input":{}}]}}""");

        // Assert
        reader.LastAssistantText.Should().Be("kept");
    }

    [Fact]
    public void Accept_AssistantTextOver2000_TruncatedHead()
    {
        // Arrange
        var reader = new StreamJsonReader(1024 * 1024);
        var text = new string('a', 1500) + new string('b', 1500);

        // Act
        reader.Accept(StreamLines.Assistant(text));

        // Assert
        reader.LastAssistantText.Should().Be(text[..2000]);
    }

    [Fact]
    public void Accept_ThreeMegabytesThenResult_ResultParsedAndOutputTooLarge()
    {
        // Arrange
        var reader = new StreamJsonReader(2 * 1024 * 1024);
        var line = StreamLines.Assistant(new string('x', 10_000));

        // Act
        reader.Accept(StreamLines.Init());
        for (var written = 0L; written < 3L * 1024 * 1024; written += line.Length + 1)
        {
            reader.Accept(line);
        }

        reader.Accept(StreamLines.Result());

        // Assert
        reader.SawResult.Should().BeTrue();
        reader.CostUsd.Should().NotBeNull();
        reader.NumTurns.Should().NotBeNull();
        reader.OutputTooLarge.Should().BeTrue();
        reader.LastAssistantText!.Length.Should().BeLessThanOrEqualTo(2000);
    }
}
