using System.Text;

using Microsoft.Extensions.Logging;

using NSubstitute;

using Zyggy.Core.Envelope;
using Zyggy.Core.Models;
using Zyggy.Core.Processes;
using Zyggy.Core.Runs;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Jobs;

/// <summary>Spec 16 slice 1: a <c>worktree: true</c> job runs in its own worktree and its report names the pushed commit and the changed files (git and model substituted).</summary>
public sealed class WorktreeRunTests : IDisposable
{
    private readonly ScratchProject _project = ScratchProject.Create();

    private readonly JobRunnerHarness _h = new();

    private readonly WorktreeGit _git;

    public WorktreeRunTests() => _git = new WorktreeGit(_h.Processes);

    public void Dispose() => _project.Dispose();

    private string WorktreePath(Model job) => Path.Join(_h.Options.NodeDir, "worktrees", "acme", job.Header.Id.Value);

    private static string Branch(Model job) => "zyggy/" + job.Header.Id.Value;

    private Task<Model> WorktreeJobAsync() => JobRunnerHarness.JobAsync(new JobFields(_project.Root, Worktree: true));

    private List<ProcessSpec> Git(string subCommand) => [.. _h.Processes.CallsOf(subCommand)];

    private int IndexOf(Func<ProcessSpec, bool> predicate) => _h.Processes.Calls.FindIndex(c => predicate(c));

    private static bool Is(ProcessSpec spec, params string[] arguments) => arguments.All(spec.Arguments.Contains);

