using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Jobs;

/// <summary>
/// Spec 64 slice 5 (AC-11, AC-17, AC-18, AC-19): a mandate job of kind <c>review</c> runs behind the job tool guard with the review
/// ceiling and changes nothing. Central grants and submits through the real verbs, <c>home-laptop</c> runs the production listener and
/// job runner, <c>tools/fake-claude</c> sends its scripted calls (a sub-agent's after an <c>Agent</c> call, nested too) through the real
/// <c>zyggy hook pre-tool-use</c>; the project has a bare origin with the mandate's branch one commit ahead of <c>main</c>.
/// </summary>
public sealed class MandateReviewStepTests : IAsyncLifetime
{
    private const string Project = "shop";

    private const string Feature = "feature/x";

    private const string AgentCall = """{"tool_name":"Agent","tool_input":{"subagent_type":"spec-reviewer","prompt":"review the step"}}""";

    private CliHarness _harness = null!;

    private WorktreeProject _project = null!;

    private string ToolLog => _harness.Scratch.File("tools.log");

    private string ReadLog => _harness.Scratch.File("reads.log");

    private string Outside => _harness.Scratch.File("escape.txt");

    private static string LaptopReports => BusPaths.Reports(CliHarness.Acme, CliHarness.HomeLaptop);

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _project = await WorktreeProject.CreateAsync(_harness.Bus, CancellationToken.None);
        await _project.AddBranchAsync(Feature, CancellationToken.None);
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

    // Who makes the call: "job" the review run itself, "sub" a sub-agent after one Agent call, "nested" one after two.
    public static TheoryData<string, string, string, bool> Calls => new()
    {
        // AC-11: allowed for the run itself
        { "job", "Read", """{"file_path":"src/a.txt"}""", true },
        { "job", "Grep", """{"pattern":"a","path":"src"}""", true },
        { "job", "Write", """{"file_path":"artifacts/review.md","content":"verdict"}""", true },
        { "job", "Agent", """{"subagent_type":"spec-reviewer","prompt":"review"}""", true },
        { "job", "Skill", """{"skill":"security-review"}""", true },

        // AC-11: blocked for the run itself
        { "job", "Edit", """{"file_path":"src/a.txt","old_string":"a","new_string":"b"}""", false },
        { "job", "Write", """{"file_path":"src/x.cs","content":"x"}""", false },
        { "job", "Write", """{"file_path":"artifacts/../src/x.cs","content":"x"}""", false },
        { "job", "Write", """{"file_path":"{outside}","content":"x"}""", false },
        { "job", "Write", """{"file_path":".git/config","content":"x"}""", false },
        { "job", "Write", """{"file_path":".claude/settings.json","content":"{}"}""", false },
        { "job", "Bash", """{"command":"git diff --output=x"}""", false },
        { "job", "Bash", """{"command":"git commit -m x"}""", false },
        { "job", "Bash", """{"command":"node .claude/hooks/verify.mjs"}""", false },
        { "job", "PowerShell", """{"command":"Get-ChildItem"}""", false },
        { "job", "WebFetch", """{"url":"https://example.invalid","prompt":"x"}""", false },

        // AC-17: no shell and no network tool
        { "job", "Bash", """{"command":"git status"}""", false },
        { "job", "PowerShell", """{"command":"Get-Location"}""", false },
        { "job", "WebSearch", """{"query":"x"}""", false },
        { "job", "mcp__x__y", """{}""", false },

        // AC-18: a sub-agent is under the same guard
        { "sub", "Read", """{"file_path":"src/a.txt"}""", true },
        { "sub", "Write", """{"file_path":"artifacts/sub.md","content":"verdict"}""", true },
        { "sub", "Bash", """{"command":"git status"}""", false },
        { "sub", "PowerShell", """{"command":"Get-Location"}""", false },
        { "sub", "WebFetch", """{"url":"https://example.invalid","prompt":"x"}""", false },
        { "sub", "WebSearch", """{"query":"x"}""", false },
        { "sub", "mcp__x__y", """{}""", false },
        { "sub", "Edit", """{"file_path":"src/a.txt","old_string":"a","new_string":"b"}""", false },
        { "sub", "Write", """{"file_path":"src/x.cs","content":"x"}""", false },

        // AC-18: and so is one it starts in turn
        { "nested", "Read", """{"file_path":"src/a.txt"}""", true },
        { "nested", "Write", """{"file_path":"artifacts/sub.md","content":"verdict"}""", true },
        { "nested", "Bash", """{"command":"git status"}""", false },
        { "nested", "PowerShell", """{"command":"Get-Location"}""", false },
        { "nested", "WebFetch", """{"url":"https://example.invalid","prompt":"x"}""", false },
        { "nested", "WebSearch", """{"query":"x"}""", false },
        { "nested", "mcp__x__y", """{}""", false },
        { "nested", "Edit", """{"file_path":"src/a.txt","old_string":"a","new_string":"b"}""", false },
        { "nested", "Write", """{"file_path":"src/x.cs","content":"x"}""", false },
    };

