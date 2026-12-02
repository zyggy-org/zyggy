using System.Text;

using Microsoft.Extensions.Logging;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Models;
using Zyggy.Core.Registry;
using Zyggy.Core.Runs;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Core.Tests.Registry;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Jobs;

/// <summary>Plan 06 Steps 1–2: the §6 pipeline of one claimed job over substitutes.</summary>
public sealed class JobRunnerTests : IDisposable
{
    private readonly ScratchProject _project = ScratchProject.Create();

    private readonly JobRunnerHarness _h = new();

    public void Dispose() => _project.Dispose();

    [Fact]
    public async Task RunAsync_ProjectPathWithGitAndClaude_RunsModelOnceInThatDirectoryAndRepliesDone()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        await _h.Model.Received(1).RunAsync(Arg.Is<ModelRunRequest>(r => r.WorkingDirectory == _project.Root), Arg.Any<CancellationToken>());
        reply.Status.Should().Be(ReportStatus.Done);
        reply.Reason.Should().BeNull();
    }

    public static TheoryData<string, string> BadProjects() => new()
    {
        { "relative", "unknown name" },
        { "missing", "missing" },
        { "no-git", "not a git repository" },
        { "no-claude", "no .claude" },
        { "registry-name", "unknown name" },
    };

    [Fact]
    public async Task RunAsync_KnownName_RunsInResolvedPath()
    {
        // Arrange
        _h.Registry.Replace(RegistryDocumentTests.Central() with
        {
            Projects = [new RegistryProject("calizr", _project.Root.Replace('\\', '/'), "main", [], [], null)],
        });
        var job = await JobRunnerHarness.JobAsync(new JobFields("calizr"));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        _h.Request().WorkingDirectory.Should().Be(_project.Root);
        reply.Status.Should().Be(ReportStatus.Done);
    }

    [Fact]
    public async Task RunAsync_PathOutsideDevRoots_RejectedUnknownProjectModelNeverStarted()
    {
        // Arrange
        _h.NodePolicy = _h.NodePolicy with { DevRoots = [Path.Combine(Path.GetTempPath(), "zyggy-unit-elsewhere")] };
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Rejected);
        reply.Reason.Should().Be("unknown_project");
        Encoding.UTF8.GetString(reply.Body.Span).Should().Be("unknown_project: outside devRoots\n");
        await _h.Model.DidNotReceiveWithAnyArgs().RunAsync(default!, TestContext.Current.CancellationToken);
        _h.Processes.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_UnknownName_RejectedBodyUnknownName()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields("no-such-project"));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Rejected);
        Encoding.UTF8.GetString(reply.Body.Span).Should().Be("unknown_project: unknown name\n");
        await _h.Model.DidNotReceiveWithAnyArgs().RunAsync(default!, TestContext.Current.CancellationToken);
    }

    // AC-11 (spec 62): a name the snapshot lacks is looked up again after the node's rescan, asked for since the run's start; found, it runs.
    [Fact]
    public async Task RunAsync_NameFoundOnlyAfterRescan_RunsInResolvedPath()
    {
        // Arrange
        var asked = new List<DateTimeOffset>();
        _h.RescanOnMiss = (since, _) =>
        {
            asked.Add(since);
            _h.Registry.Replace(RegistryDocumentTests.Central() with
            {
                Projects = [new RegistryProject("billing", _project.Root.Replace('\\', '/'), "main", [], [], null)],
            });
            return Task.CompletedTask;
        };
        var job = await JobRunnerHarness.JobAsync(new JobFields("billing"));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        var folders = _h.Model.ReceivedCalls().Select(c => ((ModelRunRequest)c.GetArguments()[0]!).WorkingDirectory).ToArray();
        new { reply.Status, Folders = folders, Asked = asked }
            .Should().BeEquivalentTo(new { Status = ReportStatus.Done, Folders = new[] { _project.Root }, Asked = new[] { JobRunnerHarness.T } });
    }

    // AC-11 (spec 62): a name still unknown after the rescan is rejected as before, after exactly one rescan.
    [Fact]
    public async Task RunAsync_NameUnknownAfterRescan_RejectedUnknownNameOneRescan()
    {
        // Arrange
        var rescans = 0;
        _h.RescanOnMiss = (_, _) =>
        {
            rescans++;
            return Task.CompletedTask;
        };
        var job = await JobRunnerHarness.JobAsync(new JobFields("no-such-project"));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.Status, Body = Encoding.UTF8.GetString(reply.Body.Span), Rescans = rescans }
            .Should().BeEquivalentTo(new { Status = ReportStatus.Rejected, Body = "unknown_project: unknown name\n", Rescans = 1 });
    }

    // AC-11 (spec 62): only a name miss rescans; a path outside devRoots or a resolved folder without .claude never does.
    [Theory]
    [InlineData("outside")]
    [InlineData("no-claude")]
    public async Task RunAsync_RefusedForAnotherCheck_NoRescan(string kind)
    {
        // Arrange
        using var noClaude = ScratchProject.WithoutClaude();
        var rescans = 0;
        _h.RescanOnMiss = (_, _) =>
        {
            rescans++;
            return Task.CompletedTask;
        };
        _h.Registry.Replace(RegistryDocumentTests.Central() with
        {
            Projects = [new RegistryProject("calizr", noClaude.Root.Replace('\\', '/'), "main", [], [], null)],
        });
        var job = await JobRunnerHarness.JobAsync(new JobFields(kind == "outside" ? Path.Combine(Path.GetTempPath(), "zyggy-unit-elsewhere", "x") : "calizr"));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        (reply.Status, rescans).Should().Be((ReportStatus.Rejected, 0));
    }

    [Theory]
    [MemberData(nameof(BadProjects))]
    public async Task RunAsync_BadProject_RejectedUnknownProjectWithoutModelCall(string kind, string check)
    {
        // Arrange
        using var noGit = ScratchProject.WithoutGit();
        using var noClaude = ScratchProject.WithoutClaude();
        var project = kind switch
        {
            "relative" => "src/x",
            "missing" => Path.Combine(_project.Root, "does-not-exist"),
            "no-git" => noGit.Root,
            "no-claude" => noClaude.Root,
            _ => "calizr",
        };
        if (kind == "no-git")
        {
            _h.Processes.On("rev-parse", RecordingProcessRunner.Fail(128, "fatal: not a git repository"));
        }

        var job = await JobRunnerHarness.JobAsync(new JobFields(project));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Rejected);
        reply.Reason.Should().Be("unknown_project");
        Encoding.UTF8.GetString(reply.Body.Span).Should().Be($"unknown_project: {check}\n");
        await _h.Model.DidNotReceiveWithAnyArgs().RunAsync(default!, TestContext.Current.CancellationToken);
        var warning = _h.Log.AtLevel(LogLevel.Warning).Should().ContainSingle().Subject;
        warning.Message.Should().Contain(job.Header.Id.Value).And.Contain(check);
        _h.Log.Messages.Should().NotContain(m => m.Contains(ScratchProject.MarkerFileName, StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_AgentPresent_PromptNamesTheSubagent()
    {
        // Arrange
        _project.WithAgent("env-debugger");
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, Agent: "env-debugger"));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Done);
        _h.Request().Prompt.Should().Contain("Use the env-debugger subagent for this task.");
    }

    [Theory]
    [InlineData("db-migrator")]
    [InlineData("../../etc/passwd")]
    [InlineData("env debugger")]
    [InlineData("agents/x")]
    public async Task RunAsync_AgentAbsentOrUnsafe_RejectedUnknownAgent(string agent)
    {
        // Arrange
        _project.WithAgent("env-debugger");
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, Agent: agent));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Rejected);
        reply.Reason.Should().Be("unknown_agent");
        await _h.Model.DidNotReceiveWithAnyArgs().RunAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RunAsync_NotAJob_ThrowsArgumentException()
    {
        // Arrange
        var header = new EnvelopeHeader(TestKeys.Acme1.Tenant, EnvelopeId.New(JobRunnerHarness.T), JobRunnerHarness.HomeLaptop, JobRunnerHarness.Central, JobRunnerHarness.T, InReplyTo: EnvelopeId.New(JobRunnerHarness.T));
        var report = Model.CreateReport(header, new ReportFields(ReportStatus.Done), "ok\n"u8.ToArray());

        // Act
        var act = () => _h.Build().RunAsync(report, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    // Spec 61 slice 3: the limit is the runner's awake clock (AwakeTimeTests); it comes from the job, else the policy, else the test
    // override, and it ends the model through the request's limit signal once that much awake time has passed.
    [Theory]
    [InlineData(10, null, 600)]
    [InlineData(null, null, 1800)]
    [InlineData(10, 2, 2)]
    public async Task RunAsync_TimeoutFromJobElsePolicy_LimitSignalledAfterThatAwakeTime(int? jobMinutes, int? overrideSeconds, int expectedSeconds)
    {
        // Arrange
        _h.Options.TimeoutOverride = overrideSeconds is { } s ? TimeSpan.FromSeconds(s) : null;
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, TimeoutMinutes: jobMinutes));
        var signalled = new List<bool>();
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var token = call.Arg<ModelRunRequest>().LimitReached;
            AwakeSeconds(expectedSeconds - 1);
            signalled.Add(token.IsCancellationRequested);
            AwakeSeconds(1);
            signalled.Add(token.IsCancellationRequested);
            return JobRunnerHarness.Succeeded("done\n");
        });

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        signalled.Should().Equal(false, true);
    }

    // The machine awake: one-second steps, so no gap between two of the runner's notes looks like sleep.
    private void AwakeSeconds(int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            _h.Clock.Advance(TimeSpan.FromSeconds(1));
        }
    }

    [Fact]
    public async Task RunAsync_StartedFinished_FromFakeClock()
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _h.Clock.Advance(TimeSpan.FromSeconds(65));
            return JobRunnerHarness.Succeeded("done\n");
        });
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Started.Should().Be(JobRunnerHarness.T);
        (reply.Finished - reply.Started).Should().Be(TimeSpan.FromSeconds(65));
    }

    [Fact]
    public async Task RunAsync_LogsOncePerStateChange()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        _h.Log.Messages.Where(m => m.Contains(": started in ", StringComparison.Ordinal)).Should().ContainSingle();
        _h.Log.Messages.Where(m => m.Contains(": finished ", StringComparison.Ordinal)).Should().ContainSingle();
        _h.Log.Entries.Should().HaveCount(2);
        foreach (var entry in _h.Log.Entries)
        {
            var scope = entry.Scopes.OfType<IReadOnlyDictionary<string, object>>().Should().ContainSingle().Subject;
            scope.Should().Contain("tenant", "acme").And.Contain("machine", "home-laptop").And.Contain("phase", "run").And.Contain("jobId", job.Header.Id.Value);
        }
    }

    [Fact]
    public async Task RunAsync_LockHeldByAnother_FailedLockedWithoutModelCall()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));
        using var other = ProjectLock.TryAcquire(_project.Root, EnvelopeId.New(JobRunnerHarness.T), 1, JobRunnerHarness.T);

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Failed);
        reply.Reason.Should().Be("locked");
        Encoding.UTF8.GetString(reply.Body.Span).Should().Be($"locked: {_project.LockPath}\n");
        await _h.Model.DidNotReceiveWithAnyArgs().RunAsync(default!, TestContext.Current.CancellationToken);
        _h.Log.AtLevel(LogLevel.Warning).Should().ContainSingle();
    }

    [Fact]
    public async Task RunAsync_Done_LockReleasedAfterwards()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Done);
        ProjectLock.IsHeld(_project.Root).Should().BeFalse();
        File.Exists(_project.LockPath).Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_LockIsHeldDuringTheModelCall()
    {
        // Arrange
        bool? heldDuring = null;
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            heldDuring = ProjectLock.IsHeld(_project.Root);
            return JobRunnerHarness.Succeeded("done\n");
        });
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        heldDuring.Should().BeTrue();
    }

    public static TheoryData<Exception> RunnerExceptions() => new()
    {
        new InvalidOperationException("secret body text leaks here"),
        new IOException("secret body text leaks here"),
    };

    [Theory]
    [MemberData(nameof(RunnerExceptions))]
    public async Task RunAsync_ModelRunnerThrows_FailedClaudeErrorRunnerExceptionNeverThrows(Exception thrown)
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(thrown);
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        var type = thrown.GetType().Name;
        reply.Status.Should().Be(ReportStatus.Failed);
        reply.Reason.Should().Be("claude_error");
        Encoding.UTF8.GetString(reply.Body.Span).Should().Be($"claude_error: runner_exception {type}\n");
        var error = _h.Log.AtLevel(LogLevel.Error).Should().ContainSingle().Subject;
        error.Message.Should().Contain(type).And.NotContain(thrown.Message);
        error.Exception.Should().BeNull();
        ProjectLock.IsHeld(_project.Root).Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_CallerCancelled_PropagatesOperationCanceledAndReleasesLock()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>()).Returns<ModelRunResult>(_ =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var act = () => _h.Build().RunAsync(job, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        ProjectLock.IsHeld(_project.Root).Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_PreFlightRejected_NoLockFileCreated()
    {
        // Arrange
        using var noClaude = ScratchProject.WithoutClaude();
        var job = await JobRunnerHarness.JobAsync(new JobFields(noClaude.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Rejected);
        Directory.Exists(Path.Combine(noClaude.Root, ".claude")).Should().BeFalse();
        File.Exists(_project.LockPath).Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_Succeeded_ReplyCarriesCostTurnsTokensModelAndEmptyFilesChanged()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.CostUsd.Should().Be(0.42m);
        reply.NumTurns.Should().Be(12);
        reply.InputTokens.Should().Be(1200);
        reply.OutputTokens.Should().Be(300);
        reply.Model.Should().Be("claude-sonnet-4-5");
        reply.FilesChanged.Should().NotBeNull().And.BeEmpty();
        reply.DiffRef.Should().BeNull();
    }

    [Fact]
    public async Task RunAsync_Succeeded_BodyIsExtractedSummaryPlusNewline()
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Succeeded("I read the logs.\n\n## REPORT\nsummary: fixed\nfiles_changed: []"));
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        Encoding.UTF8.GetString(reply.Body.Span).Should().Be("## REPORT\nsummary: fixed\nfiles_changed: []\n");
    }

    // Spec 60 AC-2: the reply carries the cache counts and the node's turn limit.
    [Fact]
    public async Task RunAsync_Succeeded_ReplyCarriesCacheTokensAndNodeTurnLimit()
    {
        // Arrange
        _h.NodePolicy = _h.NodePolicy with { MaxTurns = 40 };
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Succeeded("ok") with { CacheWriteTokens = 25000L, CacheReadTokens = 49279L });
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.NumTurns, reply.MaxTurns, reply.CacheWriteTokens, reply.CacheReadTokens }
            .Should().BeEquivalentTo(new { NumTurns = 12, MaxTurns = 40, CacheWriteTokens = 25000, CacheReadTokens = 49279 });
    }

    // Spec 60 AC-2: the job's own lower limit is the one reported; a higher one is capped by the node's.
    [Theory]
    [InlineData(20, 20)]
    [InlineData(500, 60)]
    public async Task RunAsync_JobMaxTurns_ReplyCarriesTheLimitThatApplied(int jobMaxTurns, int expected)
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, MaxTurns: jobMaxTurns));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.MaxTurns.Should().Be(expected);
    }

    // Spec 60 AC-3: a run cut at the turn limit still reports the turns used, the limit and the tokens.
    [Fact]
    public async Task RunAsync_ErrorMaxTurns_ReplyKeepsTurnsUsedLimitAndTokens()
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Failed(RunFailureReason.ClaudeError, "error_max_turns") with { NumTurns = 61, InputTokens = 90L, OutputTokens = 40L, CacheWriteTokens = 7L, CacheReadTokens = 8L });
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { reply.Status, reply.NumTurns, reply.MaxTurns, reply.InputTokens, reply.OutputTokens, reply.CacheWriteTokens, reply.CacheReadTokens }
            .Should().BeEquivalentTo(new { Status = ReportStatus.Failed, NumTurns = 61, MaxTurns = 60, InputTokens = 90, OutputTokens = 40, CacheWriteTokens = 7, CacheReadTokens = 8 });
    }

    [Fact]
    public async Task RunAsync_TokensOverIntMax_Clamped()
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Succeeded("ok") with { InputTokens = 5_000_000_000L, OutputTokens = 3L });
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.InputTokens.Should().Be(int.MaxValue);
        reply.OutputTokens.Should().Be(3);
    }

    [Fact]
    public async Task RunAsync_Timeout_StatusTimeoutReasonTimeoutBodyKeepsPartialText()
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Failed(RunFailureReason.Timeout, "timeout", "Looking at the logs…"));
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, TimeoutMinutes: 10));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Timeout);
        reply.Reason.Should().Be("timeout");
        Encoding.UTF8.GetString(reply.Body.Span).Should().Be("timeout after 10 min\n\nLooking at the logs…\n");
        reply.CostUsd.Should().BeNull();
        reply.NumTurns.Should().BeNull();
    }

    [Theory]
    [InlineData("error_during_execution")]
    [InlineData("not_found")]
    [InlineData("exit_1")]
    [InlineData("no_result")]
    [InlineData("output_too_large")]
    public async Task RunAsync_ClaudeErrorDetail_FailedClaudeErrorBodyFirstLine(string detail)
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Failed(RunFailureReason.ClaudeError, detail));
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Failed);
        reply.Reason.Should().Be("claude_error");
        Encoding.UTF8.GetString(reply.Body.Span).Should().Be($"claude_error: {detail}\n\n(no output)\n");
    }

    [Fact]
    public async Task RunAsync_OtherFailureReason_MappedToClaudeErrorWithWarning()
    {
        // Arrange
        _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(JobRunnerHarness.Failed(RunFailureReason.GitError, "exit_128"));
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Reason.Should().Be("claude_error");
        _h.Log.AtLevel(LogLevel.Warning).Should().ContainSingle().Which.Message.Should().Contain("git_error");
    }

    public static TheoryData<string> EveryPath() => ["done", "timeout", "claude_error", "git_error", "rejected", "locked", "exception"];

    [Theory]
    [MemberData(nameof(EveryPath))]
    public async Task RunAsync_EveryReply_ReasonIsNullOrOneOfNineWireStrings(string path)
    {
        // Arrange
        var fields = new JobFields(path == "rejected" ? "calizr" : _project.Root);
        using var held = path == "locked" ? ProjectLock.TryAcquire(_project.Root, EnvelopeId.New(JobRunnerHarness.T), 1, JobRunnerHarness.T) : null;
        var calls = _h.Model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>());
        switch (path)
        {
            case "timeout":
                calls.Returns(JobRunnerHarness.Failed(RunFailureReason.Timeout, "timeout"));
                break;
            case "claude_error":
                calls.Returns(JobRunnerHarness.Failed(RunFailureReason.ClaudeError, "no_result"));
                break;
            case "git_error":
                calls.Returns(JobRunnerHarness.Failed(RunFailureReason.GitError, "exit_128"));
                break;
            case "exception":
                calls.ThrowsAsync(new InvalidOperationException());
                break;
        }

        var job = await JobRunnerHarness.JobAsync(fields);

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        if (reply.Reason is { } reason)
        {
            RunFailureReasonWire.TryFromWire(reason, out _).Should().BeTrue();
            reason.Should().NotBe("dlp_filter").And.NotBe("budget_exceeded").And.NotBe("schema_unsupported").And.NotBe("git_error");
        }
        else
        {
            reply.Status.Should().Be(ReportStatus.Done);
        }
    }

    [Fact]
    public async Task RunAsync_TranscriptPath_IsNodeDirRunsTenantJobId()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        _h.Request().TranscriptPath.Should().Be(Path.Join(_h.Options.NodeDir, "runs", "acme", job.Header.Id.Value + ".jsonl"));
    }

    [Fact]
    public async Task RunAsync_NodeDirNull_UsesPerOsDefault()
    {
        // Arrange
        _h.Options.NodeDir = null;
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        _h.Request().TranscriptPath.Should().Be(TranscriptPaths.For(TranscriptPaths.DefaultNodeDir(), TestKeys.Acme1.Tenant, job.Header.Id));
    }

    [Fact]
    public async Task RunAsync_OldTranscriptsOfOwnTenant_DeletedYesterdayKeptOtherTenantUntouched()
    {
        // Arrange
        var old = Transcript("acme", "a.jsonl", TimeSpan.FromDays(31));
        var recent = Transcript("acme", "b.jsonl", TimeSpan.FromDays(1));
        var foreign = Transcript("globex", "c.jsonl", TimeSpan.FromDays(40));
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        File.Exists(old).Should().BeFalse();
        File.Exists(recent).Should().BeTrue();
        File.Exists(foreign).Should().BeTrue();
        _h.Log.Messages.Should().ContainSingle(m => m.StartsWith("transcripts: removed", StringComparison.Ordinal))
            .Which.Should().Be("transcripts: removed 1 older than 30 d");
    }

    // Spec 62 §7: a job's inbox folder (its placed attachment) is removed with its transcript, after 30 days; this tenant's only.
    [Fact]
    public async Task RunAsync_OldInboxFoldersOfOwnTenant_DeletedRecentAndOtherTenantKept()
    {
        // Arrange
        var old = InboxFolder("acme", "01M3HJXWQ0OLD0000000000000", TimeSpan.FromDays(31));
        var recent = InboxFolder("acme", "01M3HJXWQ0NEW0000000000000", TimeSpan.FromDays(1));
        var foreign = InboxFolder("globex", "01M3HJXWQ0FOREIGN000000000", TimeSpan.FromDays(40));
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { Old = Directory.Exists(old), Recent = Directory.Exists(recent), Foreign = Directory.Exists(foreign) }
            .Should().BeEquivalentTo(new { Old = false, Recent = true, Foreign = true });
    }

    [Fact]
    public async Task RunAsync_NoOldTranscripts_NoSweepLogLine()
    {
        // Arrange
        Transcript("acme", "b.jsonl", TimeSpan.FromDays(1));
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        _h.Log.Messages.Should().NotContain(m => m.StartsWith("transcripts:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_ClockThrowsDuringSweep_FailedClaudeErrorRunnerException()
    {
        // Arrange: started (1st), lock timestamp (2nd), sweep (3rd) — the sweep's read throws
        _h.ClockOverride = new ThrowingClock(_h.Clock, throwOnCall: 3);
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Failed);
        Encoding.UTF8.GetString(reply.Body.Span).Should().Be("claude_error: runner_exception InvalidOperationException\n");
        ProjectLock.IsHeld(_project.Root).Should().BeFalse();
        await _h.Model.DidNotReceiveWithAnyArgs().RunAsync(default!, TestContext.Current.CancellationToken);
    }

    private string InboxFolder(string tenant, string id, TimeSpan age)
    {
        var folder = Path.Join(_h.Options.NodeDir, "inbox", tenant, id);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Join(folder, "brief.txt"), "notes\n");
        Directory.SetLastWriteTimeUtc(folder, (JobRunnerHarness.T - age).UtcDateTime);
        return folder;
    }

    private string Transcript(string tenant, string name, TimeSpan age)
    {
        var directory = Path.Join(_h.Options.NodeDir, "runs", tenant);
        Directory.CreateDirectory(directory);
        var path = Path.Join(directory, name);
        File.WriteAllText(path, "{}\n");
        File.SetLastWriteTimeUtc(path, (JobRunnerHarness.T - age).UtcDateTime);
        return path;
    }

    private sealed class ThrowingClock(TimeProvider inner, int throwOnCall) : TimeProvider
    {
        private int _calls;

        public override DateTimeOffset GetUtcNow() =>
            ++_calls == throwOnCall ? throw new InvalidOperationException("clock fault") : inner.GetUtcNow();
    }
}
