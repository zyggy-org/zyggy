using System.Text;

using Zyggy.Core.Bus;
using Zyggy.Core.Registry;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Registry;

/// <summary>
/// Spec 67 slice 10 (AC-14, BR-13, O8): discovery publishes the walls it can see per project (<c>ask-rule</c>, <c>no-origin</c>) as the
/// list <c>walls</c>, ids only, at every detail level and on a work machine alike; <c>zyggy submit</c> notes them and still submits;
/// <c>zyggy walls</c> prints the shipped list.
/// </summary>
[Trait("Category", "Integration")]
public sealed class KnownWallsTests : IAsyncLifetime
{
    private const string AskRuleText = "Bash(rm -rf secret-place-zq7)";

    private CliHarness _harness = null!;
    private string _root = null!;

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _root = _harness.Scratch.File("projects");
        Directory.CreateDirectory(_root);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // Three projects: "asking" has an ask rule in .claude/settings.json and an origin; "local-ask" has one in settings.local.json and
    // no origin; "plain" has an origin and only an allow rule.
    private async Task SeedAsync(CancellationToken ct)
    {
        ScratchProject asking = await ScratchProject.CreateInAsync(_harness.Bus, _root, "asking", ct);
        await File.WriteAllTextAsync(Path.Combine(asking.Path, ".claude", "settings.json"), "{ \"permissions\": { \"ask\": [\"" + AskRuleText + "\"] } }", ct);
        await _harness.Bus.RunGitAsync(asking.Path, ["remote", "add", "origin", _harness.Bus.BareDir], ct);

        ScratchProject local = await ScratchProject.CreateInAsync(_harness.Bus, _root, "local-ask", ct);
        await File.WriteAllTextAsync(Path.Combine(local.Path, ".claude", "settings.local.json"), "{ \"permissions\": { \"ask\": [\"WebFetch\"] } }", ct);

        ScratchProject plain = await ScratchProject.CreateInAsync(_harness.Bus, _root, "plain", ct);
        await File.WriteAllTextAsync(Path.Combine(plain.Path, ".claude", "settings.json"), "{ \"permissions\": { \"allow\": [\"Read\"], \"ask\": [] } }", ct);
        await _harness.Bus.RunGitAsync(plain.Path, ["remote", "add", "origin", _harness.Bus.BareDir], ct);
    }

    // The sender checkout, Central's, so the published registry is the file Central's submit reads.
    private string NodeJsonFor(string? discoveryJson = null, string name = "home-laptop-walls") =>
        _harness.WriteNodeJson(CliHarness.HomeLaptop, _harness.Bus.SenderDir, name, devRoots: [_root], discoveryJson: discoveryJson);

