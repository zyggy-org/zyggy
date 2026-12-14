using Zyggy.Core.Envelope;

namespace Zyggy.Core.Tests.Envelope;

/// <summary>Spec 67 BR-9 (AC-9): the titled branch name of a worktree job without <c>--branch</c>.</summary>
public sealed class JobBranchRulesTests
{
    private const string Id = "01M9T1FR1FZFHQ9Z9FXP77TCGB";

    // AC-9: unit rows — accents and symbols, leading and trailing '-', a cut ending in '-', a title empty after the rule.
    [Theory]
    [InlineData("Fix the login", "zyggy/fix-the-login-" + Id)]
    [InlineData("Café: déjà vu!", "zyggy/caf-d-j-vu-" + Id)]
    [InlineData("  --Add   reminders--  ", "zyggy/add-reminders-" + Id)]
    [InlineData("build reminders", "zyggy/build-reminders-" + Id)]
    [InlineData("abcdefghij abcdefghij abcdefghij abcdef xyz", "zyggy/abcdefghij-abcdefghij-abcdefghij-abcdef-" + Id)]
    [InlineData("abcdefghij abcdefghij abcdefghij abcdefg xyz", "zyggy/abcdefghij-abcdefghij-abcdefghij-abcdefg-" + Id)]
    [InlineData("éèà !?", "zyggy/" + Id)]
    [InlineData("", "zyggy/" + Id)]
    [InlineData(null, "zyggy/" + Id)]
    public void JobBranch_Title_FollowsTheRule(string? title, string expected)
    {
        // Act
        string branch = JobBranchRules.JobBranch(Id, title);

        // Assert
        branch.Should().Be(expected);
    }

    // AC-9: the title is the description, else under a mandate the step label; neither gives none.
    [Theory]
    [InlineData("Fix the login", "build reminders", "Fix the login")]
    [InlineData(null, "build reminders", "build reminders")]
    [InlineData("", "build reminders", "build reminders")]
    [InlineData(null, null, null)]
    public void TitleOf_DescriptionThenStep(string? description, string? step, string? expected)
    {
        // Act
        string? title = JobBranchRules.TitleOf(description, step);

        // Assert
        title.Should().Be(expected);
    }

    // AC-9: finding a branch by id — zyggy/<id> or zyggy/<anything>-<id>, nothing else.
    [Theory]
    [InlineData("zyggy/" + Id, true)]
    [InlineData("zyggy/fix-the-login-" + Id, true)]
    [InlineData("zyggy/x" + Id, false)]
    [InlineData("zyggy/-" + Id, false)]
    [InlineData("zyggy/a/b-" + Id, false)]
    [InlineData("other/fix-" + Id, false)]
    [InlineData("zyggy/fix-" + Id + "-2", false)]
    public void IsBranchOf_Name_MatchesOnlyTheJobsShapes(string name, bool expected)
    {
        // Act
        bool matches = JobBranchRules.IsBranchOf(name, Id);

        // Assert
        matches.Should().Be(expected);
    }
}
