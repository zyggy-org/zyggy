using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Processes;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Jobs;

/// <summary>
/// Spec 62 slice 11: the node's clone of a <c>project_add</c> job that passed every check, over a recorded git — one <c>git clone</c> with
/// no shell and a 10-minute limit in the <c>devRoots</c> entry (AC-18), the half-made folder removed when it fails, git's error line in the
/// body (AC-23), one clone per target folder at a time, and a rescan once the project is there.
/// </summary>
public sealed class ProjectAddCloneTests : IDisposable
{
    private const string Prefix = "https://git.example.test/alice/";

    private const string Url = Prefix + "shop.git";

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("zyggy-project-add-clone-");

    private readonly JobRunnerHarness _h = new();

    public ProjectAddCloneTests() =>
        _h.NodePolicy = _h.NodePolicy with { DevRoots = [_root.FullName], CloneFrom = [Prefix] };

    private string Target => Path.Combine(_root.FullName, "shop");

    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_root.FullName, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        _root.Delete(recursive: true);
    }

    // AC-18: the clone is git itself, given the URL after --, in the root, with the clone's own 10-minute limit (not git's 2 minutes).
    [Fact]
    public async Task RunAsync_ProjectAddPassesChecks_RunsOneGitCloneInRootWithTenMinuteLimit()
    {
        // Arrange
        _h.Processes.Hook = CreateTargetOn("clone", RecordingProcessRunner.Ok());

        // Act
        await RunAsync();

        // Assert
        ProcessSpec clone = _h.Processes.CallsOf("clone").Should().ContainSingle().Subject;
        new { clone.FileName, clone.Arguments, clone.WorkingDirectory, clone.Timeout }.Should().BeEquivalentTo(
            new { FileName = "git", Arguments = new[] { "clone", "--", Url, "shop" }, WorkingDirectory = _root.FullName, Timeout = TimeSpan.FromMinutes(10) });
    }

    // AC-18: a repository without .claude/ gets an empty one, the node rescans (so a job by the name resolves) and reports done.
    [Fact]
    public async Task RunAsync_CloneSucceeds_AddsClaudeFolderRescansAndReportsDone()
    {
        // Arrange
        var rescans = 0;
        _h.Processes.Hook = CreateTargetOn("clone", RecordingProcessRunner.Ok());

        // Act
        JobReply reply = await RunAsync(rescan: _ => Interlocked.Increment(ref rescans));

        // Assert
        new { reply.Status, reply.Reason, Body = Body(reply), Claude = Directory.Exists(Path.Combine(Target, ".claude")), Rescans = rescans }.Should().BeEquivalentTo(
            new { Status = ReportStatus.Done, Reason = (string?)null, Body = $"project shop at {Target}, published\n", Claude = true, Rescans = 1 });
    }

    // AC-23: a clone that fails after git made the folder ends failed / git_error with git's error line, and that folder — the only one
    // this run created — is removed.
    [Fact]
    public async Task RunAsync_CloneFailsAfterMakingFolder_FailedGitErrorFolderRemoved()
    {
        // Arrange
        _h.Processes.Hook = CreateTargetOn("clone", RecordingProcessRunner.Fail(128, "Cloning into 'shop'...\nfatal: repository 'https://git.example.test/alice/shop.git/' not found\n"));

        // Act
        JobReply reply = await RunAsync();

        // Assert
        new { reply.Status, reply.Reason, Body = Body(reply), TargetExists = Directory.Exists(Target) }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Failed,
            Reason = "git_error",
            Body = "git_error: clone (fatal: repository 'https://git.example.test/alice/shop.git/' not found)\n",
            TargetExists = false,
        });
    }

    // AC-23: a clone killed at its limit says so and leaves no folder.
    [Fact]
    public async Task RunAsync_CloneTimesOut_FailedGitErrorTimedOutFolderRemoved()
    {
        // Arrange
        _h.Processes.Hook = CreateTargetOn("clone", new ProcessResult(null, string.Empty, string.Empty, TimedOut: true, StartFailed: false, StdoutTruncated: false, TimeSpan.FromMinutes(10)));

        // Act
        JobReply reply = await RunAsync();

        // Assert
        new { reply.Status, Body = Body(reply), TargetExists = Directory.Exists(Target) }.Should().BeEquivalentTo(
            new { Status = ReportStatus.Failed, Body = "git_error: clone (timed out after 10 min)\n", TargetExists = false });
    }

    // Spec 62 §8: one node-wide lock per target folder — a second project_add for the same folder while the first clones is refused locked,
    // and starts no second clone.
    [Fact]
    public async Task RunAsync_SecondJobWhileFirstClones_FailedLockedNoSecondClone()
    {
        // Arrange
        using var cloning = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _h.Processes.Hook = spec =>
        {
            if (RecordingProcessRunner.SubCommand(spec) != "clone")
            {
                return null;
            }

            cloning.Set();
            release.Wait(TimeSpan.FromSeconds(30));
            Directory.CreateDirectory(Target);
            return RecordingProcessRunner.Ok();
        };
        JobRunner runner = _h.Build();
        Task<JobReply> first = Task.Run(async () => await runner.RunAsync(await JobAsync(), CancellationToken.None));
        cloning.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // Act
        JobReply second = await runner.RunAsync(await JobAsync(), CancellationToken.None);
        release.Set();
        await first;

        // Assert
        new { second.Status, second.Reason, Body = Body(second), Clones = _h.Processes.CallsOf("clone").Count() }.Should().BeEquivalentTo(
            new { Status = ReportStatus.Failed, Reason = "locked", Body = $"locked: {Target}\n", Clones = 1 });
    }

    // Spec 62 §8: the folder lock ends with its run, so the owner can send the same project_add again after a failed clone.
    [Fact]
    public async Task RunAsync_SameJobAgainAfterFailedClone_ClonesAgain()
    {
        // Arrange
        _h.Processes.Hook = CreateTargetOn("clone", RecordingProcessRunner.Fail(128, "fatal: unable to access the repository\n"));
        JobRunner runner = _h.Build();
        await runner.RunAsync(await JobAsync(), CancellationToken.None);

        // Act
        JobReply again = await runner.RunAsync(await JobAsync(), CancellationToken.None);

        // Assert
        new { again.Reason, Clones = _h.Processes.CallsOf("clone").Count() }.Should().BeEquivalentTo(new { Reason = "git_error", Clones = 2 });
    }

    private static Task<Zyggy.Core.Envelope.Envelope> JobAsync() =>
        JobRunnerHarness.JobAsync(new JobFields("shop", Kind: JobKind.ProjectAdd, CloneUrl: Url), "Add the project shop.\n");

    private async Task<JobReply> RunAsync(Action<CancellationToken>? rescan = null)
    {
        JobRunner runner = _h.Build();
        if (rescan is not null)
        {
            runner.RescanAfterAdd = ct =>
            {
                rescan(ct);
                return Task.CompletedTask;
            };
        }

        return await runner.RunAsync(await JobAsync(), CancellationToken.None);
    }

    // git makes the target folder before it answers, as a real clone does, with a read-only file in it as git's object files are on Windows.
    private Func<ProcessSpec, ProcessResult?> CreateTargetOn(string subCommand, ProcessResult result) => spec =>
    {
        if (RecordingProcessRunner.SubCommand(spec) != subCommand)
        {
            return null;
        }

        string objects = Directory.CreateDirectory(Path.Combine(Target, ".git", "objects")).FullName;
        string pack = Path.Combine(objects, "pack-1.pack");
        File.WriteAllText(pack, "half\n");
        File.SetAttributes(pack, FileAttributes.ReadOnly);
        return result;
    };

    private static string Body(JobReply reply) => System.Text.Encoding.UTF8.GetString(reply.Body.Span);
}
