using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Registry;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 70 slice 2 (AC-2) through the real verbs, real git and a bare bus: <c>zyggy submit --mandate … --kind prove</c> writes a job with
/// <c>job_type: prove</c>, the mandate's tools and the rendered <c>prove.md</c>; the build and correct bodies are build only; a prove
/// job counts toward the step cap and the cap's refusal lists <c>prove</c>; the verb's usage line names the kind.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MandateProveSubmitTests : IAsyncLifetime
{
    private const string Spec = "_specs/12-booking-pool.md";

    private const string SpecCommit = "0123456789abcdef0123456789abcdef01234567";

    private const string Feature = "feature/x";

    private const string BuildOnly = "do not run the project's slow proof (a mutation check, the gates of the whole feature, a walk-through): the prove job runs it";

    private static readonly DateTimeOffset T = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] MandateTools = ["Read", "Edit", "Bash(dotnet *)"];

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

    // AC-2: the prove job carries job_type prove, the mandate's tools and the rendered prove.md.
    [Fact]
    public async Task SubmitProve_UnderMandate_JobTypeProve_MandatesTools_BodyIsTheProveTemplate()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync("Read,Edit,Bash(dotnet *)", "4", ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate, "prove", "s1", [], ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Model job = await _harness.ParseOnMainAsync(PathFrom(console.Stdout), ct);
        new { Tools = job.Job!.AllowedTools, job.Job.JobType, Body = job.BodyText }
            .Should().BeEquivalentTo(
                new { Tools = MandateTools, JobType = (string?)"prove", Body = MandateJobTemplates.Render(MandateJobKind.Prove, Spec, SpecCommit, "s1", null) },
                o => o.WithStrictOrdering(),
                console.Stdout);
    }

    // AC-2: the prove body holds the background and ten-minute sentence and "never production code"; build and correct are build only.
    [Fact]
    public void Templates_BuildAndCorrectAreBuildOnly_ProveRunsTheProofInTheBackground()
    {
        // Act
        var bodies = new
        {
            Build = MandateJobTemplates.Render(MandateJobKind.Build, Spec, SpecCommit, "s1", null),
            Correct = MandateJobTemplates.Render(MandateJobKind.Correct, Spec, SpecCommit, "s1", EnvelopeId.New(T)),
            Prove = MandateJobTemplates.Render(MandateJobKind.Prove, Spec, SpecCommit, "s1", null),
        };

        // Assert
        new
        {
            Build = bodies.Build.Contains(BuildOnly, StringComparison.Ordinal),
            Correct = bodies.Correct.Contains(BuildOnly, StringComparison.Ordinal),
            Background = bodies.Prove.Contains("in the background and write a `ZYGGY-STEP` line at least every ten minutes", StringComparison.Ordinal),
            NeverProduction = bodies.Prove.Contains("never production code", StringComparison.Ordinal),
            ProveNotBuildOnly = bodies.Prove.Contains(BuildOnly, StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Build = true, Correct = true, Background = true, NeverProduction = true, ProveNotBuildOnly = false }, bodies.ToString());
    }

    // AC-2: a prove job counts toward the step cap, and the refusal lists prove after build.
    [Fact]
    public async Task Submit_StepWithBuildAndProve_CapTwo_NextRefusedListingProve()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = EnvelopeId.Parse(await GrantAsync("Read,Edit", "2", ct));
        await SeedReportAsync(mandate, "build", 1, ct);
        await SeedReportAsync(mandate, "prove", 2, ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate.Value, "verify", "s1", [], ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new
        {
            Exit = 3,
            Stderr = "zyggy: refused: mandate max_jobs_per_step: step 's1' has had its 2 job(s): build 1, prove 1 (brief and runs that failed before the model are not counted)",
        });
    }

    // AC-2: the usage line names the kind prove.
    [Fact]
    public async Task Submit_UnderMandateWithoutKind_UsageLineNamesProve()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync("Read,Edit", "4", ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--mandate", mandate, "--step", "s1"], _centralJson, more: Clock, ct: ct);

        // Assert
        new { Exit = exit, Prove = console.Stderr.Contains("--kind brief|build|prove|verify|correct|merge|release|deploy|review", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 2, Prove = true }, console.Stderr);
    }

    // AC-2: a Node round trip of a prove job: it runs in a worktree on the step's branch, its evidence commit lands on that branch, and
    // its report is done with job_type prove.
    [Fact]
    public async Task RoundTrip_ProveJob_RunsOnTheStepsBranch_EvidencePushedThere_ReportDoneJobTypeProve()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using WorktreeProject project = await WorktreeProject.CreateAsync(_harness.Bus, ct);
        await project.AddBranchAsync(Feature, ct);
        string? before = await project.ResolveAsync(project.OriginDir, "refs/heads/" + Feature, ct);
        await using ServiceProvider laptop = await LaptopAsync(project, ct);
        string mandate = await GrantAsync("Read,Edit", "4", ct, ["--branch", Feature], realTime: true); // the node host runs on the real clock
        var (submitted, submit) = await _harness.RunAsync(
            ["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", "prove", "--step", "s1"], _harness.CentralNodeJson, ct: ct);
        submitted.Should().Be(0, submit.Stderr);

        // Act
        (await laptop.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();
        (await laptop.GetRequiredService<BusListener>().ProcessOnceAsync(ct)).Should().Be(1);

        // Assert
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", BusPaths.Reports(CliHarness.Acme, CliHarness.HomeLaptop)], ct);
        string reportPath = listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Single(p => p.EndsWith(".md", StringComparison.Ordinal));
        Model report = await _harness.ParseOnMainAsync(reportPath, ct);
        string? after = await project.ResolveAsync(project.OriginDir, "refs/heads/" + Feature, ct);
        string evidence = await project.OriginGitAsync(["show", Feature + ":src/evidence.md"], ct);
        new { report.Report!.Status, report.Report.JobType, report.Report.Step, Moved = after != before, Evidence = evidence.Trim() }
            .Should().BeEquivalentTo(new { Status = ReportStatus.Done, JobType = (string?)"prove", Step = (string?)"s1", Moved = true, Evidence = "mutation 90%" }, report.BodyText);
    }

    private async Task<ServiceProvider> LaptopAsync(WorktreeProject project, CancellationToken ct)
    {
        var environment = new Dictionary<string, string>
        {
            ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "done",
            ["ZYGGY_FAKE_CLAUDE_EDITS"] = "+src/evidence.md\tmutation 90%",
        };
        NodeConfiguration configuration = TestHost.NodeConfigurationFor(_harness.Bus, CliHarness.HomeLaptop);
        ServiceProvider services = TestHost.BuildRunnerListener(_harness.Bus, CliHarness.HomeLaptop, _harness.Store, FakeClaude.ExecutablePath, configuration, o =>
        {
            o.NodeDir = project.NodeDir;
            o.TimeoutOverride = TimeSpan.FromSeconds(60);
            o.ModelEnvironment = environment;
        });
        services.GetRequiredService<RegistrySnapshot>().Replace(new RegistryDocument(
            CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, DateTimeOffset.UtcNow, null, null, [new RegistryProject("shop", project.Path.Replace('\\', '/'), "main", [], [], null)]));
        (await services.GetRequiredService<BusListener>().StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        return services;
    }

    private static string PathFrom(string stdout) => stdout.Split('(', ')')[1];

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private Task<(int Exit, VerbConsole Console)> SubmitAsync(string mandate, string kind, string step, string[] more, CancellationToken ct) =>
        _harness.RunAsync(["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", kind, "--step", step, .. more], _centralJson, more: Clock, ct: ct);

    private Task<SeededJob> SeedReportAsync(EnvelopeId mandate, string jobType, int minute, CancellationToken ct)
    {
        EnvelopeId job = EnvelopeId.New(T.AddHours(-3).AddMinutes(minute));
        var fields = new ReportFields(ReportStatus.Done, null, NumTurns: 5, Model: "claude-test", Mandate: mandate, Step: "s1", JobType: jobType);
        return _harness.Bus.SeedSignedReportAsync(
            CliHarness.HomeLaptop, CliHarness.Central, job, TestKeys.Acme1, _harness.Store, "## REPORT\nsummary: ok\n", created: T.AddHours(-2).AddMinutes(minute), fields: fields, ct: ct);
    }

    private async Task<string> GrantAsync(string tools, string perStep, CancellationToken ct, string[]? more = null, bool realTime = false)
    {
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral();
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", Spec, "--spec-commit", SpecCommit,
                "--allowed-tools", tools, "--max-jobs", "20", "--max-jobs-per-step", perStep, "--expires", "3d", .. more ?? [],
            ],
            central,
            extraEnvironment: health,
            more: realTime ? null : Clock,
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1];
    }
}
