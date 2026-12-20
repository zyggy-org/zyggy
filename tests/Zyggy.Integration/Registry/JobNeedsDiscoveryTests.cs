using System.Text;

using Zyggy.Core.Registry;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Registry;

/// <summary>
/// Spec 70 slice 11 (AC-11, BR-11) through the real <c>zyggy discover --dry-run</c> on prepared project folders: a valid
/// <c>.claude/zyggy-needs.json</c> is published as the project's <c>job_needs</c> at full detail only; a file with an unknown kind, a
/// 41st entry or an entry of 201 characters is left out whole, with one notice.
/// </summary>
[Trait("Category", "Integration")]
public sealed class JobNeedsDiscoveryTests : IAsyncLifetime
{
    private const string ValidNeeds = "{ \"build\": [\"Agent\", \"Bash: dotnet test Zyggy.slnx\"], \"verify\": [\"Bash: dotnet test Zyggy.slnx\"] }";

    private CliHarness _harness = null!;
    private string _root = null!;

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _root = _harness.Scratch.File("projects");
        Directory.CreateDirectory(_root);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    private string NodeJsonFor(string? discoveryJson = null) =>
        _harness.WriteNodeJson(CliHarness.HomeLaptop, _harness.Bus.SenderDir, "home-laptop-needs", devRoots: [_root], discoveryJson: discoveryJson);

    private async Task SeedAsync(string name, string needs, CancellationToken ct)
    {
        ScratchProject project = await ScratchProject.CreateInAsync(_harness.Bus, _root, name, ct);
        await File.WriteAllTextAsync(Path.Combine(project.Path, ".claude", "zyggy-needs.json"), needs, ct);
    }

    private static Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> NeedsOf(string document) =>
        RegistryDocument.Parse(Encoding.UTF8.GetBytes(document)).Document!.Projects.ToDictionary(p => p.Name, p => p.JobNeeds);

    // AC-11: a valid file at full detail is published per kind, in the file's order.
    [Fact]
    public async Task Discover_ValidNeedsFullDetail_PublishesJobNeeds()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync("shop", ValidNeeds, ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["discover", "--dry-run"], NodeJsonFor(), ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        IReadOnlyDictionary<string, IReadOnlyList<string>> needs = NeedsOf(console.Stdout)["shop"];
        needs.Keys.Should().BeEquivalentTo("build", "verify");
        needs["build"].Should().Equal("Agent", "Bash: dotnet test Zyggy.slnx");
        needs["verify"].Should().Equal("Bash: dotnet test Zyggy.slnx");
    }

    // AC-11: never under names detail.
    [Fact]
    public async Task Discover_NamesDetail_PublishesNoJobNeeds()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync("shop", ValidNeeds, ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["discover", "--dry-run"], NodeJsonFor("{ \"detail\": \"names\" }"), ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        console.Stdout.Should().NotContain("job_needs");
    }

    public static TheoryData<string> BrokenFiles() => new()
    {
        "{ \"deploy\": [\"Agent\"] }",
        "{ \"build\": [" + string.Join(", ", Enumerable.Range(1, 41).Select(i => "\"Bash: tool" + i + "\"")) + "] }",
        "{ \"build\": [\"" + new string('a', 201) + "\"] }",
        "{ \"build\": [\"\"] }",
        "{ \"build\": [\"Bash: a\\u0007b\"] }",
        "not json",
    };

    // AC-11: an unknown kind, a 41st entry, an entry of 201 characters (and an empty one, a control character, a file that does not
    // parse): the whole file is left out, and discovery says so once.
    [Theory]
    [MemberData(nameof(BrokenFiles))]
    public async Task Discover_BrokenNeedsFile_LeftOutWithOneNotice(string needs)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync("shop", needs, ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["discover", "--dry-run"], NodeJsonFor(), ct: ct);

        // Assert
        new
        {
            exit,
            Published = console.Stdout.Contains("job_needs", StringComparison.Ordinal),
            Notices = console.Stderr.Split('\n').Count(l => l.StartsWith("discover: job needs left out in shop", StringComparison.Ordinal)),
        }.Should().BeEquivalentTo(new { exit = 0, Published = false, Notices = 1 }, console.Stderr);
    }
}
