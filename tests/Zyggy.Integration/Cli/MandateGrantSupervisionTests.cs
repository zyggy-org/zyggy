using Zyggy.Core.Bus;
using Zyggy.Core.Registry;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 63 slice 3 (AC-6, AC-7): <c>zyggy mandate grant</c> on Central refuses a mandate nothing would supervise — each settings cause
/// exits 3 with <c>zyggy: refused: supervision cannot run: &lt;cause&gt; — &lt;remedy&gt;</c> and leaves nothing on the bare repo — grants
/// with one warning line on each runtime cause, and grants silently when ready; through the real verb on the Central-shaped tree of
/// spec 55 with the health URL at a loopback stand-in.
/// </summary>
public sealed class MandateGrantSupervisionTests : IAsyncLifetime
{
    private const string SettingsRemedy =
        "zyggy settings set supervision.project <name> (first zyggy settings add devRoots <parent> --exclude <home folder> when no project is found)";

    private CliHarness _harness = null!;

    private StubHealthServer _ok = null!;

    private StubHealthServer _expired = null!;

    private static string MandateFolder => BusPaths.Mandates(CliHarness.Acme);

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _ok = CliHarness.StartHealth(claudeAuthOk: true);
        _expired = CliHarness.StartHealth(claudeAuthOk: false);
        var registry = new RegistryDocument(CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, DateTimeOffset.UtcNow.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), registry.Serialize(), "seed: home-laptop registry", CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        await _ok.DisposeAsync();
        await _expired.DisposeAsync();
        await _harness.DisposeAsync();
    }

    /// <summary>Each settings cause: the <c>supervision</c> object, the stop marker, the refusal line.</summary>
    public static TheoryData<string, string?, bool, string> SettingsCauses() => new()
    {
        { "disabled", "{ \"enabled\": false, \"project\": \"instance\" }", false, "zyggy: refused: supervision cannot run: supervision.enabled is false — set supervision.enabled to true in node.json and restart the node" },
        { "not-set", null, false, "zyggy: refused: supervision cannot run: supervision.project is not set — " + SettingsRemedy },
        { "not-found", "{ \"project\": \"shop\" }", false, "zyggy: refused: supervision cannot run: supervision.project shop is not a project of this machine (projects: instance) — " + SettingsRemedy },
        { "stopped", "{ \"project\": \"instance\" }", true, "zyggy: refused: supervision cannot run: stopped by the owner — zyggy supervise start" },
    };

    // AC-6
    [Theory]
    [MemberData(nameof(SettingsCauses))]
    public async Task Grant_SettingsCause_ExitThree_NothingOnTheBus(string name, string? supervision, bool stopped, string expected)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string config = _harness.WriteCentralShaped(name, supervision);
        if (stopped)
        {
            SupervisionSwitch.Stop(_harness.NodeDirOf(name), DateTimeOffset.UtcNow);
        }

        int commits = await _harness.CommitCountOnMainAsync(ct);
        string mandates = await MandatesOnMainAsync(ct);

        // Act
        var (exit, console) = await GrantAsync(config, _ok.Url, ct);

        // Assert
        new { Exit = exit, console.Stderr, Commits = await _harness.CommitCountOnMainAsync(ct), Mandates = await MandatesOnMainAsync(ct) }
            .Should().BeEquivalentTo(new { Exit = 3, Stderr = expected + "\n", Commits = commits, Mandates = mandates }, console.Stdout);
    }

    // AC-6: ready, the grant is as today — exit 0, the mandate on main, nothing on stderr.
    [Fact]
    public async Task Grant_Ready_GrantedSilently()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string config = _harness.WriteCentralShaped("ready", "{ \"project\": \"instance\" }");

        // Act
        var (exit, console) = await GrantAsync(config, _ok.Url, ct);

        // Assert
        new { Exit = exit, console.Stderr, Granted = (await MandatesOnMainAsync(ct)).Contains(IdFrom(console.Stdout), StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 0, Stderr = string.Empty, Granted = true }, console.Stdout);
    }

    /// <summary>Each runtime cause: what <c>/health</c> answers and the warning line.</summary>
    public static TheoryData<string, string> RuntimeCauses() => new()
    {
        { "down", "zyggy: warning: the supervisor cannot run now: node not answering — start the node service" },
        { "expired", "zyggy: warning: the supervisor cannot run now: claude login expired — claude auth login as the node's user" },
    };

    // AC-7
    [Theory]
    [MemberData(nameof(RuntimeCauses))]
    public async Task Grant_RuntimeCause_GrantedWithOneWarning(string health, string expected)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string config = _harness.WriteCentralShaped("runtime-" + health, "{ \"project\": \"instance\" }");
        Uri url = health == "down" ? CliHarness.ClosedHealthUrl() : _expired.Url;

        // Act
        var (exit, console) = await GrantAsync(config, url, ct);

        // Assert
        new { Exit = exit, console.Stderr, Granted = (await MandatesOnMainAsync(ct)).Contains(IdFrom(console.Stdout), StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 0, Stderr = expected + "\n", Granted = true }, console.Stdout);
    }

    private static string IdFrom(string stdout) => stdout.Split(' ', 3) is [_, var id, ..] ? id.Trim() : "(no id)";

    private Task<(int Exit, VerbConsole Console)> GrantAsync(string config, Uri health, CancellationToken ct) =>
        _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "calizr", "--goal", "Build the booking pool", "--spec", "_specs/12-booking-pool.md",
                "--spec-commit", "0123456789abcdef0123456789abcdef01234567", "--allowed-tools", "Read,Edit", "--max-jobs", "3", "--expires", "3d",
            ],
            config,
            extraEnvironment: CliHarness.HealthAt(health),
            ct: ct);

    private Task<string> MandatesOnMainAsync(CancellationToken ct) =>
        _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", MandateFolder], ct);
}
