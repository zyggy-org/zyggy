using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Jobs;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Jobs;

/// <summary>
/// Spec 67 slice 7 (AC-9, BR-9): a worktree job without <c>--branch</c> runs on <c>zyggy/&lt;title&gt;-&lt;id&gt;</c>; a submit without a
/// title is refused; <c>--continue</c>, the leftover clean-up and recovery find the branch by id. Production listener and job runner,
/// real git against a bare origin, <c>tools/fake-claude</c>, the real <c>zyggy submit</c> verb.
/// </summary>
[Trait("Category", "Integration")]
public sealed class TitledBranchTests : IAsyncLifetime
{
    private static readonly string[] AllowedTools = ["Read", "Edit"];

    private static readonly string[] OnlyMain = ["main"];

    private CliHarness _harness = null!;

    private WorktreeProject _project = null!;

    private ServiceProvider? _services;

    private string CapturePath => _harness.Scratch.File("capture.bin");

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _project = await WorktreeProject.CreateAsync(_harness.Bus, CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }

        _project?.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-9: a described job runs on zyggy/<title>-<id>, pushed to the origin.
    [Fact]
    public async Task ProcessOnce_DescribedJob_RunsOnTitledBranch()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        SeededJob job = await RunJobAsync(Fields(description: "Fix the Login!"), "+src/x.txt\tx", ct);