    [Fact]
    public async Task RunAsync_WorktreeJob_ModelRunsInWorktreeFolder()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        _h.Request().WorkingDirectory.Should().Be(WorktreePath(job));
    }

    [Fact]
    public async Task RunAsync_WorktreeJob_PromptNamesWorktreeAsProjectPath()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        _h.Request().Prompt.Should().Contain(WorktreePath(job)).And.NotContain(_project.Root);
    }

    [Fact]
    public async Task RunAsync_OriginMainExists_AddsNewBranchFromOriginMainInProject()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Git("worktree").Should().ContainSingle(c => Is(c, "add"))
            .Which.Should().Match<ProcessSpec>(c =>
                c.WorkingDirectory == _project.Root
                && c.Arguments.SequenceEqual(new[] { "worktree", "add", "-b", Branch(job), WorktreePath(job), WorktreeGit.BaseSha }));
    }

    [Fact]
    public async Task RunAsync_NoOriginMain_BranchesFromLocalMain()
    {
        // Arrange
        _git.OriginMainExists = false;
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Git("rev-parse").Select(c => c.Arguments[^1]).Should().Contain("refs/heads/main");
    }

    [Fact]
    public async Task RunAsync_OriginExists_FetchesBeforeWorktreeAdd()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        IndexOf(c => Is(c, "fetch", "origin")).Should().BeInRange(0, IndexOf(c => Is(c, "worktree", "add")) - 1);
    }

    [Fact]
    public async Task RunAsync_ExistingJobBranch_ReusedWithoutDashB()
    {
        // Arrange
        _git.JobBranchExists = true;
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Git("worktree").Single(c => Is(c, "add")).Arguments.Should().Equal("worktree", "add", WorktreePath(job), Branch(job));
    }

    [Fact]
    public async Task RunAsync_LeftoverChanges_CommittedWithMachineIdentityAndHooksSkipped()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Git("commit").Should().ContainSingle().Which.Should().Match<ProcessSpec>(c =>
            c.WorkingDirectory == WorktreePath(job)
            && Is(c, "user.name=zyggy (home-laptop)", "user.email=home-laptop@zyggy.org", "commit.gpgsign=false", "--no-verify")
            && c.StandardInput == "zyggy job " + job.Header.Id.Value + "\n");
    }

    [Fact]
    public async Task RunAsync_LeftoverChanges_StagedWithAddAllBeforeCommit()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        IndexOf(c => Is(c, "add", "-A")).Should().BeInRange(0, IndexOf(c => RecordingProcessRunner.SubCommand(c) == "commit") - 1);
    }

    [Fact]
    public async Task RunAsync_CleanWorktree_NoNodeCommit()
    {
        // Arrange
        _git.StatusAfterRun = string.Empty;
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Git("commit").Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_WorktreeJob_NeverWritesGitConfig()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Git("config").Should().OnlyContain(c => c.Arguments.Contains("--get"));
    }

    [Fact]
    public async Task RunAsync_BranchAhead_CommitThenPushThenRemoveThenDeleteBranch()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        int[] order =
        [
            IndexOf(c => RecordingProcessRunner.SubCommand(c) == "commit"),
            IndexOf(c => RecordingProcessRunner.SubCommand(c) == "push"),
            IndexOf(c => Is(c, "worktree", "remove")),
            IndexOf(c => Is(c, "branch", "-D", Branch(job))),
        ];
        order.Should().NotContain(-1).And.BeInAscendingOrder();
    }

    [Fact]
    public async Task RunAsync_BranchAhead_PushesJobBranchToOriginWithoutForce()
    {
        // Arrange
        var job = await WorktreeJobAsync();
        var refspec = "refs/heads/" + Branch(job) + ":refs/heads/" + Branch(job);

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Git("push").Should().ContainSingle().Which.Arguments.Should().Equal("push", "origin", refspec);
    }

    [Fact]
    public async Task RunAsync_BranchPushed_ReplyDoneWithDiffRefAndResultLine()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.Status, reply.DiffRef, Body = Encoding.UTF8.GetString(reply.Body.Span) }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Done,
            DiffRef = WorktreeGit.TipSha,
            Body = "done\n\nbranch " + Branch(job) + " pushed at " + WorktreeGit.TipSha + "\n",
        });
    }

    [Fact]
    public async Task RunAsync_ChangedPaths_SortedOrdinally()
    {
        // Arrange
        _git.ChangedPaths = ["src/b.cs", "README.md", "src/a.cs", "docs/x.md"];
        var job = await WorktreeJobAsync();

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.FilesChanged.Should().Equal("README.md", "docs/x.md", "src/a.cs", "src/b.cs");
    }

    [Fact]
    public async Task RunAsync_ChangedPaths_DiffedBaseToTipWithoutRenames()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Git("diff").Should().ContainSingle().Which.Arguments.Should()
            .Equal("diff", "--name-only", "-z", "--no-renames", WorktreeGit.BaseSha + "..." + WorktreeGit.TipSha);
    }

    [Fact]
    public async Task RunAsync_MoreThan200ChangedPaths_First200AndTotalInBody()
    {
        // Arrange
        _git.ChangedPaths = [.. Enumerable.Range(0, 250).Select(i => $"f/{i:D3}.txt").Reverse()];
        var job = await WorktreeJobAsync();

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { First = reply.FilesChanged![0], Last = reply.FilesChanged[^1], reply.FilesChanged.Count, Total = Encoding.UTF8.GetString(reply.Body.Span).Contains("files_changed: first 200 of 250", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { First = "f/000.txt", Last = "f/199.txt", Count = 200, Total = true });
    }

    [Fact]
    public async Task RunAsync_NothingChanged_DoneNoFilesNoDiffRefNoPush()
    {
        // Arrange
        _git.StatusAfterRun = string.Empty;
        _git.Ahead = 0;
        _git.ChangedPaths = [];
        var job = await WorktreeJobAsync();

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.Status, reply.FilesChanged, reply.DiffRef, Pushes = Git("push").Count, Body = Encoding.UTF8.GetString(reply.Body.Span) }
            .Should().BeEquivalentTo(new { Status = ReportStatus.Done, FilesChanged = Array.Empty<string>(), DiffRef = (string?)null, Pushes = 0, Body = "done\n\n" });
    }

    [Fact]
    public async Task RunAsync_NothingChanged_WorktreeRemovedAndBranchDeleted()
    {
        // Arrange
        _git.StatusAfterRun = string.Empty;
        _git.Ahead = 0;
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { Removed = IndexOf(c => Is(c, "worktree", "remove", WorktreePath(job))) >= 0, Deleted = IndexOf(c => Is(c, "branch", "-D", Branch(job))) >= 0 }
            .Should().BeEquivalentTo(new { Removed = true, Deleted = true });
    }

    [Fact]
    public async Task RunAsync_InPlaceJob_NoWorktreeOrBranchCommand()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert: pre-flight's rev-parse is the only git call (the hook self-test of spec 15 is not git)
        _h.Processes.Calls.Where(c => c.FileName == "git").Select(RecordingProcessRunner.SubCommand).Should().Equal("rev-parse");
    }

    [Fact]
    public async Task RunAsync_InPlaceJob_NoFilesNoDiffRef()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.FilesChanged, reply.DiffRef, Body = Encoding.UTF8.GetString(reply.Body.Span) }
            .Should().BeEquivalentTo(new { FilesChanged = Array.Empty<string>(), DiffRef = (string?)null, Body = "done\n\n" });
    }

    [Fact]
    public async Task RunAsync_WorktreeJob_NoRunningInPlaceWarning()
    {
        // Arrange
        var job = await WorktreeJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        _h.Log.AtLevel(LogLevel.Warning).Should().NotContain(e => e.Message.Contains("running in place", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_ModelTimedOut_FinishStillCommitsAndPushes()
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<Zyggy.Core.Models.ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Failed(RunFailureReason.Timeout, "timeout", "partial"));
        var job = await WorktreeJobAsync();

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.Status, reply.DiffRef, Commits = Git("commit").Count, Pushes = Git("push").Count }
            .Should().BeEquivalentTo(new { Status = ReportStatus.Timeout, DiffRef = WorktreeGit.TipSha, Commits = 1, Pushes = 1 });
    }

    // Spec 18 slice 8 (AC-18): a job with base.
    private Task<Model> BaseJobAsync(string baseBranch = "feature/shop", string? kind = null) =>
        JobRunnerHarness.JobAsync(new JobFields(_project.Root, Worktree: true, Base: baseBranch, JobType: kind));

    // Spec 64 slice 5: a mandate job of kind review on its mandate's branch.
    private Task<Model> ReviewJobAsync(bool mandate = true, string kind = "review") =>
        JobRunnerHarness.JobAsync(new JobFields(_project.Root, Worktree: true, Base: "feature/shop", Mandate: mandate ? EnvelopeId.Parse("01K7QZ0000000000000000000A") : null, JobType: kind));

    private string ReviewFile(Model job, string name) => Path.Join(WorktreePath(job), "artifacts", name);

    // AC-11: review.base names the default branch, the merge base and the head, and is there when the model starts.
    [Fact]
    public async Task RunAsync_ReviewMandateJob_ReviewBaseWrittenBeforeTheModel()
    {
        // Arrange
        var job = await ReviewJobAsync();
        string? seen = null;
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            seen = File.Exists(ReviewFile(job, "review.base")) ? File.ReadAllText(ReviewFile(job, "review.base")) : null;
            return JobRunnerHarness.Succeeded("ok");
        });

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        seen.Should().Be("main " + WorktreeGit.BaseSha + " " + WorktreeGit.TipSha + "\n");
    }

    // AC-11: the diff is git's own, written straight to artifacts/review.diff: no external diff, no text conversion, from the merge base.
    [Fact]
    public async Task RunAsync_ReviewMandateJob_DiffWrittenByGitFromTheMergeBaseWithoutExternalDiffOrTextConversion()
    {
        // Arrange
        var job = await ReviewJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new
        {
            MergeBase = Git("merge-base").Select(c => c.Arguments).ToList(),
            Diff = Git("diff").Where(c => c.Arguments.Any(a => a.StartsWith("--output=", StringComparison.Ordinal))).Select(c => c.Arguments).ToList(),
        }.Should().BeEquivalentTo(new
        {
            MergeBase = new[] { new[] { "merge-base", "refs/remotes/origin/main", WorktreeGit.TipSha } },
            Diff = new[] { new[] { "diff", "--no-ext-diff", "--no-textconv", "--no-color", "--output=" + ReviewFile(job, "review.diff"), WorktreeGit.BaseSha + ".." + WorktreeGit.TipSha } },
        }, o => o.WithStrictOrdering());
    }

    // AC-19: whatever the run left in the tree, the node never commits or pushes a review run; the worktree goes, forced, with its branch.
    [Fact]
    public async Task RunAsync_ReviewMandateJobLeftChanges_NoCommitNoPush_WorktreeForceRemovedBranchDeleted()
    {
        // Arrange: a changed tracked file, a new file and a commit the run made itself
        _git.StatusAfterRun = " M src/a.txt\0?? src/new.txt\0";
        var job = await ReviewJobAsync();

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new
        {
            reply.Status,
            Writes = Git("add").Count + Git("commit").Count + Git("push").Count,
            Removed = Git("worktree").Where(c => Is(c, "remove")).Select(c => c.Arguments).Single(),
            Deleted = Git("branch").Select(c => c.Arguments).Single(),
            reply.DiffRef,
            reply.FilesChanged,
        }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Done,
            Writes = 0,
            Removed = new[] { "worktree", "remove", "--force", WorktreePath(job) },
            Deleted = new[] { "branch", "-D", Branch(job) },
            DiffRef = (string?)null,
            FilesChanged = Array.Empty<string>(),
        }, o => o.WithStrictOrdering());
    }

    // The review rules hold for a mandate job of kind review only: another kind, or job_type review without a mandate, runs as today.
    [Theory]
    [InlineData(true, "review", 1, 0)]
    [InlineData(false, "review", 0, 1)]
    [InlineData(true, "build", 0, 1)]
    public async Task RunAsync_ReviewRulesOnlyForAMandateReviewJob(bool mandate, string kind, int mergeBases, int pushes)
    {
        // Arrange
        var job = await ReviewJobAsync(mandate, kind);

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { MergeBases = Git("merge-base").Count, Pushes = Git("push").Count(c => c.Arguments[^1] == "refs/heads/" + Branch(job) + ":refs/heads/" + Branch(job)) }
            .Should().BeEquivalentTo(new { MergeBases = mergeBases, Pushes = pushes });
    }

    [Fact]
    public async Task RunAsync_WithBase_AddsNewBranchFromTheBaseOnOrigin()
    {
        // Arrange
        var job = await BaseJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Git("worktree").Should().ContainSingle(c => Is(c, "add"))
            .Which.Arguments.Should().Equal("worktree", "add", "-b", Branch(job), WorktreePath(job), WorktreeGit.FeatureSha);
    }

    // Spec 64 Behavior 1 row 3 (AC-3; replaces spec 59 AC-6's failure for every kind): a kind that needs the branch fails before the model.
    [Theory]
    [InlineData("verify")]
    [InlineData("review")]
    [InlineData("merge")]
    [InlineData("release")]
    [InlineData("deploy")]
    public async Task RunAsync_WithBaseAbsentOnOrigin_KindNeedsTheBranch_FailedGitErrorBase_NoLocalFallback_ModelNeverStarted(string kind)
    {
        // Arrange
        _git.OriginFeatureExists = false;
        var job = await BaseJobAsync(kind: kind);

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new
        {
            reply.Status,
            reply.Reason,
            Body = Encoding.UTF8.GetString(reply.Body.Span),
            LocalLookedUp = Git("rev-parse").Any(c => c.Arguments[^1] == "refs/heads/feature/shop"),
            Worktree = Git("worktree").Count,
            Model = _h.Model.ReceivedCalls().Count(),
        }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Failed,
            Reason = "git_error",
            Body = "git_error: base: origin/feature/shop not found; a " + kind + " step needs the branch\n",
            LocalLookedUp = false,
            Worktree = 0,
            Model = 0,
        });
    }

    // Spec 59 AC-6 / spec 64 edge cases: when the fetch failed, its first error line comes first, as the cause.
    [Fact]
    public async Task RunAsync_WithBaseAbsentAfterAFailedFetch_BodyCarriesTheFetchErrorLine()
    {
        // Arrange
        _git.OriginFeatureExists = false;
        _git.Failing.Add("fetch");
        var job = await BaseJobAsync(kind: "verify");

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Encoding.UTF8.GetString(reply.Body.Span).Should().Be("git_error: base: origin/feature/shop not found (fatal: fetch failed); a verify step needs the branch\n");
    }

    // AC-4: a missing base with a protected name is refused before any writing git command (no worktree, no commit, no push).
    [Theory]
    [InlineData("trunk", "trunk")]
    [InlineData("MAIN", "main")]
    [InlineData("master", "main")]
    [InlineData("dev", "main")]
    [InlineData("Release/1.0", "main")]
    [InlineData("release/2", "main")]
    public async Task RunAsync_WithProtectedBaseAbsentOnOrigin_RejectedBranchRefused_NothingWritten(string baseBranch, string defaultBranch)
    {
        // Arrange: "trunk" is git's default branch here, absent on the origin
        _git.OriginHeadBranch = defaultBranch;
        _git.OriginMainExists = defaultBranch == "main";
        var job = await BaseJobAsync(baseBranch, "build");

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new
        {
            reply.Status,
            reply.Reason,
            Body = Encoding.UTF8.GetString(reply.Body.Span),
            Writes = Git("worktree").Count + Git("commit").Count + Git("push").Count + Git("branch").Count,
            Model = _h.Model.ReceivedCalls().Count(),
        }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Rejected,
            Reason = "branch_refused",
            Body = "branch_refused: base: " + baseBranch + " is a protected branch and is never created\n",
            Writes = 0,
            Model = 0,
        });
    }

    // AC-4: the node's registry entry names the default branch too.
    [Fact]
    public async Task RunAsync_WithBaseAbsentThatIsTheRegistryDefault_RejectedBranchRefused()
    {
        // Arrange
        _h.Registry.Replace(Zyggy.Core.Tests.Registry.RegistryDocumentTests.Central() with
        {
            Projects = [new Zyggy.Core.Registry.RegistryProject("shop", _project.Root.Replace('\\', '/'), "Develop", [], [], null)],
        });
        var job = await JobRunnerHarness.JobAsync(new JobFields("shop", Worktree: true, Base: "develop", JobType: "build"));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.Status, Body = Encoding.UTF8.GetString(reply.Body.Span), Worktree = Git("worktree").Count }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Rejected,
            Body = "branch_refused: base: develop is a protected branch and is never created\n",
            Worktree = 0,
        });
    }

    // AC-4: row 5, no default branch to start from.
    [Fact]
    public async Task RunAsync_WithBaseAbsentAndNoDefaultBranch_FailedGitErrorBase_ModelNeverStarted()
    {
        // Arrange
        _git.NoDefaultBranch = true;
        var job = await BaseJobAsync(kind: "build");

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.Status, reply.Reason, Body = Encoding.UTF8.GetString(reply.Body.Span), Worktree = Git("worktree").Count, Model = _h.Model.ReceivedCalls().Count() }
            .Should().BeEquivalentTo(new
            {
                Status = ReportStatus.Failed,
                Reason = "git_error",
                Body = "git_error: base: origin/feature/shop not found and no default branch to start from\n",
                Worktree = 0,
                Model = 0,
            });
    }

    // AC-1 (row 4): a build on a missing base starts from the default branch; its done push creates the base.
    [Theory]
    [InlineData("build")]
    [InlineData("correct")]
    public async Task RunAsync_WithBaseAbsent_BuildOrCorrect_StartsFromDefault_PushCreatesTheBase_BodySaysSo(string kind)
    {
        // Arrange
        _git.OriginFeatureExists = false;
        var job = await BaseJobAsync(kind: kind);

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new
        {
            reply.Status,
            Start = Git("worktree").SingleOrDefault(c => Is(c, "add"))?.Arguments[^1],
            Pushes = Git("push").Select(c => c.Arguments[^1]).ToList(),
            Body = Encoding.UTF8.GetString(reply.Body.Span),
        }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Done,
            Start = WorktreeGit.BaseSha,
            Pushes = new[] { "refs/heads/" + Branch(job) + ":refs/heads/" + Branch(job), "refs/heads/" + Branch(job) + ":refs/heads/feature/shop" },
            Body = "done\n\nbase: origin/feature/shop not found, started from origin/main at 1111111; this run creates feature/shop when it pushes\n"
                + "branch " + Branch(job) + " pushed at " + WorktreeGit.TipSha + "\nbase: created origin/feature/shop\n",
        });
    }

    // AC-3 (row 4): a brief, and a job without job_type, start from the default branch and never create the base.
    [Theory]
    [InlineData("brief")]
    [InlineData(null)]
    public async Task RunAsync_WithBaseAbsent_NotACreator_StartsFromDefault_BaseNeverPushed(string? kind)
    {
        // Arrange
        _git.OriginFeatureExists = false;
        var job = await BaseJobAsync(kind: kind);

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new
        {
            reply.Status,
            Start = Git("worktree").SingleOrDefault(c => Is(c, "add"))?.Arguments[^1],
            BasePushed = Git("push").Any(c => c.Arguments[^1].EndsWith(":refs/heads/feature/shop", StringComparison.Ordinal)),
            Body = Encoding.UTF8.GetString(reply.Body.Span),
        }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Done,
            Start = WorktreeGit.BaseSha,
            BasePushed = false,
            Body = "done\n\nbase: origin/feature/shop not found, started from origin/main at 1111111; this run creates feature/shop when it pushes\n"
                + "branch " + Branch(job) + " pushed at " + WorktreeGit.TipSha + "\nbranch feature/shop not created: only a build or correct step creates it\n",
        });
    }

    // Row 4 without an origin default: the local default branch is the start, and the line names it without origin/.
    [Fact]
    public async Task RunAsync_WithBaseAbsent_OnlyALocalDefault_StartsFromIt_LineNamesIt()
    {
        // Arrange
        _git.OriginFeatureExists = false;
        _git.OriginMainExists = false;
        var job = await BaseJobAsync(kind: "build");

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Encoding.UTF8.GetString(reply.Body.Span).Should().StartWith("done\n\nbase: origin/feature/shop not found, started from main at 1111111; this run creates feature/shop when it pushes\n");
    }

    // Row 4, a failed fetch: its line comes first, as the cause.
    [Fact]
    public async Task RunAsync_WithBaseAbsentAfterAFailedFetch_Build_StartLineCarriesTheFetchErrorLine()
    {
        // Arrange
        _git.OriginFeatureExists = false;
        _git.Failing.Add("fetch");
        var job = await BaseJobAsync(kind: "build");

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Encoding.UTF8.GetString(reply.Body.Span).Should().StartWith("done\n\nbase: origin/feature/shop not found (fatal: fetch failed), started from origin/main at 1111111;");
    }

    // A done run that is not ahead never touches the missing base; the start line still says where it started.
    [Fact]
    public async Task RunAsync_WithBaseAbsent_NotAhead_NothingPushed_StartLineOnly()
    {
        // Arrange
        _git.OriginFeatureExists = false;
        _git.StatusAfterRun = "";
        _git.Ahead = 0;
        var job = await BaseJobAsync(kind: "build");

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { Body = Encoding.UTF8.GetString(reply.Body.Span), Pushes = Git("push").Count }.Should().BeEquivalentTo(new
        {
            Body = "done\n\nbase: origin/feature/shop not found, started from origin/main at 1111111; this run creates feature/shop when it pushes\n",
            Pushes = 0,
        });
    }

    // Two runs racing to create the base: the second push is refused; the result stays on zyggy/<id>, status unchanged.
    [Fact]
    public async Task RunAsync_WithBaseAbsent_CreatePushRefused_DoneResultIsTheJobBranch()
    {
        // Arrange
        _git.OriginFeatureExists = false;
        _git.FeaturePushRefused = true;
        var job = await BaseJobAsync(kind: "build");

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.Status, Body = Encoding.UTF8.GetString(reply.Body.Span) }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Done,
            Body = "done\n\nbase: origin/feature/shop not found, started from origin/main at 1111111; this run creates feature/shop when it pushes\n"
                + "branch " + Branch(job) + " pushed at " + WorktreeGit.TipSha + "\nbranch feature/shop not updated (moved meanwhile); the result is " + Branch(job) + "\n",
        });
    }

    // A continued job (spec 59 slice 6) on a missing base starts from the continued branch, and its done build creates the base.
    [Fact]
    public async Task RunAsync_WithBaseAbsentAndContinue_StartsFromTheContinuedBranch_PushCreatesTheBase()
    {
        // Arrange
        const string Earlier = "01JQ7Z0000000000000000000A";
        const string ContinuedSha = "4444444444444444444444444444444444444444";
        _git.OriginFeatureExists = false;
        _git.Refs["refs/remotes/origin/zyggy/" + Earlier] = ContinuedSha;
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, Worktree: true, Base: "feature/shop", Continue: EnvelopeId.Parse(Earlier), JobType: "build"));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new
        {
            Start = Git("worktree").SingleOrDefault(c => Is(c, "add"))?.Arguments[^1],
            Created = Encoding.UTF8.GetString(reply.Body.Span).EndsWith("\nbase: created origin/feature/shop\n", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Start = ContinuedSha, Created = true });
    }

    // Spec 67 BR-9 (AC-9): git cannot list the origin's job branches — the continue finds none and is refused before the model.
    [Fact]
    public async Task RunAsync_ContinueAndBranchListingFails_RejectedNoBranchFound()
    {
        // Arrange
        const string Earlier = "01JQ7Z0000000000000000000A";
        _git.Refs["refs/remotes/origin/zyggy/" + Earlier] = "4444444444444444444444444444444444444444";
        _git.Failing.Add("for-each-ref");
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, Worktree: true, Description: "go on", Continue: EnvelopeId.Parse(Earlier)));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        (reply.Reason, Encoding.UTF8.GetString(reply.Body.Span)).Should().Be(("branch_refused", "branch_refused: continue: no branch on the origin ends in " + Earlier + "\n"));
    }

    [Fact]
    public async Task RunAsync_WithBase_PushesTheSameLocalRefToBaseUnforced_BeforeTheBranchIsDeleted()
    {
        // Arrange
        var job = await BaseJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new
        {
            Pushes = Git("push").Select(c => string.Join(' ', c.Arguments)).ToList(),
            BeforeDelete = IndexOf(c => Is(c, "push") && c.Arguments[^1].EndsWith(":refs/heads/feature/shop", StringComparison.Ordinal)) < IndexOf(c => Is(c, "branch", "-D")),
        }.Should().BeEquivalentTo(new
        {
            Pushes = new[]
            {
                "push origin refs/heads/" + Branch(job) + ":refs/heads/" + Branch(job),
                "push origin refs/heads/" + Branch(job) + ":refs/heads/feature/shop",
            },
            BeforeDelete = true,
        });
    }

    [Fact]
    public async Task RunAsync_WithBaseFastForwarded_DoneAndBodyNamesIt()
    {
        // Arrange
        var job = await BaseJobAsync();

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.Status, Body = Encoding.UTF8.GetString(reply.Body.Span) }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Done,
            Body = "done\n\nbranch " + Branch(job) + " pushed at " + WorktreeGit.TipSha + "\nbranch feature/shop fast-forwarded to " + WorktreeGit.TipSha + "\n",
        });
    }

    [Fact]
    public async Task RunAsync_WithBaseRefused_StillDoneWithDiffRef_BodyNamesTheJobBranchAsResult()
    {
        // Arrange
        _git.FeaturePushRefused = true;
        var job = await BaseJobAsync();

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.Status, reply.Reason, reply.DiffRef, Body = Encoding.UTF8.GetString(reply.Body.Span) }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Done,
            Reason = (string?)null,
            DiffRef = WorktreeGit.TipSha,
            Body = "done\n\nbranch " + Branch(job) + " pushed at " + WorktreeGit.TipSha + "\nbranch feature/shop not updated (moved meanwhile); the result is " + Branch(job) + "\n",
        });
    }

    // Spec 59 AC-8 (slice 5): a run that did not end done pushes zyggy/<id> only; base is never touched.
    [Theory]
    [InlineData(RunFailureReason.Timeout, "timeout", ReportStatus.Timeout, "timeout")]
    [InlineData(RunFailureReason.ClaudeError, "error_max_turns", ReportStatus.Failed, "claude_error")]
    public async Task RunAsync_WithBaseAndRunNotDone_OnlyTheJobBranchPushed_BodySaysBaseNotUpdated(RunFailureReason failure, string detail, ReportStatus status, string reason)
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>()).Returns(JobRunnerHarness.Failed(failure, detail, "partial"));
        var job = await BaseJobAsync();

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new
        {
            reply.Status,
            reply.Reason,
            reply.DiffRef,
            Pushes = Git("push").Select(c => string.Join(' ', c.Arguments)).ToList(),
            Tail = Encoding.UTF8.GetString(reply.Body.Span).EndsWith(
                "branch " + Branch(job) + " pushed at " + WorktreeGit.TipSha + "\nbranch feature/shop not updated: run " + EnvelopeWire.ToWire(status) + "\n",
                StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new
        {
            Status = status,
            Reason = reason,
            DiffRef = WorktreeGit.TipSha,
            Pushes = new[] { "push origin refs/heads/" + Branch(job) + ":refs/heads/" + Branch(job) },
            Tail = true,
        });
    }

    [Fact]
    public async Task RunAsync_WithBaseTheDefaultBranch_OnlyTheJobBranchPushed()
    {
        // Arrange
        var job = await BaseJobAsync("main");

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { Pushes = Git("push").Count, Line = Encoding.UTF8.GetString(reply.Body.Span).EndsWith("\nbranch main not updated: default branch\n", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Pushes = 1, Line = true });
    }

    [Fact]
    public async Task RunAsync_WithBaseAndNoCommits_NothingPushed()
    {
        // Arrange
        _git.StatusAfterRun = "";
        _git.Ahead = 0;
        var job = await BaseJobAsync();

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Git("push").Should().BeEmpty();
    }
}
