using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 64 slice 6 (AC-12) through the real verbs, real git and a bare bus: under a mandate with <c>max_jobs_per_step</c> 4 and the
/// reports brief, build, verify, correct and a build that failed before the model of step <c>s1</c> on the bus, a verify is accepted
/// (brief and the pre-model failure are not counted) and a build after it is refused with the counts per kind.
/// </summary>
public sealed class MandateStepCapTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(T);

    private CliHarness _harness = null!;

    private string _centralJson = null!;

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _centralJson = _harness.WriteNodeJson(CliHarness.Central, _harness.Bus.SenderDir, "central");
        var registry = new RegistryDocument(CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, T.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), registry.Serialize(), "seed: home-laptop registry", CancellationToken.None);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-12: brief, build, verify, correct, (pre-model build failure), verify accepted; a sixth, build, refused naming the counts.
    [Fact]
    public async Task Submit_StepWithBriefAndPreModelFailure_VerifyAccepted_NextBuildRefusedWithCountsPerKind()
    {
        // Arrange: the seeded jobs were created three hours ago, outside the hourly cap
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = EnvelopeId.Parse(await GrantAsync(ct));
        await SeedReportAsync(mandate, "brief", 0, modelStarted: true, ct);
        await SeedReportAsync(mandate, "build", 1, modelStarted: true, ct);
        await SeedReportAsync(mandate, "verify", 2, modelStarted: true, ct);
        await SeedReportAsync(mandate, "correct", 3, modelStarted: true, ct);
        await SeedReportAsync(mandate, "build", 4, modelStarted: false, ct);
        var (verifyExit, verifyConsole) = await SubmitAsync(mandate.Value, "verify", ct);
        verifyExit.Should().Be(0, verifyConsole.Stderr);

        // Act
        var (exit, console) = await SubmitAsync(mandate.Value, "build", ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new
        {
            Exit = 3,
            Stderr = "zyggy: refused: mandate max_jobs_per_step: step 's1' has had its 4 job(s): build 1, verify 2, correct 1 (brief and runs that failed before the model are not counted)",
        });
    }

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private Task<(int Exit, VerbConsole Console)> SubmitAsync(string mandate, string kind, CancellationToken ct) =>
        _harness.RunAsync(["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", kind, "--step", "s1"], _centralJson, more: Clock, ct: ct);

    /// <summary>A verified report of home-laptop under the mandate for step s1; a pre-model failure carries neither model nor num_turns.</summary>
    private Task<SeededJob> SeedReportAsync(EnvelopeId mandate, string jobType, int minute, bool modelStarted, CancellationToken ct)
    {
        EnvelopeId job = EnvelopeId.New(T.AddHours(-3).AddMinutes(minute));
        var fields = new ReportFields(
            modelStarted ? ReportStatus.Done : ReportStatus.Failed,
            modelStarted ? null : "git_error",
            NumTurns: modelStarted ? 5 : null,
            Model: modelStarted ? "claude-test" : null,
            Mandate: mandate,
            Step: "s1",
            JobType: jobType);
        return _harness.Bus.SeedSignedReportAsync(
            CliHarness.HomeLaptop, CliHarness.Central, job, TestKeys.Acme1, _harness.Store, "## REPORT\nsummary: ok\n", created: T.AddHours(-2).AddMinutes(minute), fields: fields, ct: ct);
    }

    private async Task<string> GrantAsync(CancellationToken ct)
    {
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral(); // spec 63 slice 3: a grant needs a supervisor that can run
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", "_specs/12-booking-pool.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
                "--allowed-tools", "Read,Edit", "--max-jobs", "20", "--max-jobs-per-step", "4", "--expires", "3d",
            ],
            central,
            extraEnvironment: health,
            more: Clock,
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1];
    }
}
