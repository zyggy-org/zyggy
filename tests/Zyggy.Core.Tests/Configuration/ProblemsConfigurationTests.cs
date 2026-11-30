using Zyggy.Core.Configuration;

namespace Zyggy.Core.Tests.Configuration;

// Spec 48 AC-13: problems.allowedTools on Central — the tools of every problem job to a machine outside supervision.workMachines; the
// default set when absent; a list that is not one of tool rules refuses the node start.
public sealed class ProblemsConfigurationTests : IDisposable
{
    private const string Refusal = "problems.allowedTools: must be a list of tool rules (1-128 characters, no control character)";

    // 16 characters; eight of them make a 134-character rule.
    private const string A16 = "aaaaaaaaaaaaaaaa";

    private const string Minimal = """
        {
          "tenant": "acme",
          "machine": "central",
          "signWith": "acme/1",
          {extra}
          "bus": {
            "owner": "acme-org",
            "repo": "acme-bus",
            "branch": "main",
            "localPath": "{root}",
            "remote": "https://example.invalid/acme-org/acme-bus.git"
          },
          "poll": { "activeSeconds": 10, "idleSeconds": 60 },
          "secrets": { "root": null }
        }
        """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zyggy-unit", Guid.NewGuid().ToString("N"));

    public ProblemsConfigurationTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // AC-13: the default of Behavior §2, in its order.
    [Fact]
    public void Read_ProblemsAbsent_DefaultToolSet()
    {
        // Act
        NodeConfigurationResult result = Read(string.Empty);

        // Assert
        result.Configuration!.ProblemsAllowedTools.Should().Equal(
            "Read", "Grep", "Glob", "Edit", "Write", "Bash(git status)", "Bash(git diff *)", "Bash(git log *)", "Bash(dotnet build *)", "Bash(dotnet test *)", "Bash(zyggy recall *)");
    }

    // AC-13: the owner's list replaces the default.
    [Fact]
    public void Read_AllowedToolsGiven_UsedAsGiven()
    {
        // Act
        NodeConfigurationResult result = Read("\"problems\": { \"allowedTools\": [\"Read\", \"Bash(npm test *)\"] },");

        // Assert
        result.Configuration?.ProblemsAllowedTools.Should().Equal(["Read", "Bash(npm test *)"], result.ToString());
    }

    [Theory]
    [InlineData("[\"\"]")]
    [InlineData("[5]")]
    [InlineData("\"Read\"")]
    [InlineData("[\"Read\\nWrite\"]")]
    [InlineData("[\"Bash(" + A16 + A16 + A16 + A16 + A16 + A16 + A16 + A16 + ")\"]")]
    public void Read_AllowedToolsBreakTheRule_StartRefused(string value)
    {
        // Act
        NodeConfigurationResult result = Read("\"problems\": { \"allowedTools\": " + value + " },");

        // Assert
        result.ToString().Should().Be(Refusal);
    }

    private NodeConfigurationResult Read(string extra)
    {
        string path = Path.Combine(_dir, "node.json");
        File.WriteAllText(path, Minimal.Replace("{extra}", extra, StringComparison.Ordinal).Replace("{root}", _dir.Replace('\\', '/'), StringComparison.Ordinal));
        return NodeConfigurationReader.Read(path);
    }
}