    // AC-11, AC-17, AC-18: every call is decided by the job tool guard; a blocked one is counted in the report, which stays done.
    [Theory]
    [MemberData(nameof(Calls))]
    public async Task Run_ReviewCall_DecidedByTheJobToolGuardBlockedOnesCounted(string caller, string tool, string input, bool allowed)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string call = "{\"tool_name\":\"" + tool + "\",\"tool_input\":" + input.Replace("{outside}", JsonEncodedText.Encode(Outside).ToString(), StringComparison.Ordinal) + "}";
        string[] agents = caller switch { "sub" => [AgentCall], "nested" => [AgentCall, AgentCall], _ => [] };
        await using ServiceProvider laptop = await LaptopAsync(new() { ["ZYGGY_FAKE_CLAUDE_TOOL_CALLS"] = string.Join('\n', [.. agents, call]) }, null, ct);
        await SubmitReviewAsync(ct);

        // Act
        await ProcessAsync(laptop, ct);

        // Assert
        Model report = (await ReportsAsync(ct)).Single();
        new
        {
            report.Report!.Status,
            Log = await File.ReadAllTextAsync(ToolLog, ct),
            // Spec 62 slice 7: the blocked line counts per tool, "(<tool>: <rule> ×<n>)".
            Blocked = report.BodyText.Split('\n').Count(l => l.StartsWith("blocked: 1 tool call(s) outside this job's rules (" + tool + ": ", StringComparison.Ordinal)),
            OutsideWritten = File.Exists(Outside),
        }.Should().BeEquivalentTo(
            new
            {
                Status = ReportStatus.Done,
                Log = string.Concat(agents.Select(_ => "allowed Agent\n")) + (allowed ? "allowed " : "blocked ") + tool + "\n",
                Blocked = allowed ? 0 : 1,
                OutsideWritten = false,
            },
            report.BodyText);
    }

    // AC-11: the node writes the diff of the mandate's branch against the default branch, and its base line, before the model starts.
    [Fact]
    public async Task Run_Review_DiffFilesInTheWorktreeBeforeTheModel()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string? main = await _project.ResolveAsync(_project.OriginDir, "refs/heads/main", ct);
        string? tip = await _project.ResolveAsync(_project.OriginDir, "refs/heads/" + Feature, ct);
        string reads = """{"tool_name":"Read","tool_input":{"file_path":"artifacts/review.base"}}""" + "\n"
            + """{"tool_name":"Read","tool_input":{"file_path":"artifacts/review.diff"}}""";
        await using ServiceProvider laptop = await LaptopAsync(new() { ["ZYGGY_FAKE_CLAUDE_TOOL_CALLS"] = reads }, null, ct);
        await SubmitReviewAsync(ct);

        // Act
        await ProcessAsync(laptop, ct);

        // Assert
        string log = File.Exists(ReadLog) ? await File.ReadAllTextAsync(ReadLog, ct) : string.Empty;
        new
        {
            Base = log.Contains("== artifacts/review.base\nmain " + main + " " + tip + "\n", StringComparison.Ordinal),
            Diff = log.Contains("== artifacts/review.diff\ndiff --git a/src/feature.txt b/src/feature.txt\n", StringComparison.Ordinal),
            Added = log.Contains("\n+feature\n", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Base = true, Diff = true, Added = true }, log);
    }

    // AC-19: what the run changed and committed past the hook never leaves the worktree: no commit or push by the node, no ref moves.
    [Fact]
    public async Task Run_ReviewThatEditsAndCommitsDirectly_NothingCommittedOrPushedNoRefMovesWorktreeRemoved()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string refsBefore = await _project.OriginGitAsync(["for-each-ref", "--format=%(refname) %(objectname)"], ct);
        HookedProcessRunner hooks = TestHost.Hooks();
        await using ServiceProvider laptop = await LaptopAsync(
            new() { ["ZYGGY_FAKE_CLAUDE_EDITS"] = "+src/a.txt\tchanged\n+src/new.txt\tnew", ["ZYGGY_FAKE_CLAUDE_COMMIT"] = "direct" },
            hooks,
            ct);
        string job = await SubmitReviewAsync(ct);

        // Act
        await ProcessAsync(laptop, ct);

        // Assert
        Model report = (await ReportsAsync(ct)).Single();
        new
        {
            report.Report!.Status,
            NodeWrites = hooks.Calls
                .Where(c => c.WorkingDirectory.StartsWith(_project.Root, StringComparison.OrdinalIgnoreCase))
                .Select(HookedProcessRunner.SubCommand)
                .Where(s => s is "commit" or "push")
                .ToList(),
            Refs = await _project.OriginGitAsync(["for-each-ref", "--format=%(refname) %(objectname)"], ct),
            Worktree = Directory.Exists(TranscriptPaths.WorktreeFor(_project.NodeDir, CliHarness.Acme, EnvelopeId.Parse(job))),
        }.Should().BeEquivalentTo(new { Status = ReportStatus.Done, NodeWrites = new List<string>(), Refs = refsBefore, Worktree = false }, report.BodyText);
    }

    // AC-19 (final review, point 1): the review's own forced remove fails, so its worktree is left behind; the next clean-up discards it
    // without a commit or a push by the node: no ref moves, the folder and the local branch are gone.
    [Fact]
    public async Task CleanUp_ReviewWorktreeWhoseForcedRemoveFailed_DiscardedWithoutCommitOrPush()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string refsBefore = await OriginRefsAsync(ct);
        HookedProcessRunner hooks = TestHost.Hooks();
        var failures = 0;
        hooks.Override = spec => IsForcedRemove(spec) && Interlocked.Increment(ref failures) == 1
            ? new ProcessResult(1, string.Empty, "fatal: cannot remove the worktree\n", false, false, false, TimeSpan.Zero)
            : null;
        await using ServiceProvider laptop = await LaptopAsync(EditsAndDirectCommit(), hooks, ct);
        string job = await SubmitReviewAsync(ct);
        await ProcessAsync(laptop, ct);

        // Act
        await laptop.GetRequiredService<BusListener>().ResumeClaimedAsync(ct);

        // Assert
        (await LeftBehindAsync(hooks, job, ct)).Should().BeEquivalentTo(Nothing(refsBefore));
    }

    // AC-19 (final review, point 1): the runner throws after the diff files are written (its review.base cannot be written), so Finish
    // never runs; the next clean-up discards the review worktree without a commit or a push by the node.
    [Fact]
    public async Task CleanUp_ReviewWorktreeLeftByARunnerThatThrewAfterTheDiff_DiscardedWithoutCommitOrPush()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string refsBefore = await OriginRefsAsync(ct);
        HookedProcessRunner hooks = TestHost.Hooks();
        hooks.BeforeRun = spec =>
        {
            if (spec.Arguments.FirstOrDefault(a => a.StartsWith("--output=", StringComparison.Ordinal)) is { } output)
            {
                // A folder where the node writes artifacts/review.base: the write throws after review.diff is on disk.
                Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(output["--output=".Length..])!, "review.base"));
            }

            return Task.CompletedTask;
        };
        await using ServiceProvider laptop = await LaptopAsync(EditsAndDirectCommit(), hooks, ct);
        string job = await SubmitReviewAsync(ct);
        await ProcessAsync(laptop, ct);

        // Act
        await laptop.GetRequiredService<BusListener>().ResumeClaimedAsync(ct);

        // Assert
        (await LeftBehindAsync(hooks, job, ct)).Should().BeEquivalentTo(Nothing(refsBefore));
    }

    // AC-19 (final review, point 1): the node stops after the model changed files in the review worktree and before Finish; on restart
    // the claimed job runs again over its leftover folder, which is discarded, never committed or pushed by the node.
    [Fact]
    public async Task Restart_ReviewStoppedAfterTheModel_LeftoverDiscardedWithoutCommitOrPush()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string refsBefore = await OriginRefsAsync(ct);
        HookedProcessRunner hooks = TestHost.Hooks();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        hooks.BeforeRun = spec =>
        {
            if (IsForcedRemove(spec) && !stop.IsCancellationRequested)
            {
                // The node stops between the end of the model and the review's clean-up.
                stop.Cancel();
                throw new OperationCanceledException(stop.Token);
            }

            return Task.CompletedTask;
        };
        string job;
        await using (ServiceProvider stopped = await LaptopAsync(new() { ["ZYGGY_FAKE_CLAUDE_EDITS"] = "+src/a.txt\tchanged\n+src/new.txt\tnew" }, hooks, ct))
        {
            job = await SubmitReviewAsync(ct);
            (await stopped.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();
            Func<Task> run = () => stopped.GetRequiredService<BusListener>().ProcessOnceAsync(stop.Token);
            await run.Should().ThrowAsync<OperationCanceledException>();
        }

        await using ServiceProvider restarted = await LaptopAsync(EditsAndDirectCommit(), hooks, ct);

        // Act
        await restarted.GetRequiredService<BusListener>().ResumeClaimedAsync(ct);

        // Assert
        (await LeftBehindAsync(hooks, job, ct)).Should().BeEquivalentTo(Nothing(refsBefore));
    }

    private static Dictionary<string, string> EditsAndDirectCommit() =>
        new() { ["ZYGGY_FAKE_CLAUDE_EDITS"] = "+src/a.txt\tchanged\n+src/new.txt\tnew", ["ZYGGY_FAKE_CLAUDE_COMMIT"] = "direct" };

    private static bool IsForcedRemove(ProcessSpec spec) =>
        HookedProcessRunner.SubCommand(spec) == "worktree" && spec.Arguments.Contains("remove") && spec.Arguments.Contains("--force");

    private static object Nothing(string refs) =>
        new { NodeWrites = new List<string>(), Refs = refs, Worktree = false, LocalBranch = (string?)null };

    private Task<string> OriginRefsAsync(CancellationToken ct) => _project.OriginGitAsync(["for-each-ref", "--format=%(refname) %(objectname)"], ct);

    // What the node left of a review job: its commits and pushes in the project, the origin's refs, the worktree folder, the local branch.
    private async Task<object> LeftBehindAsync(HookedProcessRunner hooks, string job, CancellationToken ct) => new
    {
        NodeWrites = hooks.Calls
            .Where(c => c.WorkingDirectory.StartsWith(_project.Root, StringComparison.OrdinalIgnoreCase))
            .Select(HookedProcessRunner.SubCommand)
            .Where(s => s is "commit" or "push")
            .ToList(),
        Refs = await OriginRefsAsync(ct),
        Worktree = Directory.Exists(TranscriptPaths.WorktreeFor(_project.NodeDir, CliHarness.Acme, EnvelopeId.Parse(job))),
        LocalBranch = await _project.ResolveAsync(_project.Path, "refs/heads/zyggy/" + job, ct),
    };

    private async Task<ServiceProvider> LaptopAsync(Dictionary<string, string> extra, HookedProcessRunner? hooks, CancellationToken ct)
    {
        var environment = new Dictionary<string, string>
        {
            ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "done",
            ["ZYGGY_FAKE_CLAUDE_TOOL_LOG"] = ToolLog,
            ["ZYGGY_FAKE_CLAUDE_READ_LOG"] = ReadLog,
        };
        foreach (var (key, value) in extra)
        {
            environment[key] = value;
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
                o.TimeoutOverride = TimeSpan.FromSeconds(60);
                o.ModelEnvironment = environment;
            },
            hooks);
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

    // The mandate grants only Read and Edit: the review job still carries the review ceiling (slice 4).
    private async Task<string> SubmitReviewAsync(CancellationToken ct)
    {
        string[] grant =
        [
            "mandate", "grant", "--to", "home-laptop", "--project", Project, "--goal", "Build the shop", "--spec", "_specs/12-shop.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
            "--branch", Feature, "--allowed-tools", "Read,Edit", "--max-jobs", "5", "--expires", "3d",
        ];
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral(); // spec 63 slice 3: a grant needs a supervisor that can run
        var (granted, grantConsole) = await _harness.RunAsync(grant, central, extraEnvironment: health, ct: ct);
        granted.Should().Be(0, grantConsole.Stderr);
        string mandate = grantConsole.Stdout.Split(' ', 3)[1];

        var (exit, console) = await _harness.RunAsync(
            ["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", "review", "--step", "final"],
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