    private static Dictionary<string, string?> NoNode()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return new() { ["ZYGGY_HEALTH_URL"] = $"http://127.0.0.1:{port}/health" };
    }

    private static Dictionary<string, IReadOnlyList<string>> WallsOf(string document) =>
        RegistryDocument.Parse(Encoding.UTF8.GetBytes(document)).Document!.Projects.ToDictionary(p => p.Name, p => p.Walls);

    // AC-14: full detail publishes the ids, in name order, and no rule text.
    [Fact]
    public async Task Discover_FullDetail_PublishesWallIdsWithoutRuleText()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["discover", "--dry-run"], NodeJsonFor(), ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Dictionary<string, IReadOnlyList<string>> walls = WallsOf(console.Stdout);
        walls["asking"].Should().Equal("ask-rule");
        walls["local-ask"].Should().Equal("ask-rule", "no-origin");
        walls["plain"].Should().BeEmpty();
        console.Stdout.Should().NotContain("secret-place-zq7").And.NotContain("WebFetch");
    }

    // AC-14: under names detail the walls are still written.
    [Fact]
    public async Task Discover_NamesDetail_StillPublishesWalls()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["discover", "--dry-run"], NodeJsonFor("{ \"detail\": \"names\" }"), ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Dictionary<string, IReadOnlyList<string>> walls = WallsOf(console.Stdout);
        walls["asking"].Should().Equal("ask-rule");
        walls["local-ask"].Should().Equal("ask-rule", "no-origin");
        console.Stdout.Should().NotContain("secret-place-zq7");
    }

    // AC-14, O8: a work machine publishes its walls exactly as another machine.
    [Fact]
    public async Task Discover_WorkMachine_PublishesSameWalls()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync(ct);
        string nodeJson = _harness.WriteNodeJson(CliHarness.WorkLaptop, _harness.Bus.SenderDir, "work-laptop-walls", devRoots: [_root]);

        // Act
        var (exit, console) = await _harness.RunAsync(["discover", "--dry-run"], nodeJson, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Dictionary<string, IReadOnlyList<string>> walls = WallsOf(console.Stdout);
        walls["asking"].Should().Equal("ask-rule");
        walls["local-ask"].Should().Equal("ask-rule", "no-origin");
    }

    // AC-14: an ask rule only in user-level settings publishes nothing.
    [Fact]
    public async Task Discover_AskRuleOnlyAtUserLevel_PublishesNoWall()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        ScratchProject plain = await ScratchProject.CreateInAsync(_harness.Bus, _root, "plain", ct);
        await _harness.Bus.RunGitAsync(plain.Path, ["remote", "add", "origin", _harness.Bus.BareDir], ct);
        string home = _harness.Scratch.File("home");
        Directory.CreateDirectory(Path.Combine(home, ".claude"));
        await File.WriteAllTextAsync(Path.Combine(home, ".claude", "settings.json"), "{ \"permissions\": { \"ask\": [\"Bash\"] } }", ct);
        var environment = new Dictionary<string, string?> { ["HOME"] = home, ["USERPROFILE"] = home };

        // Act
        var (exit, console) = await _harness.RunAsync(["discover", "--dry-run"], NodeJsonFor(), extraEnvironment: environment, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        WallsOf(console.Stdout)["plain"].Should().BeEmpty();
        console.Stdout.Should().NotContain("walls");
    }

    // AC-14: the published registry on the bus carries the list, and submit notes each wall and still submits.
    [Fact]
    public async Task Submit_ProjectWithWalls_NotesEachWallAndSubmits()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync(ct);
        (await _harness.RunAsync(["discover"], NodeJsonFor(), extraEnvironment: NoNode(), ct: ct)).Exit.Should().Be(0);
        string registry = Encoding.UTF8.GetString(await _harness.Bus.ShowBytesAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), ct));
        registry.Should().NotContain("secret-place-zq7");

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", "local-ask", "Fix the build."], _harness.CentralNodeJson, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        console.Stdout.Should().StartWith("submitted ");
        string[] notes = console.Stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        notes.Should().HaveCount(2);
        notes[0].Should().StartWith("zyggy: wall ask-rule on local-ask: ").And.Contain(". Fix: ");
        notes[1].Should().StartWith("zyggy: wall no-origin on local-ask: ").And.Contain(". Fix: ");
    }

    // AC-14: a project given by its path is matched by the path the registry publishes.
    [Fact]
    public async Task Submit_ProjectByPath_NotesItsWalls()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync(ct);
        (await _harness.RunAsync(["discover"], NodeJsonFor(), extraEnvironment: NoNode(), ct: ct)).Exit.Should().Be(0);

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", Path.Combine(_root, "asking"), "Fix the build."], _harness.CentralNodeJson, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        console.Stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().ContainSingle()
            .Which.Should().StartWith("zyggy: wall ask-rule on asking: ");
    }

    // AC-14: a project the target's registry does not list gets no note and is still sent.
    [Fact]
    public async Task Submit_ProjectNotInRegistry_NoNoteAndSubmits()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync(ct);
        (await _harness.RunAsync(["discover"], NodeJsonFor(), extraEnvironment: NoNode(), ct: ct)).Exit.Should().Be(0);

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", "elsewhere", "Fix the build."], _harness.CentralNodeJson, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        console.Stdout.Should().StartWith("submitted ");
        console.Stderr.Should().NotContain("wall");
    }

    // AC-14: a project without walls gets no note.
    [Fact]
    public async Task Submit_ProjectWithoutWalls_NoNote()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync(ct);
        (await _harness.RunAsync(["discover"], NodeJsonFor(), extraEnvironment: NoNode(), ct: ct)).Exit.Should().Be(0);

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", "plain", "Fix the build."], _harness.CentralNodeJson, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        console.Stderr.Should().NotContain("wall");
    }

    // AC-14: zyggy walls prints the shipped list, the detected ones and those without detection.
    [Fact]
    public async Task Walls_Verb_PrintsEveryKnownWall()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        var (exit, console) = await _harness.RunAsync(["walls"], _harness.CentralNodeJson, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        string[] lines = console.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.Select(l => l.Split(':')[0]).Should().Equal(KnownWalls.All.Select(w => w.Id));
        KnownWalls.All.Select(w => w.Id).Should().Contain(["ask-rule", "no-origin", "task-tool-name", "root-needed", "outside-project", "dev-guard"]);
        lines.Should().OnlyContain(l => l.Contains(" Fix: ", StringComparison.Ordinal));
    }
}
