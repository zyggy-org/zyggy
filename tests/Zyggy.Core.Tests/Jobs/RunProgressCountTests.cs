using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Jobs;
using Zyggy.Core.Models;
using Zyggy.Core.Processes;

namespace Zyggy.Core.Tests.Jobs;

// Spec 67 slice 3, AC-4 (BR-4): a worktree run's commits and files, counted with git that takes no lock; a failure gives no counts; a
// run that is not a worktree run is never counted.
public sealed class RunProgressCountTests
{
    private static readonly EnvelopeId Job = EnvelopeId.Parse("01J8Y3N7Q2X9Z4A5B6C7D8E9F0");

    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] CountCalls =
    [
        "--no-optional-locks rev-list --count abc..HEAD",
        "--no-optional-locks diff --name-only -z --no-renames abc",
        "--no-optional-locks ls-files -z --others --exclude-standard",
    ];

    private static readonly string[] WorktreeOnly = ["/wt"];

    private readonly FakeTimeProvider _clock = new(T0);

    private readonly IProcessRunner _processes = Substitute.For<IProcessRunner>();

    private readonly List<ProcessSpec> _calls = [];

    // AC-4: commits from rev-list, files as the union of the changed and the new paths; each call names --no-optional-locks first.
    [Fact]
    public async Task DueAsync_WorktreeRun_CountsCommitsAndDistinctFilesWithoutLock()
    {
        // Arrange
        Answer(revList: "3\n", diff: "a.txt\0b.txt\0\n", others: "b.txt\0c.txt\0\n");
        RunProgress progress = Started(worktree: "/wt", start: "abc");

        // Act
        ProgressFields fields = (await progress.DueAsync(CancellationToken.None)).Single().Fields;

        // Assert
        new
        {
            fields.Commits,
            fields.FilesTouched,
            Arguments = _calls.Select(c => string.Join(' ', c.Arguments)).ToArray(),
            Folders = _calls.Select(c => c.WorkingDirectory).Distinct().ToArray(),
        }.Should().BeEquivalentTo(new
        {
            Commits = (int?)3,
            FilesTouched = (int?)3,
            Arguments = CountCalls,
            Folders = WorktreeOnly,
        });
    }

    // AC-4: when any of the three git calls fails, or the count is not a number, the record has neither count.
    [Theory]
    [InlineData("rev-list")]
    [InlineData("diff")]
    [InlineData("ls-files")]
    [InlineData("not a number")]
    public async Task DueAsync_GitFails_NoCounts(string failing)
    {
        // Arrange
        Answer(revList: failing == "not a number" ? "x\n" : "1\n", diff: "a\0", others: string.Empty, failing: failing);
        RunProgress progress = Started(worktree: "/wt", start: "abc");

        // Act
        ProgressFields fields = (await progress.DueAsync(CancellationToken.None)).Single().Fields;

        // Assert
        (fields.Commits, fields.FilesTouched).Should().Be(((int?)null, (int?)null));
    }

    // AC-4: git that cannot be started gives no counts and no exception.
    [Fact]
    public async Task DueAsync_GitThrows_NoCounts()
    {
        // Arrange
        _processes.RunAsync(Arg.Any<ProcessSpec>(), Arg.Any<CancellationToken>()).Returns<ProcessResult>(_ => throw new InvalidOperationException("no git"));
        RunProgress progress = Started(worktree: "/wt", start: "abc");

        // Act
        ProgressFields fields = (await progress.DueAsync(CancellationToken.None)).Single().Fields;

        // Assert
        fields.Commits.Should().BeNull();
    }

    // AC-4: a run without a worktree, or without its start point, is not counted and git is not called.
    [Theory]
    [InlineData(null, "abc")]
    [InlineData("/wt", null)]
    public async Task DueAsync_NotAWorktreeRun_NoGitNoCounts(string? worktree, string? start)
    {
        // Arrange
        Answer(revList: "1\n", diff: string.Empty, others: string.Empty);
        RunProgress progress = Started(worktree, start);

        // Act
        ProgressFields fields = (await progress.DueAsync(CancellationToken.None)).Single().Fields;

        // Assert
        (fields.Commits, _calls.Count).Should().Be(((int?)null, 0));
    }

    // AC-4: a run with no stream line yet is neither counted nor due.
    [Fact]
    public async Task DueAsync_NoStreamLineYet_NoGitNothingDue()
    {
        // Arrange
        Answer(revList: "1\n", diff: string.Empty, others: string.Empty);
        var progress = new RunProgress(_clock, git: new GitClient(_processes, new GitClientOptions(), _clock));
        using IDisposable run = progress.Start(Job, new RunLimits(T0, 30, 60, null, () => TimeSpan.Zero) { Worktree = "/wt", StartPoint = "abc" });

        // Act
        IReadOnlyList<DueRecord> due = await progress.DueAsync(CancellationToken.None);

        // Assert
        (due.Count, _calls.Count).Should().Be((0, 0));
    }

    // A started run with one stream line; the registration lives as long as the test.
    private RunProgress Started(string? worktree, string? start)
    {
        var progress = new RunProgress(_clock, git: new GitClient(_processes, new GitClientOptions(), _clock));
        _ = progress.Start(Job, new RunLimits(T0, 30, 60, null, () => TimeSpan.Zero) { Worktree = worktree, StartPoint = start });
        progress.Observe(Job, new StreamFacts(1, T0, null, null));
        return progress;
    }

    private void Answer(string revList, string diff, string others, string? failing = null)
    {
        _processes.RunAsync(Arg.Any<ProcessSpec>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            ProcessSpec spec = call.Arg<ProcessSpec>();
            _calls.Add(spec);
            string command = spec.Arguments[1];
            string output = command switch { "rev-list" => revList, "diff" => diff, _ => others };
            return Task.FromResult(new ProcessResult(command == failing ? 128 : 0, output, string.Empty, false, false, false, TimeSpan.Zero));
        });
    }
}