        // Assert
        new
        {
            (await ReportOfAsync(job.Id, ct)).Report!.Status,
            Branches = await OriginBranchesAsync(ct),
        }.Should().BeEquivalentTo(new { Status = ReportStatus.Done, Branches = new[] { "main", "zyggy/fix-the-login-" + job.Id.Value } });
    }

    // AC-9: a job envelope without description, as an older sender writes it, runs on zyggy/<id>.
    [Fact]
    public async Task ProcessOnce_JobWithoutDescription_RunsOnIdBranch()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        SeededJob job = await RunJobAsync(Fields(), "+src/x.txt\tx", ct);

        // Assert
        (await OriginBranchesAsync(ct)).Should().BeEquivalentTo("main", "zyggy/" + job.Id.Value);
    }

    // AC-9: --continue finds the earlier job's titled branch on the origin.
    [Fact]
    public async Task ProcessOnce_ContinueTitledJob_StartsAtItsTip()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob earlier = await RunJobAsync(Fields(description: "first part"), "+src/first.txt\tfirst", ct);
        string? tip = await _project.ResolveAsync(_project.OriginDir, "refs/heads/zyggy/first-part-" + earlier.Id.Value, ct);

        // Act
        SeededJob job = await RunJobAsync(Fields(description: "second part", continueFrom: earlier.Id), "+src/second.txt\tsecond", ct);

        // Assert
        new
        {
            (await ReportOfAsync(job.Id, ct)).Report!.Status,
            Parent = await _project.ResolveAsync(_project.OriginDir, "refs/heads/zyggy/second-part-" + job.Id.Value + "^", ct),
        }.Should().BeEquivalentTo(new { Status = ReportStatus.Done, Parent = tip });
    }

    // AC-9: --continue also finds an old zyggy/<id> branch.
    [Fact]
    public async Task ProcessOnce_ContinueOldIdBranch_StartsAtItsTip()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob earlier = await RunJobAsync(Fields(), "+src/first.txt\tfirst", ct);
        string? tip = await _project.ResolveAsync(_project.OriginDir, "refs/heads/zyggy/" + earlier.Id.Value, ct);

        // Act
        SeededJob job = await RunJobAsync(Fields(description: "go on", continueFrom: earlier.Id), "+src/second.txt\tsecond", ct);

        // Assert
        (await _project.ResolveAsync(_project.OriginDir, "refs/heads/zyggy/go-on-" + job.Id.Value + "^", ct)).Should().Be(tip);
    }

    // AC-9: two branches end in the id — rejected / branch_refused naming both, the model never started.
    [Fact]
    public async Task ProcessOnce_ContinueWithTwoMatchingBranches_RejectedNamingBoth()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId earlier = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-10));
        await _project.GitAsync(["push", "-q", "origin", "main:refs/heads/zyggy/a-" + earlier.Value, "main:refs/heads/zyggy/b-" + earlier.Value], ct);

        // Act
        SeededJob job = await RunJobAsync(Fields(description: "go on", continueFrom: earlier), "+src/x.txt\tx", ct);

        // Assert
        Model report = await ReportOfAsync(job.Id, ct);
        new { report.Report!.Status, report.Report.Reason, report.BodyText, Started = File.Exists(CapturePath) }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Rejected,
            Reason = "branch_refused",
            BodyText = "branch_refused: continue: two branches end in " + earlier.Value + ": zyggy/a-" + earlier.Value + ", zyggy/b-" + earlier.Value + "\n",
            Started = false,
        });
    }

    // AC-9: no branch ends in the id — rejected / branch_refused saying so.
    [Fact]
    public async Task ProcessOnce_ContinueWithNoMatchingBranch_RejectedSayingNone()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId earlier = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-10));

        // Act
        SeededJob job = await RunJobAsync(Fields(description: "go on", continueFrom: earlier), "+src/x.txt\tx", ct);

        // Assert
        Model report = await ReportOfAsync(job.Id, ct);
        new { report.Report!.Reason, report.BodyText }.Should().BeEquivalentTo(new
        {
            Reason = "branch_refused",
            BodyText = "branch_refused: continue: no branch on the origin ends in " + earlier.Value + "\n",
        });
    }

    // AC-9: a titled job's leftover worktree is recovered after a restart: committed, pushed to its own titled branch, removed.
    [Fact]
    public async Task StartUp_TitledLeftover_PushedToItsBranchAndRemoved()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId id = EnvelopeId.Parse("01M8000000000000000000000D");
        string branch = "zyggy/fix-the-login-" + id.Value;
        await _project.GitAsync(["worktree", "add", "-q", "-b", branch, WorktreeFor(id), "main"], ct);
        await File.WriteAllTextAsync(Path.Combine(WorktreeFor(id), "left.txt"), "left\n", ct);
        LeftoverWorktrees leftovers = Leftovers();

        // Act
        IReadOnlyList<KeptWorktree> kept = await leftovers.CleanAsync(_ => false, ct);

        // Assert
        new
        {
            Kept = kept.Count,
            Folder = Directory.Exists(WorktreeFor(id)),
            Left = await _project.OriginGitAsync(["show", "refs/heads/" + branch + ":left.txt"], ct),
            Local = await _project.ResolveAsync(_project.Path, "refs/heads/" + branch, ct),
        }.Should().BeEquivalentTo(new { Kept = 0, Folder = false, Left = "left", Local = (string?)null });
    }

    // AC-9: a leftover whose id matches two branches is listed with both names, never cleaned.
    [Fact]
    public async Task StartUp_LeftoverWithTwoMatchingBranches_ListedNotCleaned()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId id = EnvelopeId.Parse("01M8000000000000000000000E");
        await _project.GitAsync(["branch", "zyggy/a-" + id.Value, "main"], ct);
        await _project.GitAsync(["worktree", "add", "-q", "-b", "zyggy/b-" + id.Value, WorktreeFor(id), "main"], ct);
        await File.WriteAllTextAsync(Path.Combine(WorktreeFor(id), "left.txt"), "left\n", ct);
        LeftoverWorktrees leftovers = Leftovers();

        // Act
        IReadOnlyList<KeptWorktree> kept = await leftovers.CleanAsync(_ => false, ct);

        // Assert
        new
        {
            Kept = kept.Select(k => (k.Id, k.Why)).ToList(),
            Status = await _harness.Bus.RunGitAsync(WorktreeFor(id), ["status", "--porcelain"], ct),
            Origin = await OriginBranchesAsync(ct),
        }.Should().BeEquivalentTo(new
        {
            Kept = new[] { (id.Value, "branch: two branches end in " + id.Value + ": zyggy/a-" + id.Value + ", zyggy/b-" + id.Value) },
            Status = "?? left.txt",
            Origin = OnlyMain,
        });
    }

    // AC-9: a review run's leftover whose id matches two branches is listed with both names, never discarded.
    [Fact]
    public async Task StartUp_ReviewLeftoverWithTwoMatchingBranches_ListedNotDiscarded()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId id = EnvelopeId.Parse("01M8000000000000000000000F");
        await _project.GitAsync(["branch", "zyggy/a-" + id.Value, "main"], ct);
        await _project.GitAsync(["worktree", "add", "-q", "-b", "zyggy/b-" + id.Value, WorktreeFor(id), "main"], ct);
        LeftoverWorktrees.MarkReview(_project.NodeDir, CliHarness.Acme, id.Value);
        LeftoverWorktrees leftovers = Leftovers();

        // Act
        IReadOnlyList<KeptWorktree> kept = await leftovers.CleanAsync(_ => false, ct);

        // Assert
        new
        {
            Kept = kept.Select(k => (k.Id, k.Why)).ToList(),
            Folder = Directory.Exists(WorktreeFor(id)),
            Local = await _project.ResolveAsync(_project.Path, "refs/heads/zyggy/b-" + id.Value, ct) is not null,
        }.Should().BeEquivalentTo(new
        {
            Kept = new[] { (id.Value, "branch: two branches end in " + id.Value + ": zyggy/a-" + id.Value + ", zyggy/b-" + id.Value) },
            Folder = true,
            Local = true,
        });
    }

    // AC-9: zyggy submit --worktree without --branch and without --description is refused, nothing written.
    [Fact]
    public async Task Submit_WorktreeWithoutTitle_Refused()
    {
        // Act
        var ct = TestContext.Current.CancellationToken;
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", "shop", "--worktree", "Change it.\n"], _harness.CentralNodeJson, ct: ct);

        // Assert
        new { exit, console.Stderr }.Should().BeEquivalentTo(new
        {
            exit = 2,
            Stderr = "zyggy: branch: a worktree job needs --branch or --description: a branch name carries a title\n",
        });
    }

    // AC-9: with --description the submit is sent and carries it.
    [Fact]
    public async Task Submit_WorktreeWithDescription_Sent()
    {
        // Act
        var ct = TestContext.Current.CancellationToken;
        var (exit, console) = await _harness.RunAsync(
            ["submit", "--to", "home-laptop", "--project", "shop", "--worktree", "--description", "Fix the login", "Change it.\n"], _harness.CentralNodeJson, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
    }

    private static JobFields Fields(string? description = null, EnvelopeId? continueFrom = null) => new(
        "PROJECT", Worktree: true, TimeoutMinutes: 2, AllowedTools: AllowedTools, Description: description, Continue: continueFrom);

    private LeftoverWorktrees Leftovers()
    {
        _services = TestHost.BuildRunnerListener(_harness.Bus, CliHarness.HomeLaptop, _harness.Store, FakeClaude.ExecutablePath, TestHost.NodeConfigurationFor(_harness.Bus, CliHarness.HomeLaptop), o => o.NodeDir = _project.NodeDir);
        return new LeftoverWorktrees(_services.GetRequiredService<GitClient>(), _project.NodeDir, CliHarness.Acme, new GitIdentity("zyggy (home-laptop)", "home-laptop@zyggy.org"), NullLogger<LeftoverWorktrees>.Instance);
    }

    private string WorktreeFor(EnvelopeId id) => TranscriptPaths.WorktreeFor(_project.NodeDir, CliHarness.Acme, id);

    private async Task<string[]> OriginBranchesAsync(CancellationToken ct) =>
        (await _project.OriginGitAsync(["for-each-ref", "--format=%(refname:short)", "refs/heads/"], ct))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private async Task<SeededJob> RunJobAsync(JobFields fields, string edits, CancellationToken ct)
    {
        File.Delete(CapturePath);
        var environment = new Dictionary<string, string>
        {
            ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "done",
            ["ZYGGY_FAKE_CLAUDE_CAPTURE"] = CapturePath,
            ["ZYGGY_FAKE_CLAUDE_EDITS"] = edits,
        };
        NodeConfiguration configuration = TestHost.NodeConfigurationFor(_harness.Bus, CliHarness.HomeLaptop);
        await using ServiceProvider services = TestHost.BuildRunnerListener(_harness.Bus, CliHarness.HomeLaptop, _harness.Store, FakeClaude.ExecutablePath, configuration, o =>
        {
            o.NodeDir = _project.NodeDir;
            o.TimeoutOverride = TimeSpan.FromSeconds(30);
            o.ModelEnvironment = environment;
        });
        (await services.GetRequiredService<BusListener>().StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        SeededJob job = await _harness.Bus.SeedSignedJobAsync(CliHarness.Central, CliHarness.HomeLaptop, TestKeys.Acme1, _harness.Store, "Change the shop.\n", fields: fields with { Project = _project.Path }, ct: ct);
        (await services.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();
        (await services.GetRequiredService<BusListener>().ProcessOnceAsync(ct)).Should().Be(1);
        return job;
    }

    private async Task<Model> ReportOfAsync(EnvelopeId job, CancellationToken ct)
    {
        string reports = BusPaths.Reports(CliHarness.Acme, CliHarness.HomeLaptop);
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", reports], ct);
        var parsed = new List<Model>();
        foreach (string path in listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal)))
        {
            parsed.Add(await _harness.ParseOnMainAsync(path, ct));
        }

        return parsed.Should().ContainSingle(r => r.Header.InReplyTo == job).Subject;
    }
}
