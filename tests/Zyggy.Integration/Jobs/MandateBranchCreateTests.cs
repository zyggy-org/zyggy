using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Jobs;

/// <summary>
/// Spec 64 slice 1 (AC-1, AC-2, AC-3): a job under a mandate whose <c>base</c> the project's origin does not have yet. A build starts from
/// the default branch and its never-forced push creates the branch; the next step starts from it; a verify step fails before the model; a
/// failed build and a brief leave the branch absent. Central grants and submits through the real verbs (it holds no checkout of the
/// project), <c>home-laptop</c> runs the production listener and job runner with <c>tools/fake-claude</c>, the project has a bare origin.
/// </summary>
public sealed class MandateBranchCreateTests : IAsyncLifetime
{
    private const string Project = "shop";

    private const string Feature = "feature/x";

    private CliHarness _harness = null!;

    private WorktreeProject _project = null!;

    private Dictionary<string, string> _environment = null!;

    private string CapturePath => _harness.Scratch.File("capture.bin");

    private static string LaptopReports => BusPaths.Reports(CliHarness.Acme, CliHarness.HomeLaptop);

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _project = await WorktreeProject.CreateAsync(_harness.Bus, CancellationToken.None);
        var registry = new RegistryDocument(CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, DateTimeOffset.UtcNow.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), registry.Serialize(), "seed: home-laptop registry", CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        _project?.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-1
    [Fact]
    public async Task Run_BuildOnABranchTheOriginLacks_StartsFromDefault_DonePushCreatesTheBranch()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string? main = await _project.ResolveAsync(_project.OriginDir, "refs/heads/main", ct);
        await using ServiceProvider laptop = await LaptopAsync(ct);
        string job = await SubmitAsync(await GrantAsync(ct), "build", ct);

        // Act
        await ProcessAsync(laptop, ct);

