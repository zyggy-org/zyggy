using Zyggy.Core.Configuration;

namespace Zyggy.Core.Tests.Configuration;

// Spec 48 AC-7: recall.reach on Central — relative folders under the principal, never inbox/, auto/, .dream/ or archive/; a bad entry
// refuses the node start; a relative folder that does not exist yet is accepted.
public sealed class RecallReachConfigurationTests : IDisposable
{
    private const string Refusal = "recall.reach: must be a list of folders relative to the principal, never inbox/, auto/, .dream/ or archive/";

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

    public RecallReachConfigurationTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Read_RecallAbsent_BusinessAndPrivateProblems()
    {
        // Act
        NodeConfigurationResult result = Read(string.Empty);

        // Assert
        result.Configuration!.RecallReach.Should().Equal("business/", "private/problems/");
    }

    [Fact]
    public void Read_RelativeEntriesOneNotThereYet_Accepted()
    {
        // Act
        NodeConfigurationResult result = Read("\"recall\": { \"reach\": [\"business/\", \"private/later/\", \"daily\"] },");

        // Assert
        result.Configuration?.RecallReach.Should().Equal(["business/", "private/later/", "daily"], result.ToString());
    }

    [Theory]
    [InlineData("[\"/srv/memory/acme/alice/business\"]")]
    [InlineData("[\"C:/memory/business\"]")]
    [InlineData("[\"business/../private\"]")]
    [InlineData("[\"..\"]")]
    [InlineData("[\"inbox/\"]")]
    [InlineData("[\"auto\"]")]
    [InlineData("[\".dream/\"]")]
    [InlineData("[\"archive/zyggy\"]")]
    [InlineData("[\"./inbox\"]")]
    [InlineData("[\".\"]")]
    [InlineData("[\"\"]")]
    [InlineData("[5]")]
    [InlineData("\"business/\"")]
    public void Read_ReachEntryBreaksTheRule_StartRefused(string value)
    {
        // Act
        NodeConfigurationResult result = Read("\"recall\": { \"reach\": " + value + " },");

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
