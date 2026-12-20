using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 70 slice 9 (AC-14) through <c>zyggy submit --mandate</c>, real git and a bare bus: a <c>merge</c> job is left out of the step's
/// cap (a step at its cap still takes one, and the cap's refusal no longer lists <c>merge</c>) and still counts toward <c>max_jobs</c>.
/// The node's intake runs the same check; its count is proven by the unit rows of <c>MandateRules</c>.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SupervisorStepCapTests : IAsyncLifetime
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

    // AC-14: build and verify reached the cap of 2: a merge job is still taken.
    [Fact]
    public async Task Submit_MergeForAStepAtItsCap_Accepted()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = EnvelopeId.Parse(await GrantAsync(maxJobs: 10, ct));
        await SeedReportAsync(mandate, "build", 1, ct);
        await SeedReportAsync(mandate, "verify", 2, ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate.Value, "merge", ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
    }

    // AC-14: a merged step at its cap refuses a build naming build and verify only: the merge is not in the line.
    [Fact]
    public async Task Submit_BuildAfterMergeAtTheCap_RefusedWithoutMergeInTheLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = EnvelopeId.Parse(await GrantAsync(maxJobs: 10, ct));
        await SeedReportAsync(mandate, "build", 1, ct);
        await SeedReportAsync(mandate, "verify", 2, ct);
        await SeedReportAsync(mandate, "merge", 3, ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate.Value, "build", ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new
        {
            Exit = 3,
            Stderr = "zyggy: refused: mandate max_jobs_per_step: step 's1' has had its 2 job(s): build 1, verify 1 (brief and runs that failed before the model are not counted)",
        });
    }

    // AC-14: the merge still counts toward max_jobs: with build, verify and merge on a mandate of 3 jobs, the next merge is refused there.
    [Fact]
    public async Task Submit_MergeWhenTheTotalIsReached_RefusedByMaxJobs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = EnvelopeId.Parse(await GrantAsync(maxJobs: 3, ct));
        await SeedReportAsync(mandate, "build", 1, ct);
        await SeedReportAsync(mandate, "verify", 2, ct);
        await SeedReportAsync(mandate, "merge", 3, ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate.Value, "merge", ct);

        // Assert
        new { Exit = exit, Refused = console.Stderr.Contains("mandate max_jobs:", StringComparison.Ordinal) || console.Stderr.Contains("exhausted", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 3, Refused = true }, console.Stderr);
    }

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private Task<(int Exit, VerbConsole Console)> SubmitAsync(string mandate, string kind, CancellationToken ct) =>
        _harness.RunAsync(["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", kind, "--step", "s1"], _centralJson, more: Clock, ct: ct);

    private Task<SeededJob> SeedReportAsync(EnvelopeId mandate, string jobType, int minute, CancellationToken ct)
    {
        EnvelopeId job = EnvelopeId.New(T.AddHours(-3).AddMinutes(minute));
        var fields = new ReportFields(ReportStatus.Done, null, NumTurns: 5, Model: "claude-test", Mandate: mandate, Step: "s1", JobType: jobType);
        return _harness.Bus.SeedSignedReportAsync(
            CliHarness.HomeLaptop, CliHarness.Central, job, TestKeys.Acme1, _harness.Store, "## REPORT\nsummary: ok\n", created: T.AddHours(-2).AddMinutes(minute), fields: fields, ct: ct);
    }

    private async Task<string> GrantAsync(int maxJobs, CancellationToken ct)
    {
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral();
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", "_specs/12-booking-pool.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
                "--allowed-tools", "Read,Edit", "--max-jobs", maxJobs.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--max-jobs-per-step", "2", "--expires", "3d", "--grant", "accept", "--grant", "merge",
            ],
            central,
            extraEnvironment: health,
            more: Clock,
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1];
    }
}
