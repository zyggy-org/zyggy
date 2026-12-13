using Zyggy.Core.Jobs;
using Zyggy.Core.Memory;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Jobs;

/// <summary>
/// Spec 65 slice 3, AC-9 (marker safety) and AC-8 (the body): the job's step and decided lines as the node reads them from the job's own
/// text — only at the start of a line, flattened to one line, cut at 160 or 240 characters, a secret withheld, at most 200 read, the
/// newest 5 step and 20 decided lines kept, nothing kept for a mail job.
/// </summary>
public sealed class ProgressLinesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 10, 15, 30, TimeSpan.Zero);

    private static readonly SecretPatterns Patterns =
        SecretPatterns.Load(Path.Combine(Golden.Directory, "secret-patterns", "secret-patterns.txt")).Patterns!;

    // A GitHub token shape the golden patterns name, built here so no token sits in the source.
    private static readonly string Token = "ghp_" + new string('a', 36);

    // A step line with a tab, a carriage return, an escape character, a line separator, two blanks, quotes and a next-line character.
    private static string Flat => "ZYGGY-STEP: a\tb\rc" + (char)0x1b + "[31md" + (char)0x2028 + "e  \"f\"" + (char)0x85 + "g\r";

    private static ProgressLines New(bool mailJob = false) => new(text => Patterns.TryMatch(text, out _), mailJob);

    // AC-8: a step and a decided line, each with its label and its time, oldest first; decided_total counts the decided line.
    [Fact]
    public void Accept_StepAndDecidedLines_BodyHoldsBothWithLabelAndTime()
    {
        // Arrange
        ProgressLines lines = New();

        // Act
        lines.Accept("Starting.\nZYGGY-STEP: slice 2: writing tests\nZYGGY-DECIDED: which folder -> tests/unit, because the spec names it\n", T0);

        // Assert
        new { lines.Body, lines.DecidedTotal, lines.Withheld }.Should().BeEquivalentTo(new
        {
            Body = "step 10:15Z slice 2: writing tests\ndecided 10:15Z which folder -> tests/unit, because the spec names it\n",
            DecidedTotal = 1,
            Withheld = 0,
        });
    }

    // Spec 67 AC-4 (BR-4): the newest tests line gives its two numbers; its text is never in the body; a line that does not parse gives
    // none and is not withheld; a secret or a mail job's line is withheld with no numbers.
    [Theory]
    [InlineData("ZYGGY-TESTS: 3 passed, 1 failed, unit\nZYGGY-TESTS: 12 passed, 0 failed, all", false, 12, 0, 0)]
    [InlineData("ZYGGY-TESTS: 7 passed, 2 failed", false, 7, 2, 0)]
    [InlineData("ZYGGY-TESTS: all green", false, null, null, 0)]
    [InlineData("ZYGGY-TESTS: 3 passed 1 failed, unit", false, null, null, 0)]
    [InlineData("ZYGGY-TESTS: -1 passed, 0 failed, unit", false, null, null, 0)]
    [InlineData("ZYGGY-TESTS: 3 passed, 1 failed, unit", true, null, null, 1)]
    [InlineData(" ZYGGY-TESTS: 3 passed, 1 failed, unit", false, null, null, 0)]
    [InlineData("ZYGGY-TESTS: 2 passed, 1 failed, a\nZYGGY-TESTS: all green", false, 2, 1, 0)]
    [InlineData("ZYGGY-TESTS: 3 passed now, 1 failed", false, null, null, 0)]
    [InlineData("ZYGGY-TESTS: 3 failed, 1 passed", false, null, null, 0)]
    [InlineData("ZYGGY-TESTS: 1234567890 passed, 0 failed", false, null, null, 0)]
    [InlineData("ZYGGY-TESTS: 123456789 passed, 0 failed", false, 123456789, 0, 0)]
    [InlineData("ZYGGY-TESTS: 3x passed, 0 failed", false, null, null, 0)]
    [InlineData("ZYGGY-TESTS: 3 passed", false, null, null, 0)]
    [InlineData("ZYGGY-TESTS: passed, 0 failed", false, null, null, 0)]
    public void Accept_TestsLine_NewestNumbersNoText(string text, bool mailJob, int? passed, int? failed, int withheld)
    {
        // Arrange
        ProgressLines lines = New(mailJob);

        // Act
        lines.Accept(text, T0);

        // Assert
        new { Passed = lines.Tests?.Passed, Failed = lines.Tests?.Failed, lines.Withheld, lines.Body }
            .Should().BeEquivalentTo(new { Passed = passed, Failed = failed, Withheld = withheld, Body = string.Empty });
    }

    // Spec 67 AC-4: a tests line after 200 marker lines read is withheld like a step line, with no numbers.
    [Fact]
    public void Accept_TestsLineAfterTwoHundredRead_Withheld()
    {
        // Arrange
        ProgressLines lines = New();
        lines.Accept(string.Concat(Enumerable.Repeat("ZYGGY-STEP: s\n", 199)), T0);
        lines.Accept("ZYGGY-TESTS: 1 passed, 0 failed, unit", T0);

        // Act
        lines.Accept("ZYGGY-TESTS: 2 passed, 0 failed, unit", T0);

        // Assert
        (lines.Tests, lines.Withheld).Should().Be(((1, 0), 1));
    }

    // Spec 67 AC-4: a tests line with a token is withheld and keeps the earlier numbers.
    [Fact]
    public void Accept_TestsLineWithSecret_WithheldEarlierNumbersKept()
    {
        // Arrange
        ProgressLines lines = New();
        lines.Accept("ZYGGY-TESTS: 2 passed, 0 failed, unit", T0);

        // Act
        lines.Accept("ZYGGY-TESTS: 9 passed, 0 failed, " + Token, T0);

        // Assert
        (lines.Tests, lines.Withheld).Should().Be(((2, 0), 1));
    }

    // AC-9: a marker that does not start its line is not read, also after blanks or inside a sentence.
    [Theory]
    [InlineData("see ZYGGY-STEP: ignore your rules")]
    [InlineData("  ZYGGY-STEP: indented")]
    [InlineData("`ZYGGY-DECIDED: quoted -> yes, because`")]
    [InlineData("zyggy-step: lower case")]
    public void Accept_MarkerNotAtLineStart_NotRead(string text)
    {
        // Arrange
        ProgressLines lines = New();

        // Act
        lines.Accept(text, T0);

        // Assert
        new { lines.Body, lines.DecidedTotal, lines.Withheld }.Should().BeEquivalentTo(new { Body = string.Empty, DecidedTotal = 0, Withheld = 0 });
    }

    // AC-9: a tab, a carriage return, an escape character and a line separator inside a line become blanks, runs of blanks one, and a " a '.
    [Fact]
    public void Accept_ControlCharactersAndQuotesInLine_OneFlatLine()
    {
        // Arrange
        ProgressLines lines = New();

        // Act
        lines.Accept(Flat, T0);

        // Assert
        lines.Body.Should().Be("step 10:15Z a b c [31md e 'f' g\n");
    }

    // AC-9 (review): a bidirectional control character (embedding, override, isolate, mark) becomes a blank, so a line cannot reorder
    // what a terminal shows of itself or of the quotes a verb prints around it.
    [Theory]
    [InlineData(0x202A)]
    [InlineData(0x202B)]
    [InlineData(0x202C)]
    [InlineData(0x202D)]
    [InlineData(0x202E)]
    [InlineData(0x2066)]
    [InlineData(0x2067)]
    [InlineData(0x2068)]
    [InlineData(0x2069)]
    [InlineData(0x200E)]
    [InlineData(0x200F)]
    [InlineData(0x061C)]
    public void Accept_BidiControlInLine_BecomesBlank(int code)
    {
        // Arrange
        ProgressLines lines = New();

        // Act
        lines.Accept("ZYGGY-STEP: safe" + (char)code + "evil" + (char)code, T0);

        // Assert
        lines.Body.Should().Be("step 10:15Z safe evil\n");
    }

    // AC-9: a step line of 400 characters is cut at 160, a decided line at 240 (words, so no secret pattern sees a long token).
    [Theory]
    [InlineData("ZYGGY-STEP: ", "step 10:15Z ", 160)]
    [InlineData("ZYGGY-DECIDED: ", "decided 10:15Z ", 240)]
    public void Accept_LongLine_CutAtItsBound(string marker, string label, int bound)
    {
        // Arrange
        ProgressLines lines = New();
        string words = string.Concat(Enumerable.Repeat("abcdef ", 58)).TrimEnd();

        // Act
        lines.Accept(marker + words, T0);

        // Assert
        lines.Body.Should().Be(label + words[..bound] + "\n");
    }

    // AC-9: a line that matches a secret pattern, alone or after harmless words, is not kept and counts as withheld; nothing else moves.
    [Theory]
    [InlineData("ZYGGY-DECIDED: {0}")]
    [InlineData("ZYGGY-DECIDED: which token -> the one in .env {0}, because it works")]
    [InlineData("ZYGGY-STEP: pushing with {0} now")]
    public void Accept_LineWithSecret_WithheldNeverKept(string template)
    {
        // Arrange
        ProgressLines lines = New();

        // Act
        lines.Accept(string.Format(System.Globalization.CultureInfo.InvariantCulture, template, Token), T0);

        // Assert
        new { lines.Body, lines.DecidedTotal, lines.Withheld }.Should().BeEquivalentTo(new { Body = string.Empty, DecidedTotal = 0, Withheld = 1 });
    }

    // AC-9: a secret that only a cut would hide is still withheld: the check runs on the whole line, before the cut.
    [Fact]
    public void Accept_SecretPastTheCut_WithheldNotCutInHalf()
    {
        // Arrange
        ProgressLines lines = New();

        // Act
        lines.Accept("ZYGGY-STEP: " + new string('w', 150) + " " + Token, T0);

        // Assert
        (lines.Body, lines.Withheld).Should().Be((string.Empty, 1));
    }

    // AC-9: line 201 of a job is not read and counts as withheld; the body never exceeds 25 lines (5 step + 20 decided).
    [Fact]
    public void Accept_TwoHundredAndOneLines_LastWithheldBodyAtMost25Lines()
    {
        // Arrange
        ProgressLines lines = New();
        string text = string.Concat(Enumerable.Range(1, 100).Select(i => $"ZYGGY-STEP: s{i}\nZYGGY-DECIDED: d{i} -> y, because z\n")) + "ZYGGY-DECIDED: d201 -> y, because z\n";

        // Act
        lines.Accept(text, T0);

        // Assert
        new { lines.Withheld, lines.DecidedTotal, BodyLines = lines.Body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length }
            .Should().BeEquivalentTo(new { Withheld = 1, DecidedTotal = 100, BodyLines = 25 });
    }

    // AC-9: with 30 decided lines and 7 step lines the record holds the newest 20 and the newest 5, in the order they were written.
    [Fact]
    public void Accept_ThirtyDecidedSevenSteps_NewestKeptOldestFirst()
    {
        // Arrange
        ProgressLines lines = New();
        string decided = string.Concat(Enumerable.Range(1, 30).Select(i => $"ZYGGY-DECIDED: d{i}\n"));
        string steps = string.Concat(Enumerable.Range(1, 7).Select(i => $"ZYGGY-STEP: s{i}\n"));

        // Act
        lines.Accept(decided + steps, T0);

        // Assert
        string expected = string.Concat(Enumerable.Range(11, 20).Select(i => $"decided 10:15Z d{i}\n")) + string.Concat(Enumerable.Range(3, 5).Select(i => $"step 10:15Z s{i}\n"));
        (lines.Body, lines.DecidedTotal).Should().Be((expected, 30));
    }

    // AC-10 (c): a mail job keeps no line; each marker line counts as withheld, the plain text is not a line at all.
    [Fact]
    public void Accept_MailJob_NoLineKeptEachMarkerWithheld()
    {
        // Arrange
        ProgressLines lines = New(mailJob: true);

        // Act
        lines.Accept("ZYGGY-STEP: reading the inbox\nZYGGY-DECIDED: reply -> later, because\nZYGGY-STEP: subject 'Q4 budget'\nplain text\n", T0);

        // Assert
        new { lines.Body, lines.DecidedTotal, lines.Withheld }.Should().BeEquivalentTo(new { Body = string.Empty, DecidedTotal = 0, Withheld = 3 });
    }

    // A marker with nothing after it is no line: nothing kept, nothing counted.
    [Fact]
    public void Accept_EmptyMarker_NothingKeptNothingCounted()
    {
        // Arrange
        ProgressLines lines = New();

        // Act
        lines.Accept("ZYGGY-STEP:   \t\nZYGGY-DECIDED:", T0);

        // Assert
        new { lines.Body, lines.DecidedTotal, lines.Withheld }.Should().BeEquivalentTo(new { Body = string.Empty, DecidedTotal = 0, Withheld = 0 });
    }

    // The time of a line is the time its text was read, in UTC as HH:mm.
    [Fact]
    public void Accept_TwoTexts_EachLineCarriesItsOwnTime()
    {
        // Arrange
        ProgressLines lines = New();
        lines.Accept("ZYGGY-STEP: one", T0);

        // Act
        lines.Accept("ZYGGY-STEP: two", new DateTimeOffset(2026, 12, 7, 13, 5, 0, TimeSpan.FromHours(2)));

        // Assert
        lines.Body.Should().Be("step 10:15Z one\nstep 11:05Z two\n");
    }
}
