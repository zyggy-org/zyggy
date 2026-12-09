using System.Diagnostics;
using System.Globalization;
using System.Text;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Policy;
using Zyggy.Core.Processes;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 65 slice 2 (AC-5, AC-6, AC-23): a progress record never outlives its job, never harms it, and a forged one is never shown. The
/// home laptop is the production node composition (the listener with the job runner and <c>tools/fake-claude</c>, lingering after its
/// stream) over its own checkout of a local bare repository; Central's <c>zyggy</c> runs in process over a second checkout. Only the rate's
/// clock is a <see cref="FakeTimeProvider"/>; a failing push is the decorated process runner answering <c>git push</c> with a refusal.
/// </summary>
[Trait("Category", "Integration")]
public sealed class JobProgressLifecycleTests : IAsyncLifetime
{
    private const string PublishFailed = "progress: publish failed for ";

    private static readonly string[] OnlyX = ["src/x.txt"];

    private readonly HookedProcessRunner _hooks = TestHost.Hooks();

    private readonly RecordingLoggerProvider _log = new();

    private CliHarness _harness = null!;

    private WorktreeProject _project = null!;

    private BusRepoFixture Bus => _harness.Bus;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        _harness = await CliHarness.CreateAsync(ct);
        _project = await WorktreeProject.CreateAsync(Bus, ct);
    }

    public async ValueTask DisposeAsync()
    {
        _project?.Dispose();
        _log.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-23: the running job's record is on main while it runs; after its report progress/ holds no file of it, and the commit that added
    // the report is the commit that removed the record.
    [Fact]
    public async Task ModelJob_Reported_ReportCommitRemovesItsRecord()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var rateClock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        SeededJob job = await SeedJobAsync(CliHarness.HomeLaptop, claimed: false, ct);
        await using ServiceProvider node = BuildNode(rateClock);
        BusListener listener = node.GetRequiredService<BusListener>();
        Task<IReadOnlyList<string>>? whileRunning = null;
        _hooks.BeforeRun = spec =>
        {
            if (spec.FileName == FakeClaude.ExecutablePath && whileRunning is null)
            {
                whileRunning = Task.Run(async () =>
                {
                    await WaitForStreamEndAsync(job, ct);
                    await listener.ProcessOnceAsync(ct);
                    return await ProgressFilesOnMainAsync(CliHarness.HomeLaptop, ct);
                }, ct);
            }

            return Task.CompletedTask;
        };

        // Act
        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);

        // Assert
        IReadOnlyList<string> during = await whileRunning!;
        string report = (await ReportOnMainAsync(job, ct)).Path;
        string added = await CommitOfAsync("A", report, ct);
        string removed = during.Count == 1 ? await CommitOfAsync("D", during[0], ct) : "none";
        new
        {
            During = during.Count,
            After = (await ProgressFilesOnMainAsync(CliHarness.HomeLaptop, ct)).Count,
            SameCommit = added.Length > 0 && added == removed,
        }.Should().BeEquivalentTo(new { During = 1, After = 0, SameCommit = true });
    }

    // Constraints ("progress never blocks a report"): when the record cannot be removed in the report's commit (its git rm fails), or a
    // file planted in progress/ under an envelope name is locked and cannot be read, the report is still written, done, without an Error;
    // what was not removed is left for the prune.
    [Theory]
    [InlineData("rm-fails")]
    [InlineData("planted-locked")]
    public async Task ModelJob_RecordCannotBeRemoved_ReportStillWritten(string row)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob job = await SeedJobAsync(CliHarness.HomeLaptop, claimed: false, ct);
        await using ServiceProvider node = BuildNode(new FakeTimeProvider(DateTimeOffset.UtcNow));
        BusListener listener = node.GetRequiredService<BusListener>();
        FileStream? locked = null;
        Task? published = null;
        _hooks.BeforeRun = spec =>
        {
            if (spec.FileName == FakeClaude.ExecutablePath && published is null)
            {
                published = Task.Run(async () =>
                {
                    await WaitForStreamEndAsync(job, ct);
                    await listener.ProcessOnceAsync(ct);
                    string planted = Path.Combine(Bus.CloneDir, BusPaths.EnvelopeFile(BusPaths.Progress(CliHarness.Acme, CliHarness.HomeLaptop), EnvelopeId.New(DateTimeOffset.UtcNow)));
                    locked = row == "planted-locked" ? new FileStream(planted, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None) : null;
                    _hooks.Override = s => row == "rm-fails" && HookedProcessRunner.SubCommand(s) == "rm" && s.Arguments.Any(a => a.Contains("/progress/", StringComparison.Ordinal))
                        ? new ProcessResult(1, string.Empty, "fatal: refused by the test", false, false, false, TimeSpan.Zero)
                        : null;
                }, ct);
            }

            return Task.CompletedTask;
        };

        // Act
        BusStartupResult started;
        try
        {
            started = await listener.StartAsync(ct);
            await published!;
        }
        finally
        {
            _hooks.Override = null;
            locked?.Dispose();
        }

        // Assert
        new
        {
            Started = started,
            Errors = _log.AtLevel(LogLevel.Error).Select(e => e.Message).ToArray(),
            (await ReportOnMainAsync(job, ct)).Report.Report!.Status,
        }.Should().BeEquivalentTo(new { Started = BusStartupResult.Clean, Errors = Array.Empty<string>(), Status = ReportStatus.Done });
    }

    // Progress never harms the node (full-suite finding of the review correction): a stop that arrives while a progress write runs git does
    // not cut the write in the middle (a killed `git add` leaves `.git/index.lock` and every later write of the node fails): the started
    // write is finished, its record is on main and the checkout holds no index.lock.
    [Fact]
    public async Task ModelJob_StopDuringProgressWrite_WriteFinishedNoIndexLock()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob job = await SeedJobAsync(CliHarness.HomeLaptop, claimed: false, ct);
        await using ServiceProvider node = BuildNode(new FakeTimeProvider(DateTimeOffset.UtcNow));
        BusListener listener = node.GetRequiredService<BusListener>();
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task<int>? afterStop = null;
        _hooks.BeforeRun = spec =>
        {
            if (spec.FileName == FakeClaude.ExecutablePath && afterStop is null)
            {
                afterStop = Task.Run(async () =>
                {
                    await WaitForStreamEndAsync(job, ct);
                    _hooks.Override = s =>
                    {
                        if (HookedProcessRunner.SubCommand(s) == "add" && s.Arguments.Any(a => a.Contains("/progress/", StringComparison.Ordinal)))
                        {
                            stopping.Cancel();
                        }

                        return null;
                    };
                    try
                    {
                        await listener.ProcessOnceAsync(stopping.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        // the stop; what matters is what the write left behind
                    }

                    _hooks.Override = null;
                    return (await ProgressFilesOnMainAsync(CliHarness.HomeLaptop, ct)).Count;
                }, ct);
            }

            return Task.CompletedTask;
        };

        // Act
        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);

        // Assert
        new
        {
            RecordOnMain = await afterStop!,
            IndexLock = File.Exists(Path.Combine(Bus.CloneDir, ".git", "index.lock")),
        }.Should().BeEquivalentTo(new { RecordOnMain = 1, IndexLock = false });
    }

    // AC-23: a node start removes its own record of a job it does not run and its own record older than 24 hours, and leaves another
    // machine's record alone.
    [Fact]
    public async Task NodeStart_LeftoverRecords_OwnRemovedOthersKept()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob notRun = await SeedJobAsync(CliHarness.WorkLaptop, claimed: true, ct);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        await SeedRecordAsync(CliHarness.HomeLaptop, CliHarness.HomeLaptop, notRun.Id, now.AddMinutes(-3), ct);
        await SeedRecordAsync(CliHarness.HomeLaptop, CliHarness.HomeLaptop, EnvelopeId.New(now.AddHours(-26)), now.AddHours(-25), ct);
        await SeedRecordAsync(CliHarness.WorkLaptop, CliHarness.WorkLaptop, notRun.Id, now.AddMinutes(-3), ct);
        await using ServiceProvider node = BuildNode(new FakeTimeProvider(now));

        // Act
        (await node.GetRequiredService<BusListener>().StartAsync(ct)).Should().Be(BusStartupResult.Clean);

        // Assert
        new
        {
            Own = (await ProgressFilesOnMainAsync(CliHarness.HomeLaptop, ct)).Count,
            Other = (await ProgressFilesOnMainAsync(CliHarness.WorkLaptop, ct)).Count,
        }.Should().BeEquivalentTo(new { Own = 0, Other = 1 });
    }

    // AC-23 (BR-7): a job that runs no model (command, fetch, project_add) and a session task publish no record, also with a pass while
    // they are handled; each non-model job is answered by its report, the session task waits for a session and is not run.
    [Theory]
    [InlineData("command", 1, true)]
    [InlineData("fetch", 1, true)]
    [InlineData("project_add", 1, true)]
    [InlineData("session", 0, false)]
    public async Task NonModelJobOrSessionTask_Pass_ProgressFolderStaysEmpty(string row, int handledExpected, bool reportedExpected)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        NodeConfiguration configuration = TestHost.NodeConfigurationFor(Bus, CliHarness.HomeLaptop) with
        {
            Commands = new Dictionary<string, NodeCommand>(StringComparer.Ordinal) { ["inside"] = new(["git", "rev-parse", "--is-inside-work-tree"], 1) },
        };
        await using ServiceProvider node = BuildNode(new FakeTimeProvider(DateTimeOffset.UtcNow), configuration);
        BusListener listener = node.GetRequiredService<BusListener>();
        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        JobFields fields = row switch
        {
            "command" => new JobFields(_project.Path, TimeoutMinutes: 2, Kind: JobKind.Command, Command: "inside"),
            "fetch" => new JobFields(_project.Path, TimeoutMinutes: 2, Kind: JobKind.Fetch, FetchPath: "README.md", FetchRef: "main"),
            "project_add" => new JobFields("newproj", Kind: JobKind.ProjectAdd, CloneUrl: "https://example.invalid/acme/newproj.git"),
            _ => new JobFields(_project.Path, AllowedTools: ["Read"], TimeoutMinutes: 60, Deliver: JobDelivery.Session),
        };
        SeededJob job = await Bus.SeedSignedJobAsync(CliHarness.Central, CliHarness.HomeLaptop, TestKeys.Acme1, _harness.Store, row + "\n", fields: fields, ct: ct);
        (await node.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();

        // Act
        int handled = await listener.ProcessOnceAsync(ct);

        // Assert
        new
        {
            Handled = handled,
            Reported = await HasReportOnMainAsync(job, ct),
            Files = (await ProgressFilesOnMainAsync(CliHarness.HomeLaptop, ct)).Count,
        }.Should().BeEquivalentTo(new { Handled = handledExpected, Reported = reportedExpected, Files = 0 });
    }

    // AC-5: with every push refused during two passes the run's report, status, cost and branch (a worktree job: the files it changed and
    // its pushed zyggy/<id> branch) are those of the run with a working remote; exactly one Warning `progress: publish failed` for the
    // streak; the pass after the remote works again publishes the record.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task ModelJob_PushRefusedDuringTwoPasses_RunUnharmedOneWarningNextPassPublishes(bool refusePush, int warnings)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var rateClock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        SeededJob job = await SeedJobAsync(CliHarness.HomeLaptop, claimed: false, ct, worktree: true);
        await using ServiceProvider node = BuildNode(rateClock, edits: "+src/x.txt\tx");
        BusListener listener = node.GetRequiredService<BusListener>();
        Task<int>? recovered = null;
        _hooks.BeforeRun = spec =>
        {
            if (spec.FileName == FakeClaude.ExecutablePath && recovered is null)
            {
                recovered = Task.Run(async () =>
                {
                    await WaitForStreamEndAsync(job, ct);
                    _hooks.Override = s => refusePush && HookedProcessRunner.SubCommand(s) == "push" ? new ProcessResult(1, string.Empty, "remote: refused by the test", false, false, false, TimeSpan.Zero) : null;
                    await listener.ProcessOnceAsync(ct);
                    rateClock.Advance(TimeSpan.FromMinutes(10));
                    await listener.ProcessOnceAsync(ct);
                    _hooks.Override = null;
                    rateClock.Advance(TimeSpan.FromMinutes(10));
                    await listener.ProcessOnceAsync(ct);
                    return (await ProgressFilesOnMainAsync(CliHarness.HomeLaptop, ct)).Count;
                }, ct);
            }

            return Task.CompletedTask;
        };

        // Act
        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);

        // Assert
        int recordAfterRecovery = await recovered!;
        Model report = (await ReportOnMainAsync(job, ct)).Report;
        new
        {
            report.Report!.Status,
            report.Report.Reason,
            report.Report.CostUsd,
            report.Report.FilesChanged,
            BranchFile = await _project.OriginGitAsync(["show", "refs/heads/zyggy/" + job.Id.Value + ":src/x.txt"], ct),
            BranchParent = await _project.ResolveAsync(_project.OriginDir, "refs/heads/zyggy/" + job.Id.Value + "^", ct),
            RecordAfterRecovery = recordAfterRecovery,
            Warnings = _log.AtLevel(LogLevel.Warning).Count(e => e.Message.StartsWith(PublishFailed + job.Id.Value + ": ", StringComparison.Ordinal)),
            RecordAfterReport = (await ProgressFilesOnMainAsync(CliHarness.HomeLaptop, ct)).Count,
        }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Done,
            Reason = (string?)null,
            CostUsd = 0.5442797500000001m,
            FilesChanged = OnlyX,
            BranchFile = "x",
            BranchParent = await _project.ResolveAsync(_project.OriginDir, "refs/heads/main", ct),
            RecordAfterRecovery = 1,
            Warnings = warnings,
            RecordAfterReport = 0,
        });
    }

    // AC-5, BR-4 and the log-once rule: while the remote refuses every push, six passes inside one rate interval make one progress commit
    // (the deferred commit goes with the next write), no Error line for the progress write and one Warning for the streak.
    [Fact]
    public async Task ModelJob_PushRefusedForSixPasses_OneCommitNoErrorOneWarning()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var rateClock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        SeededJob job = await SeedJobAsync(CliHarness.HomeLaptop, claimed: false, ct);
        await using ServiceProvider node = BuildNode(rateClock, lingerMs: 45000);
        BusListener listener = node.GetRequiredService<BusListener>();
        Task<string>? refused = null;
        _hooks.BeforeRun = spec =>
        {
            if (spec.FileName == FakeClaude.ExecutablePath && refused is null)
            {
                refused = Task.Run(async () =>
                {
                    await WaitForStreamEndAsync(job, ct);
                    _hooks.Override = s => HookedProcessRunner.SubCommand(s) == "push" ? new ProcessResult(1, string.Empty, "remote: refused by the test", false, false, false, TimeSpan.Zero) : null;
                    foreach (int _ in Enumerable.Range(0, 6))
                    {
                        await listener.ProcessOnceAsync(ct);
                        rateClock.Advance(TimeSpan.FromSeconds(10));
                    }

                    _hooks.Override = null;
                    return await Bus.RunGitAsync(Bus.CloneDir, ["log", "--format=%s", "HEAD"], ct);
                }, ct);
            }

            return Task.CompletedTask;
        };

        // Act
        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);

        // Assert
        string subjects = await refused!;
        new
        {
            Commits = subjects.Split('\n').Count(s => s.StartsWith("acme progress ", StringComparison.Ordinal)),
            Errors = _log.AtLevel(LogLevel.Error).Count(e => e.Message.Contains(" progress ", StringComparison.Ordinal)),
            Warnings = _log.AtLevel(LogLevel.Warning).Count(e => e.Message.StartsWith(PublishFailed + job.Id.Value + ": ", StringComparison.Ordinal)),
        }.Should().BeEquivalentTo(new { Commits = 1, Errors = 0, Warnings = 1 });
    }

    // AC-6: a record that does not verify, whose from is not the folder's machine, whose file name is not its id, or whose machine does
    // not hold the job's claim is not shown by `zyggy status --id` and is counted in the board's trailer; an accepted record is shown and
    // not counted.
    [Theory]
    [InlineData("accepted", true, 0)]
    [InlineData("tampered", false, 1)]
    [InlineData("from-other-machine", false, 1)]
    [InlineData("renamed", false, 1)]
    [InlineData("not-the-holder", false, 1)]
    public async Task StatusIdAndWork_RecordOfCase_ShownOnlyWhenAcceptedOtherwiseCounted(string row, bool shown, int counted)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob job = await SeedJobAsync(CliHarness.HomeLaptop, claimed: true, ct);
        DateTimeOffset created = DateTimeOffset.UtcNow.AddMinutes(-2);
        await SeedCaseAsync(row, job.Id, created, ct);

        // Act
        var (statusExit, status) = await _harness.RunAsync(["status", "--id", job.Id.Value], _harness.CentralNodeJson, extraEnvironment: CliHarness.HealthAt(CliHarness.ClosedHealthUrl()), ct: ct);
        var (workExit, work) = await _harness.RunAsync(["work"], _harness.CentralNodeJson, ct: ct);

        // Assert
        string trailer = counted.ToString(CultureInfo.InvariantCulture) + " status or progress file(s) not shown: the signature or the writer rule failed";
        new
        {
            StatusExit = statusExit,
            WorkExit = workExit,
            Shown = status.Stdout.Contains("progress  record 1, ", StringComparison.Ordinal),
            Counted = counted == 0 ? !work.Stdout.Contains("not shown", StringComparison.Ordinal) : work.Stdout.Split('\n').Contains(trailer),
        }.Should().BeEquivalentTo(new { StatusExit = 0, WorkExit = 0, Shown = shown, Counted = true }, status.Stdout + "\n---\n" + work.Stdout);
    }

    // One seeded record per AC-6 row.
    private Task SeedCaseAsync(string row, EnvelopeId job, DateTimeOffset created, CancellationToken ct) => row switch
    {
        "accepted" => SeedRecordAsync(CliHarness.HomeLaptop, CliHarness.HomeLaptop, job, created, ct),
        "tampered" => SeedRecordAsync(CliHarness.HomeLaptop, CliHarness.HomeLaptop, job, created, ct, tamper: true),
        "from-other-machine" => SeedRecordAsync(CliHarness.HomeLaptop, CliHarness.WorkLaptop, job, created, ct),
        "renamed" => SeedRecordAsync(CliHarness.HomeLaptop, CliHarness.HomeLaptop, job, created, ct, renamed: true),
        _ => SeedRecordAsync(CliHarness.WorkLaptop, CliHarness.WorkLaptop, job, created, ct),
    };

    // Waits until the fake model streamed its whole scenario; it lingers afterwards, so the run is still alive.
    private async Task WaitForStreamEndAsync(SeededJob job, CancellationToken ct)
    {
        string transcript = TranscriptPaths.For(_project.NodeDir, CliHarness.Acme, job.Id);
        var waited = Stopwatch.StartNew();
        while (!(File.Exists(transcript) && ReadShared(transcript).Contains("\"type\":\"result\"", StringComparison.Ordinal)) && waited.Elapsed < TimeSpan.FromSeconds(60))
        {
            await Task.Delay(100, ct);
        }
    }

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private async Task<IReadOnlyList<string>> ProgressFilesOnMainAsync(MachineName machine, CancellationToken ct)
    {
        string output = await Bus.RunGitAsync(Bus.BareDir, ["ls-tree", "--name-only", "main", BusPaths.Progress(CliHarness.Acme, machine) + "/"], ct);
        return [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal))];
    }

    // The commit on main that added ("A") or deleted ("D") the path.
    private async Task<string> CommitOfAsync(string filter, string path, CancellationToken ct) =>
        (await Bus.RunGitAsync(Bus.BareDir, ["log", "--format=%H", "--diff-filter=" + filter, "main", "--", path], ct)).Trim();

    private async Task<bool> HasReportOnMainAsync(SeededJob job, CancellationToken ct)
    {
        string output = await Bus.RunGitAsync(Bus.BareDir, ["ls-tree", "--name-only", "main", BusPaths.Reports(CliHarness.Acme, CliHarness.HomeLaptop) + "/"], ct);
        foreach (string path in output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal)))
        {
            if ((await _harness.ParseOnMainAsync(path, ct)).Header.InReplyTo == job.Id)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<(string Path, Model Report)> ReportOnMainAsync(SeededJob job, CancellationToken ct)
    {
        string output = await Bus.RunGitAsync(Bus.BareDir, ["ls-tree", "--name-only", "main", BusPaths.Reports(CliHarness.Acme, CliHarness.HomeLaptop) + "/"], ct);
        var reports = new List<(string, Model)>();
        foreach (string path in output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal)))
        {
            Model report = await _harness.ParseOnMainAsync(path, ct);
            if (report.Header.InReplyTo == job.Id)
            {
                reports.Add((path, report));
            }
        }

        return reports.Should().ContainSingle().Subject;
    }

    // The production node composition for home-laptop with a recording logger; the rate's clock is the only thing the test chooses.
    private ServiceProvider BuildNode(FakeTimeProvider rateClock, NodeConfiguration? configuration = null, int lingerMs = 20000, string edits = "")
    {
        configuration ??= TestHost.NodeConfigurationFor(Bus, CliHarness.HomeLaptop);
        return TestHost.BuildRunnerListener(
            Bus,
            CliHarness.HomeLaptop,
            _harness.Store,
            FakeClaude.ExecutablePath,
            configuration,
            o =>
            {
                o.NodeDir = _project.NodeDir;
                o.TimeoutOverride = TimeSpan.FromMinutes(10);
                o.ModelEnvironment = new Dictionary<string, string>
                {
                    ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "done",
                    ["ZYGGY_FAKE_CLAUDE_LINGER_MS"] = lingerMs.ToString(CultureInfo.InvariantCulture),
                    ["ZYGGY_FAKE_CLAUDE_EDITS"] = edits,
                };
            },
            hooks: _hooks,
            logging: _log,
            extend: s => s.AddSingleton(new RunProgress(rateClock, configuration.Supervision.Enabled, configuration.Supervision.ProgressMinutes)));
    }

    // A job central → machine for the project: queued in jobs/, or already claimed by that machine.
    private async Task<SeededJob> SeedJobAsync(MachineName machine, bool claimed, CancellationToken ct, bool worktree = false)
    {
        var fields = worktree
            ? new JobFields(_project.Path, Worktree: true, TimeoutMinutes: 30, AllowedTools: ["Read", "Edit"])
            : new JobFields(_project.Path, TimeoutMinutes: 30, AllowedTools: ["Read"]);
        SeededJob job = await Bus.SeedSignedJobAsync(CliHarness.Central, machine, TestKeys.Acme1, _harness.Store, "Read the README.\n", fields: fields, ct: ct);
        if (!claimed)
        {
            return job;
        }

        string to = BusPaths.EnvelopeFile(BusPaths.Claimed(CliHarness.Acme, machine), job.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Bus.SenderDir, to))!);
        await Bus.RunGitAsync(Bus.SenderDir, ["mv", job.RelativePath, to], ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["commit", "-q", "-m", "acme claim " + job.Id.Value + " central→" + machine.Value], ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["push", "-q", "origin", "main"], ct);
        return job with { RelativePath = to };
    }

    // A record signed as `from` about the job, created at the given time, in `folder`'s progress/: 3 of 30 min, turn ~5 of 60. A tampered
    // one has its elapsed minutes changed after signing; a renamed one sits under another id than its own.
    private async Task SeedRecordAsync(MachineName folder, MachineName from, EnvelopeId job, DateTimeOffset created, CancellationToken ct, bool tamper = false, bool renamed = false)
    {
        created = DateTimeOffset.FromUnixTimeSeconds(created.ToUnixTimeSeconds());
        var header = new EnvelopeHeader(CliHarness.Acme, EnvelopeId.New(created), from, MachineName.Central, created, InReplyTo: job);
        var fields = new ProgressFields(1, created.AddMinutes(-3), 3, 30, 5, 60, created, 0);
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(Model.CreateProgress(header, fields), TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        byte[] bytes = EnvelopeWriter.Serialize(signed.Envelope!);
        if (tamper)
        {
            bytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("elapsed_minutes: 3", "elapsed_minutes: 4", StringComparison.Ordinal));
        }

        EnvelopeId name = renamed ? EnvelopeId.New(created.AddSeconds(1)) : header.Id;
        string path = BusPaths.EnvelopeFile(BusPaths.Progress(CliHarness.Acme, folder), name);
        await Bus.SeedRawFileAsync(path, bytes, "acme progress " + name.Value + " " + folder.Value + "→central", ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["pull", "-q", "--rebase", "origin", "main"], ct);
    }
}
