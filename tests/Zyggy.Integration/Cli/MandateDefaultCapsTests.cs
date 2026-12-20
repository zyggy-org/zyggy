using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 67 slice 12 (AC-16) through the real <c>zyggy mandate grant</c>, real git and a bare bus: a grant without the two cap options
/// signs 30 jobs per hour and 8 per step into the mandate, and <c>zyggy mandate show</c> prints them; a grant that names 6 and 4 keeps
/// exactly those.
/// </summary>
public sealed class MandateDefaultCapsTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(T);

    private CliHarness _harness = null!;

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        var registry = new RegistryDocument(CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, T.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), registry.Serialize(), "seed: home-laptop registry", CancellationToken.None);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-16: a grant without --max-jobs-per-hour and --max-jobs-per-step carries 30 and 8 in the signed mandate, and says so.
    [Fact]
    public async Task Grant_WithoutCapOptions_SignedMandateCarriesThirtyAndEight()
    {
        // Act
        var ct = TestContext.Current.CancellationToken;
        var (id, stdout) = await GrantAsync([], ct);

        // Assert
        Model mandate = await _harness.ParseOnMainAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(CliHarness.Acme), EnvelopeId.Parse(id)), ct);
        new { mandate.Mandate!.MaxJobsPerHour, mandate.Mandate.MaxJobsPerStep, Printed = stdout.Contains("  per hour: 30  per step: 8\n", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { MaxJobsPerHour = 30, MaxJobsPerStep = 8, Printed = true }, stdout);
    }

    // AC-16: caps written in a mandate are kept as written (a mandate signed with 6 and 4 stays 6 and 4).
    [Fact]
    public async Task Grant_WithSixAndFour_SignedMandateKeepsThem()
    {
        // Act
        var ct = TestContext.Current.CancellationToken;
        var (id, _) = await GrantAsync(["--max-jobs-per-hour", "6", "--max-jobs-per-step", "4"], ct);

        // Assert
        Model mandate = await _harness.ParseOnMainAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(CliHarness.Acme), EnvelopeId.Parse(id)), ct);
        (mandate.Mandate!.MaxJobsPerHour, mandate.Mandate.MaxJobsPerStep).Should().Be((6, 4));
    }

    // AC-16: the check as the spec writes it — a grant without the options, then `zyggy mandate show` names the caps beside the jobs used.
    [Fact]
    public async Task Show_AfterGrantWithoutCapOptions_PrintsThirtyPerHourAndEightPerStep()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (id, _) = await GrantAsync([], ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "show"], _harness.HomeLaptopNodeJson, more: Clock, ct: ct);

        // Assert
        // Spec 70 BR-11: the recorded "not covered" lines follow (MandateGrantToolsTests); the first two lines are this test's.
        new { exit, Starts = console.Stdout.StartsWith(id + "  home-laptop  shop  active  jobs 0/20  per hour: 30  per step: 8  3d 0h left  Build the booking pool\n  branches: (none)\n", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { exit = 0, Starts = true }, console.Stdout + console.Stderr);
    }

    // AC-16: the grant's help names the new defaults beside each cap option.
    [Fact]
    public async Task GrantHelp_CapOptions_NameThirtyAndEight()
    {
        // Act
        var ct = TestContext.Current.CancellationToken;
        var (_, console) = await _harness.RunAsync(["mandate", "grant", "--help"], _harness.CentralNodeJson, more: Clock, ct: ct);

        // Assert
        console.Stdout.Should().Contain("1-60 (30 when absent).").And.Contain("1-20 (8 when absent).");
    }

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private async Task<(string Id, string Stdout)> GrantAsync(string[] caps, CancellationToken ct)
    {
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral();
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--allowed-tools", "Read,Edit", "--max-jobs", "20", "--expires", "3d", .. caps,
            ],
            central,
            extraEnvironment: health,
            more: Clock,
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        return (console.Stdout.Split(' ', 3)[1], console.Stdout);
    }
}
