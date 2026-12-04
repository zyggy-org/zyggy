using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Git;
using Zyggy.Core.Jobs;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Jobs;

/// <summary>
/// Spec 62 Behavior §1.4: the after-run clean-up (spec 61 slice 9) uses Finish's retry and its "push what is committed" rule — a failed
/// status, add or commit of a leftover is tried once more after 5 seconds; when it fails again the folder is kept and listed, and the
/// commits its branch already has are pushed to <c>zyggy/&lt;id&gt;</c> (git substituted, fake clock).
/// </summary>
// AC-1, AC-2 (the clean-up's share, Behavior §1.4)
public sealed class LeftoverWorktreesRetryTests : IDisposable
{
    private const string Id = "01M8000000000000000000000D";

    private const string Branch = "zyggy/" + Id;

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private readonly string _root = Path.Combine(Path.GetTempPath(), "zyggy-unit", Guid.NewGuid().ToString("N"));

    private readonly RecordingProcessRunner _processes = new();

    private readonly WorktreeGit _git;

    private readonly FakeTimeProvider _clock = new(JobRunnerHarness.T);

    private readonly List<DateTimeOffset> _commitTimes = [];

    public LeftoverWorktreesRetryTests()
    {
        _git = new WorktreeGit(_processes);
        var answer = _processes.Hook!;
        _processes.Hook = spec =>
        {
            if (RecordingProcessRunner.SubCommand(spec) == "commit")
            {
                _commitTimes.Add(_clock.GetUtcNow());
            }

            return answer(spec);
        };

        // A leftover folder <nodeDir>/worktrees/acme/<id> whose .git file points into the project's .git/worktrees/<id>.
        string gitDir = Path.Combine(Project, ".git", "worktrees", Id);
        Directory.CreateDirectory(gitDir);
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, ".git"), "gitdir: " + gitDir + "\n");
    }

    private string Project => Path.Combine(_root, "shop");

    private string NodeDir => Path.Combine(_root, "node");

    private string Folder => Path.Combine(LeftoverWorktrees.RootFor(NodeDir, Acme), Id);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private bool Ran(params string[] arguments) => _processes.Calls.Exists(c => arguments.All(c.Arguments.Contains));

    private List<string> Pushes() => [.. _processes.CallsOf("push").Select(c => c.Arguments[^1])];

    private async Task<IReadOnlyList<KeptWorktree>> CleanAdvancingAsync()
    {
        var sut = new LeftoverWorktrees(
            new GitClient(_processes, new GitClientOptions(), _clock), NodeDir, Acme, new GitIdentity("zyggy (home-laptop)", "home-laptop@zyggy.org"), NullLogger<LeftoverWorktrees>.Instance);
        var clean = sut.CleanAsync(_ => false, CancellationToken.None);
        for (var tick = 0; tick < 600 && !clean.IsCompleted; tick++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(1, CancellationToken.None);
        }

        return await clean;
    }

    // §1.4 with AC-1: each clean-up step that can keep the folder fails once, is tried again, and the leftover is cleaned as if it had not failed.
    [Theory]
    [InlineData("status")]
    [InlineData("add")]
    [InlineData("commit")]
    [InlineData("rev-list")]
    public async Task CleanAsync_StepFailsOnce_RetriedAndLeftoverCleaned(string step)
    {
        // Arrange
        _git.FailTimes[step] = 1;

        // Act
        var kept = await CleanAdvancingAsync();

        // Assert
        new { Kept = kept.Count, Pushes = Pushes(), Removed = Ran("worktree", "remove") }.Should().BeEquivalentTo(new
        {
            Kept = 0,
            Pushes = new[] { "refs/heads/" + Branch + ":refs/heads/" + Branch },
            Removed = true,
        });
    }

    // §1.4 with AC-1: the second try comes after a 5-second wait on the injected clock.
    [Fact]
    public async Task CleanAsync_CommitFailsOnce_SecondTryAfterFiveSeconds()
    {
        // Arrange
        _git.FailTimes["commit"] = 1;

        // Act
        await CleanAdvancingAsync();

        // Assert
        (_commitTimes[1] - _commitTimes[0]).Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(5));
    }

    // §1.4 with AC-2: the commit fails twice on a branch with commits the origin lacks — they are pushed, the folder and branch are kept and listed.
    [Fact]
    public async Task CleanAsync_CommitFailsTwiceBranchAhead_CommittedWorkPushedFolderKept()
    {
        // Arrange
        _git.FailTimes["commit"] = 2;

        // Act
        var kept = await CleanAdvancingAsync();

        // Assert
        new { Kept = kept, Pushes = Pushes(), Removed = Ran("worktree", "remove"), BranchDeleted = Ran("branch", "-D") }.Should().BeEquivalentTo(new
        {
            Kept = new[]
            {
                new KeptWorktree(Id, Folder, "commit: fatal: commit failed; branch " + Branch + " pushed at " + WorktreeGit.TipSha + " (without the uncommitted changes)"),
            },
            Pushes = new[] { "refs/heads/" + Branch + ":refs/heads/" + Branch },
            Removed = false,
            BranchDeleted = false,
        });
    }

    // §1.4 with AC-2: a refused push says so with git's line; the branch stays locally.
    [Fact]
    public async Task CleanAsync_CommitFailsTwicePushRefused_KeptLocallyWithGitsLine()
    {
        // Arrange
        _git.FailTimes["commit"] = 2;
        _git.Failing.Add("push");

        // Act
        var kept = await CleanAdvancingAsync();

        // Assert
        kept.Select(k => k.Why).Should().Equal("commit: fatal: commit failed; branch " + Branch + " kept locally, not pushed: push (fatal: push failed)");
    }

    // §1.4 with AC-2: without commits the origin lacks nothing is pushed; the folder is kept with the step and git's line.
    [Fact]
    public async Task CleanAsync_StatusFailsTwiceNothingAhead_KeptNoPush()
    {
        // Arrange
        _git.FailTimes["status"] = 2;
        _git.Ahead = 0;

        // Act
        var kept = await CleanAdvancingAsync();

        // Assert
        new { Why = kept.Select(k => k.Why).ToList(), Pushes = Pushes(), Removed = Ran("worktree", "remove") }.Should().BeEquivalentTo(new
        {
            Why = (string[])["status: fatal: status failed"],
            Pushes = Array.Empty<string>(),
            Removed = false,
        });
    }
}