        // Assert
        Model report = (await ReportsAsync(ct)).Single();
        string? tip = await _project.ResolveAsync(_project.OriginDir, "refs/heads/zyggy/slice-1-" + job, ct);
        new
        {
            report.Report!.Status,
            StartLine = report.BodyText.Contains("base: origin/" + Feature + " not found, started from origin/main at " + main![..7] + "; this run creates " + Feature + " when it pushes\n", StringComparison.Ordinal),
            CreatedLine = report.BodyText.Contains("base: created origin/" + Feature + "\n", StringComparison.Ordinal),
            Branch = await _project.ResolveAsync(_project.OriginDir, "refs/heads/" + Feature, ct),
            Parent = await _project.ResolveAsync(_project.OriginDir, "refs/heads/" + Feature + "^", ct),
        }.Should().BeEquivalentTo(new { Status = ReportStatus.Done, StartLine = true, CreatedLine = true, Branch = tip, Parent = main }, report.BodyText);
    }

    // AC-2
    [Fact]
    public async Task Run_NextBuildAfterTheBranchWasCreated_StartsFromTheCreatedBranch()
    {
        // Arrange: the first build creates feature/x with src/new.txt; the second one adds src/second.txt
        var ct = TestContext.Current.CancellationToken;
        await using ServiceProvider laptop = await LaptopAsync(ct);
        string mandate = await GrantAsync(ct);
        await SubmitAsync(mandate, "build", ct);
        await ProcessAsync(laptop, ct);
        string? created = await _project.ResolveAsync(_project.OriginDir, "refs/heads/" + Feature, ct);
        _environment["ZYGGY_FAKE_CLAUDE_EDITS"] = "+src/second.txt\tsecond";
        string second = await SubmitAsync(mandate, "build", ct, step: "slice 2");

        // Act
        await ProcessAsync(laptop, ct);

        // Assert
        new
        {
            Start = await _project.ResolveAsync(_project.OriginDir, "refs/heads/zyggy/slice-2-" + second + "^", ct),
            First = await _project.ResolveAsync(_project.OriginDir, "refs/heads/" + Feature + ":src/new.txt", ct) is not null,
            Second = await _project.ResolveAsync(_project.OriginDir, "refs/heads/" + Feature + ":src/second.txt", ct) is not null,
        }.Should().BeEquivalentTo(new { Start = created, First = true, Second = true });
    }

    // AC-3: a verify step needs the branch; it fails before the model and is not a creator.
    [Fact]
    public async Task Run_VerifyOnABranchTheOriginLacks_FailedGitErrorBeforeTheModel_BranchStaysAbsent()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using ServiceProvider laptop = await LaptopAsync(ct);
        await SubmitAsync(await GrantAsync(ct), "verify", ct);

        // Act
        await ProcessAsync(laptop, ct);

        // Assert
        Model report = (await ReportsAsync(ct)).Single();
        new
        {
            report.Report!.Status,
            report.Report.Reason,
            report.BodyText,
            Started = File.Exists(CapturePath),
            Branch = await _project.ResolveAsync(_project.OriginDir, "refs/heads/" + Feature, ct),
        }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Failed,
            Reason = "git_error",
            BodyText = "git_error: base: origin/" + Feature + " not found; a verify step needs the branch\n",
            Started = false,
            Branch = (string?)null,
        });
    }

    // AC-3: a failed build run never touches the branch; a brief starts from the default branch and never creates it.
    [Theory]
    [InlineData("build", "max-turns")]
    [InlineData("brief", "done")]
    public async Task Run_FailedBuildOrBriefOnABranchTheOriginLacks_StartsFromDefault_BranchStaysAbsent(string kind, string ending)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string? main = await _project.ResolveAsync(_project.OriginDir, "refs/heads/main", ct);
        await using ServiceProvider laptop = await LaptopAsync(ct, ending);
        string job = await SubmitAsync(await GrantAsync(ct), kind, ct);

        // Act
        await ProcessAsync(laptop, ct);

        // Assert
        Model report = (await ReportsAsync(ct)).Single();
        new
        {
            Start = await _project.ResolveAsync(_project.OriginDir, "refs/heads/zyggy/slice-1-" + job + "^", ct),
            Branch = await _project.ResolveAsync(_project.OriginDir, "refs/heads/" + Feature, ct),
            NotCreated = !report.BodyText.Contains("base: created", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Start = main, Branch = (string?)null, NotCreated = true }, report.BodyText);
    }

    // "done" and "max-turns" are fake-claude scenarios; every run writes src/new.txt (changed between jobs through the shared dictionary).
    private async Task<ServiceProvider> LaptopAsync(CancellationToken ct, string ending = "done")
    {
        _environment = new Dictionary<string, string>
        {
            ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = ending,
            ["ZYGGY_FAKE_CLAUDE_CAPTURE"] = CapturePath,
            ["ZYGGY_FAKE_CLAUDE_EDITS"] = "+src/new.txt\tnew",
        };
        if (ending == "max-turns")
        {
            _environment["ZYGGY_FAKE_CLAUDE_EXIT"] = "1";
        }

        NodeConfiguration configuration = TestHost.NodeConfigurationFor(_harness.Bus, CliHarness.HomeLaptop);
        ServiceProvider services = TestHost.BuildRunnerListener(_harness.Bus, CliHarness.HomeLaptop, _harness.Store, FakeClaude.ExecutablePath, configuration, o =>
        {
            o.NodeDir = _project.NodeDir;
            o.TimeoutOverride = TimeSpan.FromSeconds(30);
            o.ModelEnvironment = _environment;
        });
        services.GetRequiredService<RegistrySnapshot>().Replace(new RegistryDocument(
            CliHarness.Acme,
            CliHarness.HomeLaptop,
            RegistryOs.Windows,
            DateTimeOffset.UtcNow,
            null,
            null,
            [new RegistryProject(Project, _project.Path.Replace('\\', '/'), "main", [], [], null)]));
        (await services.GetRequiredService<BusListener>().StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        return services;
    }

    private static async Task ProcessAsync(ServiceProvider laptop, CancellationToken ct)
    {
        (await laptop.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();
        (await laptop.GetRequiredService<BusListener>().ProcessOnceAsync(ct)).Should().Be(1);
    }

    private async Task<string> GrantAsync(CancellationToken ct)
    {
        string[] args =
        [
            "mandate", "grant", "--to", "home-laptop", "--project", Project, "--goal", "Build the shop", "--spec", "_specs/12-shop.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
            "--branch", Feature, "--allowed-tools", "Read,Edit", "--max-jobs", "5", "--expires", "3d",
        ];
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral(); // spec 63 slice 3: a grant needs a supervisor that can run
        var (exit, console) = await _harness.RunAsync(args, central, extraEnvironment: health, ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1];
    }

    private async Task<string> SubmitAsync(string mandate, string kind, CancellationToken ct, string step = "slice 1")
    {
        var (exit, console) = await _harness.RunAsync(
            ["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", kind, "--step", step, "--base", Feature],
            _harness.CentralNodeJson,
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', StringSplitOptions.RemoveEmptyEntries).Single(w => EnvelopeId.TryParse(w.Trim(), out _)).Trim();
    }

    private async Task<List<Model>> ReportsAsync(CancellationToken ct)
    {
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", LaptopReports], ct);
        var reports = new List<Model>();
        foreach (string path in listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.EndsWith(".md", StringComparison.Ordinal) && string.Equals(p[..p.LastIndexOf('/')], LaptopReports, StringComparison.Ordinal)))
        {
            reports.Add(await _harness.ParseOnMainAsync(path, ct));
        }

        return reports;
    }
}
