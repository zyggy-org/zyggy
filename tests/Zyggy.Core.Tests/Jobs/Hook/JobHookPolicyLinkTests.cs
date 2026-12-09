using System.Text.Json;

using Zyggy.Core.Jobs.Hook;
using Zyggy.Core.Tests.Configuration;

namespace Zyggy.Core.Tests.Jobs.Hook;

/// <summary>
/// Spec 64 final review, point 2 (AC-11, AC-16): the hook's write check follows links. A folder the run directory holds as a link (a
/// symlinked <c>artifacts/</c> committed on the branch under review) is judged where it leads: a write through it is allowed only when the
/// place it reaches is inside the run directory, out of the protected paths and matched by the rule.
/// </summary>
public sealed class JobHookPolicyLinkTests : IDisposable
{
    private const string WriteOutside = "write outside the project";
    private const string NotAllowed = "not in allowed_tools";

    private readonly string _scratch = Path.Combine(Path.GetTempPath(), "zyggy-hook-links-" + Guid.NewGuid().ToString("N"));

    public JobHookPolicyLinkTests()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Path.Combine(Root, "src"));
        Directory.CreateDirectory(Path.Combine(Root, ".git"));
        Directory.CreateDirectory(Outside);
    }

    private string Root => Path.Combine(_scratch, "run");

    private string Outside => Path.Combine(_scratch, "outside");

    public void Dispose()
    {
        try
        {
            // A link is removed as a link, never followed into its target.
            foreach (var link in new DirectoryInfo(Root).EnumerateDirectories().Where(d => d.LinkTarget is not null))
            {
                link.Delete();
            }

            Directory.Delete(_scratch, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }

    // A symlinked artifacts/ (or one in a nested folder) under the review ceiling's Write(artifacts/**): where it leads decides.
    [Theory]
    [InlineData("src", "artifacts/x.cs", NotAllowed)]
    [InlineData(".git", "artifacts/config", WriteOutside)]
    [InlineData("{outside}", "artifacts/x.cs", WriteOutside)]
    public void Decide_WriteThroughALinkedArtifactsFolder_JudgedWhereTheLinkLeads(string target, string relative, string expected)
    {
        // Arrange
        string to = target == "{outside}" ? Outside : Path.Combine(Root, target);
        Assert.SkipUnless(SettingsTree.TryCreateDirectoryLink(Path.Combine(Root, "artifacts"), to), "No directory link can be created here.");

        // Act
        var decision = Decide("Write", Path.Combine(Root, relative), "Write(artifacts/**)");

        // Assert
        decision.Rule.Should().Be(expected);
    }

    // A bare Write rule: a link inside the run directory that leads out of it is still a write outside the project.
    [Fact]
    public void Decide_WriteThroughALinkLeadingOutOfTheRunDirectory_Denied()
    {
        // Arrange
        Assert.SkipUnless(SettingsTree.TryCreateDirectoryLink(Path.Combine(Root, "docs"), Outside), "No directory link can be created here.");

        // Act
        var decision = Decide("Write", Path.Combine(Root, "docs", "x.md"), "Write");

        // Assert
        decision.Rule.Should().Be(WriteOutside);
    }

    // The control: a plain artifacts/ folder, and a link that stays inside the run directory where the rule allows it.
    [Theory]
    [InlineData(null, "artifacts/review.md")]
    [InlineData("artifacts", "out/review.md")]
    public void Decide_WriteWhereTheRuleAllows_Allowed(string? linkTo, string relative)
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(Root, "artifacts"));
        if (linkTo is not null)
        {
            Assert.SkipUnless(SettingsTree.TryCreateDirectoryLink(Path.Combine(Root, "out"), Path.Combine(Root, linkTo)), "No directory link can be created here.");
        }

        // Act
        var decision = Decide("Write", Path.Combine(Root, relative), "Write(artifacts/**)", "Write(out/**)");

        // Assert
        decision.Rule.Should().BeEmpty();
    }

    private HookDecision Decide(string tool, string path, params string[] rules)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(new { file_path = path, content = "x" }));
        return new JobHookPolicy(Root, rules, OperatingSystem.IsWindows()).Decide(tool, document.RootElement, null);
    }
}
