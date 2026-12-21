using Zyggy.Core.Bus;

namespace Zyggy.Core.Tests.Bus;

/// <summary>Spec 70 slice 11 (AC-12, BR-11, D8): the templates' calls and the published needs judged with the hook's policy; the record's bound.</summary>
public sealed class MandateToolCheckTests
{
    private static readonly Dictionary<string, IReadOnlyList<string>> None = new(StringComparer.Ordinal);

    [Fact]
    public void Missing_ReadOnlyCeiling_EveryTemplateCallInOrder()
    {
        // Act
        IReadOnlyList<string> missing = MandateToolCheck.Missing(["Read"], "_specs/a.md", "0123456789abcdef0123456789abcdef01234567", None);

        // Assert
        missing.Should().Equal(
            "build: Bash: git show <commit>:<path>", "build: Bash: git add -A", "build: Bash: git commit -m x", "build: Edit", "build: Write",
            "prove: Bash: git show <commit>:<path>", "prove: Bash: git add -A", "prove: Bash: git commit -m x", "prove: Edit", "prove: Write",
            "verify: Bash: git show <commit>:<path>",
            "correct: Bash: git show <commit>:<path>", "correct: Bash: git add -A", "correct: Bash: git commit -m x", "correct: Edit", "correct: Write");
    }

    [Fact]
    public void Missing_EditWithPathRule_CountsAsARule()
    {
        // Act
        IReadOnlyList<string> missing = MandateToolCheck.Missing(["Bash(git *)", "Edit(src/**)", "Write(src/**)"], null, null, None);

        // Assert
        missing.Should().BeEmpty();
    }

    [Fact]
    public void Missing_PublishedNeedRepeatingATemplateCall_ListedOnce()
    {
        // Arrange
        var needs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["verify"] = ["Agent", "Agent"] };

        // Act
        IReadOnlyList<string> missing = MandateToolCheck.Missing(["Bash(git *)", "Edit", "Write"], null, null, needs);

        // Assert
        missing.Should().Equal("verify: Agent");
    }

    [Fact]
    public void Missing_NetworkProgramUnderBareBash_JudgedAsTheHookDoes()
    {
        // Arrange
        var needs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["build"] = ["Bash: curl https://example.org", "PowerShell: dotnet test"] };

        // Act
        IReadOnlyList<string> missing = MandateToolCheck.Missing(["Bash", "Edit", "Write"], null, null, needs);

        // Assert
        missing.Should().Equal("build: Bash: curl https://example.org", "build: PowerShell: dotnet test");
    }

    [Theory]
    [InlineData(40, 40, "e40")]
    [InlineData(41, 40, "and 2 more")]
    [InlineData(45, 40, "and 6 more")]
    [InlineData(3, 3, "e3")]
    public void Recorded_Bound(int count, int recorded, string last)
    {
        // Act
        IReadOnlyList<string> result = MandateToolCheck.Recorded([.. Enumerable.Range(1, count).Select(i => "e" + i)]);

        // Assert
        (result.Count, result[^1]).Should().Be((recorded, last));
    }
}
