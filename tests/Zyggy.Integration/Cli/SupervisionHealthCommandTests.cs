using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Registry;
using Zyggy.Core.Supervision;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 63 slice 2 (AC-4, AC-5): on Central, <c>zyggy mandate show</c> and <c>zyggy work</c> print the supervisor's readiness as their first
/// line — <c>supervisor: ready in &lt;project&gt;</c> or <c>supervisor: cannot run: &lt;cause&gt; — &lt;remedy&gt;</c> — for each of the six
/// causes, through the real verbs on the Central-shaped tree of spec 55 with the health URL at a loopback stand-in; a laptop prints no such
/// line, and <c>zyggy work --waiting</c> is unchanged.
/// </summary>
public sealed class SupervisionHealthCommandTests : IAsyncLifetime
{
    private const string SettingsRemedy =
        "zyggy settings set supervision.project <name> (first zyggy settings add devRoots <parent> --exclude <home folder> when no project is found)";

    private CliHarness _harness = null!;

    private StubHealthServer _ok = null!;

    private StubHealthServer _expired = null!;

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _ok = CliHarness.StartHealth(claudeAuthOk: true);
        _expired = CliHarness.StartHealth(claudeAuthOk: false);
    }

    public async ValueTask DisposeAsync()
    {
        await _ok.DisposeAsync();
        await _expired.DisposeAsync();
        await _harness.DisposeAsync();
    }

    /// <summary>Each of the six causes and ready: the <c>supervision</c> object, the stop marker, what <c>/health</c> answers, the line.</summary>
    public static TheoryData<string, string?, bool, string, string> Causes() => new()
    {
        { "disabled", "{ \"enabled\": false, \"project\": \"instance\" }", false, "ok", "supervisor: cannot run: supervision.enabled is false — set supervision.enabled to true in node.json and restart the node" },
        { "not-set", null, false, "ok", "supervisor: cannot run: supervision.project is not set — " + SettingsRemedy },
        { "not-found", "{ \"project\": \"shop\" }", false, "ok", "supervisor: cannot run: supervision.project shop is not a project of this machine (projects: instance) — " + SettingsRemedy },
        { "stopped", "{ \"project\": \"instance\" }", true, "ok", "supervisor: cannot run: stopped by the owner — zyggy supervise start" },
        { "down", "{ \"project\": \"instance\" }", false, "down", "supervisor: cannot run: node not answering — start the node service" },
        { "expired", "{ \"project\": \"instance\" }", false, "expired", "supervisor: cannot run: claude login expired — claude auth login as the node's user" },
        { "ready", "{ \"project\": \"instance\" }", false, "ok", "supervisor: ready in instance" },
    };

    // AC-4
    [Theory]
    [MemberData(nameof(Causes))]
    public async Task MandateShow_OnCentral_FirstLineIsTheSupervisorLine(string name, string? supervision, bool stopped, string health, string expected)
    {
        // Arrange
        (string config, Dictionary<string, string?> env) = Central(name, supervision, stopped, health);

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "show"], config, extraEnvironment: env, ct: TestContext.Current.CancellationToken);

        // Assert
        (exit, console.Stdout).Should().Be((0, expected + "\nno mandates\n"), console.Stderr);
    }

    // AC-5
    [Theory]
    [MemberData(nameof(Causes))]
    public async Task Work_OnCentral_FirstLineIsTheSupervisorLine(string name, string? supervision, bool stopped, string health, string expected)
    {
        // Arrange
        (string config, Dictionary<string, string?> env) = Central(name, supervision, stopped, health);

        // Act
        var (exit, console) = await _harness.RunAsync(["work"], config, extraEnvironment: env, ct: TestContext.Current.CancellationToken);

        // Assert
        string[] lines = console.Stdout.Split('\n');
        (exit, lines[0], lines[1].StartsWith("work as of ", StringComparison.Ordinal)).Should().Be((0, expected, true), console.Stdout + console.Stderr);
    }

    // AC-4: spec 63 "A scan that fails in a verb counts as cause 3 with (projects: scan failed)". The real scanner turns an unreadable
    // root into a notice, so the failure is made at the scanner's registration.
    [Fact]
    public async Task MandateShow_ScanFails_ProjectNotFoundWithScanFailed()
    {
        // Arrange
        (string config, Dictionary<string, string?> env) = Central("scan-fails", "{ \"project\": \"instance\" }", false, "ok");

        // Act
        var (exit, console) = await _harness.RunAsync(
            ["mandate", "show"], config, extraEnvironment: env, more: s => s.AddSingleton<DiscoveryScanner>(_ => throw new IOException("disk")), ct: TestContext.Current.CancellationToken);

        // Assert
        (exit, console.Stdout).Should().Be((0, "supervisor: cannot run: supervision.project instance is not a project of this machine (projects: scan failed) — " + SettingsRemedy + "\nno mandates\n"), console.Stderr);
    }

    // AC-4: a health URL that is not loopback is never requested; the verb says the node does not answer.
    [Fact]
    public async Task MandateShow_NonLoopbackHealthUrl_NodeNotAnswering()
    {
        // Arrange
        string config = _harness.WriteCentralShaped("foreign-url", "{ \"project\": \"instance\" }");
        var env = new Dictionary<string, string?> { ["ZYGGY_HEALTH_URL"] = "http://example.invalid:4711/health" };

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "show"], config, extraEnvironment: env, ct: TestContext.Current.CancellationToken);

        // Assert
        (exit, console.Stdout).Should().Be((0, "supervisor: cannot run: node not answering — start the node service\nno mandates\n"), console.Stderr);
    }

    // AC-4
    [Fact]
    public async Task MandateShow_OnALaptop_NoSupervisorLine()
    {
        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "show"], _harness.HomeLaptopNodeJson, extraEnvironment: CliHarness.HealthAt(_ok.Url), ct: TestContext.Current.CancellationToken);

        // Assert
        (exit, console.Stdout).Should().Be((0, "no mandates\n"), console.Stderr);
    }

    // AC-5
    [Fact]
    public async Task Work_OnALaptop_NoSupervisorLine()
    {
        // Act
        var (exit, console) = await _harness.RunAsync(["work"], _harness.HomeLaptopNodeJson, extraEnvironment: CliHarness.HealthAt(_ok.Url), ct: TestContext.Current.CancellationToken);

        // Assert
        (exit, console.Stdout.StartsWith("work as of ", StringComparison.Ordinal)).Should().Be((0, true), console.Stdout);
    }

    // AC-5
    [Fact]
    public async Task WorkWaiting_OnCentral_Unchanged()
    {
        // Arrange
        (string config, Dictionary<string, string?> env) = Central("waiting", null, false, "ok");

        // Act
        var (exit, console) = await _harness.RunAsync(["work", "--waiting"], config, extraEnvironment: env, ct: TestContext.Current.CancellationToken);

        // Assert
        (exit, console.Stdout).Should().Be((0, "nothing waits for you\n"), console.Stderr);
    }

    private (string Config, Dictionary<string, string?> Env) Central(string name, string? supervision, bool stopped, string health)
    {
        string config = _harness.WriteCentralShaped(name, supervision);
        if (stopped)
        {
            SupervisionSwitch.Stop(_harness.NodeDirOf(name), DateTimeOffset.UtcNow);
        }

        Uri url = health switch
        {
            "ok" => _ok.Url,
            "expired" => _expired.Url,
            _ => CliHarness.ClosedHealthUrl(),
        };
        return (config, CliHarness.HealthAt(url));
    }
}
