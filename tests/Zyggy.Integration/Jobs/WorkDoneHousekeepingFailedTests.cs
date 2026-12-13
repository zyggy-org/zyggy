using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Jobs;

/// <summary>
/// Spec 67 slice 4 (AC-6, BR-6): a run whose model ended done but whose finish failed (an <c>index.lock</c> held through Finish, the
/// commit-failure harness of spec 62) reports <c>work_status: done</c> beside <c>failed</c> / <c>git_error</c>; <c>zyggy status --id</c>,
/// <c>zyggy report</c> and <c>zyggy work</c> say "work done, housekeeping failed"; three such reports leave the mandate active. Central's
/// verbs run in process over its checkout, the home laptop is the production listener with <c>tools/fake-claude</c>; real git throughout.
/// </summary>
public sealed class WorkDoneHousekeepingFailedTests : IAsyncLifetime
{
    private const string Project = "shop";

    private const string Wording = "work done, housekeeping failed: git_error: commit (";

    private readonly HookedProcessRunner _hooks = TestHost.Hooks();

    private readonly List<FileStream> _held = [];

    private CliHarness _harness = null!;

    private WorktreeProject _project = null!;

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

        // After the model ran, every job worktree's index gets a lock that is held until the run's report is written.
        var modelRan = false;
        _hooks.BeforeRun = spec =>
        {
            if (spec.FileName == FakeClaude.ExecutablePath)
            {
                modelRan = true;
            }
            else if (modelRan)
            {
                modelRan = false;
                foreach (string worktree in Directory.EnumerateDirectories(Path.Combine(_project.Path, ".git", "worktrees")))
                {
                    _held.Add(new FileStream(Path.Combine(worktree, "index.lock"), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete));
                }
            }

            return Task.CompletedTask;
        };
    }

    public async ValueTask DisposeAsync()
    {
        Release();
        _project?.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-6: the report carries work_status done beside failed / git_error, and the three verbs say BR-6's words with git's first line.
    [Fact]
    public async Task Finish_CommitFailsAfterDoneRun_WorkStatusDoneAndTheThreeVerbsSayHousekeepingFailed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using ServiceProvider laptop = await LaptopAsync(ct);
        string mandate = await GrantAsync(ct);
        string job = await SubmitAsync(mandate, "slice 1", ct);
        await ProcessAsync(laptop, ct);
        await _harness.Bus.RunGitAsync(_harness.Bus.SenderDir, ["pull", "-q", "--rebase", "origin", "main"], ct);

        // Act
        var (statusExit, status) = await _harness.RunAsync(["status", "--id", job], _harness.CentralNodeJson, ct: ct);
        var (reportExit, report) = await _harness.RunAsync(["report", job], _harness.CentralNodeJson, ct: ct);
        var (workExit, work) = await _harness.RunAsync(["work"], _harness.CentralNodeJson, ct: ct);

        // Assert
        Model written = await SingleReportAsync(ct);
        new
        {
            written.Report!.Status,
            written.Report.Reason,
            written.Report.WorkStatus,
            Exits = (statusExit, reportExit, workExit),
            StatusVerb = status.Stdout.Contains("state   reported by home-laptop: " + Wording, StringComparison.Ordinal),
            Report = report.Stdout.Contains("reason: git_error\n" + Wording, StringComparison.Ordinal),
            Work = work.Stdout.Split('\n').Any(l => l.Contains("  last report ", StringComparison.Ordinal) && l.Contains(Wording, StringComparison.Ordinal) && l.Contains("  answers " + job + "  ", StringComparison.Ordinal)),
        }.Should().BeEquivalentTo(
            new
            {
                Status = ReportStatus.Failed,
                Reason = "git_error",
                WorkStatus = (ReportStatus?)ReportStatus.Done,
                Exits = (0, 0, 0),
                StatusVerb = true,
                Report = true,
                Work = true,
            },
            status.Stdout + "\n---\n" + report.Stdout + "\n---\n" + work.Stdout);
    }

    // AC-6: three reports whose work was done but whose finish failed do not pause the mandate: the next submit is accepted.
    // BR-6: a run that itself failed and whose finish fails too keeps its own status and reason and carries no work_status.
    [Fact]
    public async Task Finish_CommitFailsAfterFailedRun_NoWorkStatusAndRunKeepsItsOwnReason()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using ServiceProvider laptop = await LaptopAsync(ct, "error");
        string mandate = await GrantAsync(ct);
        await SubmitAsync(mandate, "slice 1", ct);

        // Act
        await ProcessAsync(laptop, ct);

        // Assert
        Model written = await SingleReportAsync(ct);
        new { written.Report!.Status, written.Report.Reason, written.Report.WorkStatus }.Should().BeEquivalentTo(
            new { Status = ReportStatus.Failed, Reason = "claude_error", WorkStatus = (ReportStatus?)null },
            written.BodyText);
    }

    [Fact]
    public async Task Submit_AfterThreeWorkDoneHousekeepingFailed_MandateStaysActive()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using ServiceProvider laptop = await LaptopAsync(ct);
        string mandate = await GrantAsync(ct);
        foreach (string step in (string[])["slice 1", "slice 2", "slice 3"])
        {
            await SubmitAsync(mandate, step, ct);
            await ProcessAsync(laptop, ct);
        }

        // Act
        var (exit, console) = await SubmitRunAsync(mandate, "slice 4", ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
    }

    private void Release()
    {
        foreach (FileStream held in _held)
        {
            string name = held.Name;
            held.Dispose();
            File.Delete(name);
        }

        _held.Clear();
    }

    private async Task<ServiceProvider> LaptopAsync(CancellationToken ct, string scenario = "done")
    {
        var environment = new Dictionary<string, string>
        {
            ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = scenario,
            ["ZYGGY_FAKE_CLAUDE_EDITS"] = "+left.txt\tleft",
        };
        foreach ((string name, string? value) in _harness.Bus.GitEnvironment)
        {
            environment[name] = value ?? string.Empty;
        }

        NodeConfiguration configuration = TestHost.NodeConfigurationFor(_harness.Bus, CliHarness.HomeLaptop);
        ServiceProvider services = TestHost.BuildRunnerListener(
            _harness.Bus,
            CliHarness.HomeLaptop,
            _harness.Store,
            FakeClaude.ExecutablePath,
            configuration,
            o =>
            {
                o.NodeDir = _project.NodeDir;
                o.TimeoutOverride = TimeSpan.FromSeconds(30);
                o.ModelEnvironment = environment;
            },
            hooks: _hooks,
            extend: s => s.AddSingleton<TimeProvider>(new RetryClock()));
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

    private async Task ProcessAsync(ServiceProvider laptop, CancellationToken ct)
    {
        (await laptop.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();
        try
        {
            (await laptop.GetRequiredService<BusListener>().ProcessOnceAsync(ct)).Should().Be(1);
        }
        finally
        {
            Release();
        }
    }

    private async Task<string> GrantAsync(CancellationToken ct)
    {
        string[] args =
        [
            "mandate", "grant", "--to", "home-laptop", "--project", Project, "--goal", "Build the shop", "--spec", "_specs/12-shop.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
            "--allowed-tools", "Read,Edit", "--max-jobs", "10", "--expires", "3d",
        ];
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral();
        var (exit, console) = await _harness.RunAsync(args, central, extraEnvironment: health, ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1];
    }

    private Task<(int Exit, VerbConsole Console)> SubmitRunAsync(string mandate, string step, CancellationToken ct) =>
        _harness.RunAsync(["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", "build", "--step", step], _harness.CentralNodeJson, ct: ct);

    private async Task<string> SubmitAsync(string mandate, string step, CancellationToken ct)
    {
        var (exit, console) = await SubmitRunAsync(mandate, step, ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', StringSplitOptions.RemoveEmptyEntries).Single(w => EnvelopeId.TryParse(w.Trim(), out _));
    }

    private async Task<Model> SingleReportAsync(CancellationToken ct)
    {
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", LaptopReports], ct);
        string path = listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.EndsWith(".md", StringComparison.Ordinal) && string.Equals(p[..p.LastIndexOf('/')], LaptopReports, StringComparison.Ordinal))
            .Should().ContainSingle().Subject;
        return await _harness.ParseOnMainAsync(path, ct);
    }

    /// <summary>The system clock, except that a 5-second timer (Finish's retry wait, spec 62 §1) fires at once.</summary>
    private sealed class RetryClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, dueTime == TimeSpan.FromSeconds(5) ? TimeSpan.Zero : dueTime, period);
    }
}
