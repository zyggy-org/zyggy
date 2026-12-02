using System.Text;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Jobs;

/// <summary>
/// Spec 62 slice 2: a worktree job's work is never lost at Finish, against real git. The home laptop's listener with the production job
/// runner, real <c>git</c> on a project whose <c>origin</c> is a bare repository, and <c>tools/fake-claude</c> running git as the model would
/// (<c>ZYGGY_FAKE_CLAUDE_GIT</c>). The runner's clock fires Finish's 5-second retry wait at once (<see cref="RetryClock"/>), so the retry is
/// driven by the injected clock, never by a real wait. AC-3: the model left the worktree on another branch or detached. AC-4: an
/// <c>index.lock</c> held through the whole Finish.
/// </summary>
public sealed class WorktreeCommitFailureTests : IAsyncLifetime
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Parse("central");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private readonly BusRepoFixture _bus = new(Acme);

    private readonly HookedProcessRunner _hooks = TestHost.Hooks();

    private readonly RetryClock _clock = new();

    private InMemorySecretStore _store = null!;

    private WorktreeProject _project = null!;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await _bus.InitializeAsync();
        await _bus.SeedTenantAsync(Acme, [Central, HomeLaptop], ct);
        _store = await TestHost.StoreAsync(Acme, ct);
        _project = await WorktreeProject.CreateAsync(_bus, ct);
    }

    public async ValueTask DisposeAsync()
    {
        _project?.Dispose();
        await _bus.DisposeAsync();
    }

    // AC-3: the model switched the worktree to a new branch (or detached it) and committed there — Finish keeps the folder whole and lists
    // it, the body names the ref, the run ends failed / git_error, and nothing is removed, deleted or pushed: the other branch and its
    // commit are still there, zyggy/<id> is still local and never reached the origin.
    [Theory]
    [InlineData("switch\t-q\t-c\tother-work", "refs/heads/other-work", "other-work")]
    [InlineData("switch\t-q\t--detach", "a detached HEAD", "HEAD")]
    public async Task Finish_WorktreeOnAnotherRefWithModelCommit_KeptWholeListedNothingPushed(string switchCommand, string named, string head)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var services = Build("+src/model.txt\tmodel work", switchCommand + "\nadd\t-A\ncommit\t-q\t-m\tmodel on other");
        var job = await SeedAndPullAsync(services, ct);

        // Act
        await ProcessAsync(services, ct);

        // Assert
        var report = await SingleReportAsync(ct);
        string body = Encoding.UTF8.GetString(report.Body.Span);
        new
        {
            report.Report!.Status,
            report.Report.Reason,
            SaysWhy = body.Contains("git_error: finish (checked out " + named + ", not " + Branch(job.Id) + ")\nworktree kept at " + WorktreeFor(job.Id) + "\n", StringComparison.Ordinal),
            Head = await InWorktreeAsync(job.Id, ["rev-parse", "--abbrev-ref", "HEAD"], ct),
            ModelCommit = await InWorktreeAsync(job.Id, ["log", "-1", "--format=%s", "HEAD"], ct),
            Clean = await InWorktreeAsync(job.Id, ["status", "--porcelain"], ct),
            LocalBranch = await _project.ResolveAsync(_project.Path, "refs/heads/" + Branch(job.Id), ct) is not null,
            OnOrigin = await _project.ResolveAsync(_project.OriginDir, "refs/heads/" + Branch(job.Id), ct),
            Kept = LeftoverWorktrees.ReadKept(_project.NodeDir, Acme).Select(k => (k.Id, k.Path)).ToList(),
        }.Should().BeEquivalentTo(
            new
            {
                Status = ReportStatus.Failed,
                Reason = "git_error",
                SaysWhy = true,
                Head = head,
                ModelCommit = "model on other",
                Clean = string.Empty,
                LocalBranch = true,
                OnOrigin = (string?)null,
                Kept = new[] { (job.Id.Value, WorktreeFor(job.Id)) },
            },
            body);
    }

    // AC-4: the model committed one file and left one uncommitted; an index.lock is held from the first git command after the model
    // until the report. Both tries of the add fail on it; the committed work is on origin/zyggy/<id>, the uncommitted file stays in the
    // kept, listed folder, and the report carries git's own line.
    [Fact]
    public async Task Finish_IndexLockHeldThroughFinish_CommittedWorkOnOriginUncommittedKeptGitsLineReported()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var services = Build("+committed.txt\tcommitted\n+left.txt\tleft", "add\tcommitted.txt\ncommit\t-q\t-m\tmodel work");
        var job = await SeedAndPullAsync(services, ct);
        string lockPath = Path.Combine(_project.Path, ".git", "worktrees", job.Id.Value, "index.lock");
        var modelRan = false;
        FileStream? held = null;
        _hooks.BeforeRun = spec =>
        {
            if (spec.FileName == FakeClaude.ExecutablePath)
            {
                modelRan = true;
            }
            else if (modelRan && held is null)
            {
                held = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            }

            return Task.CompletedTask;
        };

        Model report;
        try
        {
            // Act
            await ProcessAsync(services, ct);
            report = await SingleReportAsync(ct);
        }
        finally
        {
            held?.Dispose();
        }

        // Assert
        string body = Encoding.UTF8.GetString(report.Body.Span);
        string tip = (await _project.ResolveAsync(_project.OriginDir, "refs/heads/" + Branch(job.Id), ct))!;
        new
        {
            report.Report!.Status,
            report.Report.Reason,
            GitsLine = body.Contains("git_error: commit (fatal: ", StringComparison.Ordinal) && body.Contains("index.lock", StringComparison.Ordinal),
            KeptLine = body.Contains("worktree kept at " + WorktreeFor(job.Id) + "\n", StringComparison.Ordinal),
            PushedLine = body.Contains("branch " + Branch(job.Id) + " pushed at " + tip + " (without the uncommitted changes)\n", StringComparison.Ordinal),
            Committed = await _project.OriginGitAsync(["show", "refs/heads/" + Branch(job.Id) + ":committed.txt"], ct),
            Left = await File.ReadAllTextAsync(Path.Combine(WorktreeFor(job.Id), "left.txt"), ct),
            LeftOnOrigin = await _project.OriginGitAsync(["ls-tree", "--name-only", "refs/heads/" + Branch(job.Id), "left.txt"], ct),
            Kept = LeftoverWorktrees.ReadKept(_project.NodeDir, Acme).Select(k => (k.Id, k.Path)).ToList(),
        }.Should().BeEquivalentTo(
            new
            {
                Status = ReportStatus.Failed,
                Reason = "git_error",
                GitsLine = true,
                KeptLine = true,
                PushedLine = true,
                Committed = "committed",
                Left = "left\n",
                LeftOnOrigin = string.Empty,
                Kept = new[] { (job.Id.Value, WorktreeFor(job.Id)) },
            },
            body);
    }

    private static string Branch(EnvelopeId id) => "zyggy/" + id.Value;

    private static async Task ProcessAsync(ServiceProvider services, CancellationToken ct) =>
        (await services.GetRequiredService<BusListener>().ProcessOnceAsync(ct)).Should().Be(1);

    private string WorktreeFor(EnvelopeId id) => TranscriptPaths.WorktreeFor(_project.NodeDir, Acme, id);

    // git's answer in the job's worktree folder, or "folder removed" when Finish did not keep it.
    private async Task<string> InWorktreeAsync(EnvelopeId id, IReadOnlyList<string> args, CancellationToken ct) =>
        Directory.Exists(WorktreeFor(id)) ? await _bus.RunGitAsync(WorktreeFor(id), args, ct) : "folder removed";

    private ServiceProvider Build(string edits, string git)
    {
        var environment = new Dictionary<string, string>
        {
            ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "done",
            ["ZYGGY_FAKE_CLAUDE_EDITS"] = edits,
            ["ZYGGY_FAKE_CLAUDE_GIT"] = git,
        };
        foreach ((string name, string? value) in _bus.GitEnvironment)
        {
            environment[name] = value ?? string.Empty;
        }

        NodeConfiguration configuration = TestHost.NodeConfigurationFor(_bus, HomeLaptop);
        return TestHost.BuildRunnerListener(
            _bus,
            HomeLaptop,
            _store,
            FakeClaude.ExecutablePath,
            configuration,
            o =>
            {
                o.NodeDir = _project.NodeDir;
                o.TimeoutOverride = TimeSpan.FromSeconds(30);
                o.ModelEnvironment = environment;
            },
            hooks: _hooks,
            extend: s => s.AddSingleton<TimeProvider>(_clock));
    }

    private async Task<SeededJob> SeedAndPullAsync(ServiceProvider services, CancellationToken ct)
    {
        (await services.GetRequiredService<BusListener>().StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        var fields = new JobFields(_project.Path, Worktree: true, TimeoutMinutes: 2, AllowedTools: ["Read", "Edit"]);
        SeededJob job = await _bus.SeedSignedJobAsync(Central, HomeLaptop, TestKeys.Acme1, _store, "Change the shop.\n", fields: fields, ct: ct);
        (await services.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();
        return job;
    }

    private async Task<Model> SingleReportAsync(CancellationToken ct)
    {
        string output = await _bus.RunGitAsync(_bus.BareDir, ["ls-tree", "--name-only", "main", BusPaths.Reports(Acme, HomeLaptop) + "/"], ct);
        string path = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal)).Should().ContainSingle().Subject;
        EnvelopeResult parsed = await new EnvelopeSigner(_store).ParseAndVerifyAsync(await _bus.ShowBytesAsync(path, ct), Acme, ct);
        parsed.IsAccepted.Should().BeTrue(parsed.Rejection?.ToString());
        return parsed.Envelope!;
    }

    /// <summary>The system clock, except that a 5-second timer (Finish's retry wait, spec 62 §1) fires at once.</summary>
    private sealed class RetryClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, dueTime == TimeSpan.FromSeconds(5) ? TimeSpan.Zero : dueTime, period);
    }
}
