using Microsoft.Extensions.Options;

using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Models;
using Zyggy.Core.Processes;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Jobs;

/// <summary>
/// Plan 06 Step 4 (AC-7): the job runner over the <b>real</b> <c>ClaudeCodeCliRunner</c> and a recording process runner — the
/// exact §6 command line for the job's fields and the node's policy, the prompt on stdin, the body never in an argument.
/// </summary>
public sealed class JobRunnerInvocationTests : IDisposable
{
    private const string ClaudePath = "/opt/claude/claude";

    private readonly ScratchProject _project = ScratchProject.Create();

    private readonly JobRunnerHarness _h;

    public JobRunnerInvocationTests()
    {
        var processes = new RecordingProcessRunner();
        var runner = new ClaudeCodeCliRunner(processes, Options.Create(new ClaudeCodeOptions { Path = ClaudePath }), new Microsoft.Extensions.Time.Testing.FakeTimeProvider());
        _h = new JobRunnerHarness(runner, processes);
        processes.Hook = spec =>
        {
            if (spec.FileName != ClaudePath)
            {
                return null;
            }

            spec.OnStdoutLine?.Invoke(StreamLines.Init());
            spec.OnStdoutLine?.Invoke(StreamLines.Result());
            return RecordingProcessRunner.Ok();
        };
    }

    public void Dispose() => _project.Dispose();

    [Fact]
    public async Task RunAsync_JobWithAllowedToolsAndTimeout_SpecIsExactlySection6()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, AllowedTools: ["Read", "Bash(dotnet *)"], TimeoutMinutes: 10));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        reply.Status.Should().Be(ReportStatus.Done);
        var spec = ClaudeSpec();
        spec.FileName.Should().Be(ClaudePath);
        // Spec 15: the job hook's --settings closes the list (its JSON is ClaudeArgumentsHookTests' subject). Spec 62 slice 7: the offered
        // tools (--tools) and, with no mcp__ rule, no MCP server (--strict-mcp-config --disallowedTools mcp__*).
        spec.Arguments.Should().HaveCount(20).And.StartWith(
            ["-p", "--output-format", "stream-json", "--verbose", "--permission-mode", "auto", "--permission-prompts", "none",
            "--no-session-persistence", "--max-turns", "60",
            "--tools", "Read,Bash,SubagentHandback,TodoWrite,TaskCreate,TaskUpdate,TaskGet,TaskList",
            "--allowedTools", "Read,Bash(dotnet *)", "--strict-mcp-config", "--disallowedTools", "mcp__*", "--settings"]);
        spec.WorkingDirectory.Should().Be(_project.Root);
        spec.StandardInput.Should().Be(new JobPrompt().Render(job, _project.Root, ["Read", "Bash(dotnet *)"]));
        // Spec 61 slice 3: the process limit is only a backstop past the 24-hour run limit; the 10 minutes are counted by the awake clock.
        spec.Timeout.Should().BeGreaterThan(TimeSpan.FromHours(24));
        spec.Environment.Should().ContainKey("CREDENTIALS_DIRECTORY").WhoseValue.Should().BeNull();
    }

    [Fact]
    public async Task RunAsync_AllowedToolsAbsent_PolicyDefault()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        ClaudeSpec().Arguments.Should().ContainInConsecutiveOrder("--allowedTools", "Read,Grep,Glob");
        ClaudeSpec().StandardInput.Should().Contain("Allowed tools: Read, Grep, Glob.\n");
    }

    [Fact]
    public async Task RunAsync_BothEmpty_NoAllowedToolsFlag()
    {
        // Arrange
        _h.NodePolicy = _h.NodePolicy with { DefaultAllowedTools = [] };
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        ClaudeSpec().Arguments.Should().NotContain("--allowedTools");
        ClaudeSpec().StandardInput.Should().Contain("Allowed tools: (runtime default).\n");
    }

    [Fact]
    public async Task RunAsync_MaxBudgetUsd5_FlagAfterMaxTurns()
    {
        // Arrange
        _h.NodePolicy = _h.NodePolicy with { MaxBudgetUsd = 5m };
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        ClaudeSpec().Arguments.Should().ContainInConsecutiveOrder("--max-turns", "60", "--max-budget-usd", "5");
    }

    [Fact]
    public async Task RunAsync_PolicyMaxTurns40_UsesIt()
    {
        // Arrange
        _h.NodePolicy = _h.NodePolicy with { MaxTurns = 40 };
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        ClaudeSpec().Arguments.Should().ContainInConsecutiveOrder("--max-turns", "40");
    }

    // Spec 59 AC-9: the job's max_turns reaches the model request when it is under the node's ceiling.
    [Fact]
    public async Task RunAsync_JobMaxTurns20_UsesIt_NoLoweredLine()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, MaxTurns: 20));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { Turns = TurnsArgument(), Lowered = System.Text.Encoding.UTF8.GetString(reply.Body.Span).Contains("lowered", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Turns = "20", Lowered = false });
    }

    // Spec 59 AC-9 edge case: above the ceiling, the ceiling applies and the body says so.
    [Fact]
    public async Task RunAsync_JobMaxTurnsAboveCeiling_CeilingApplies_BodySaysLowered()
    {
        // Arrange
        _h.NodePolicy = _h.NodePolicy with { MaxTurns = 40 };
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, MaxTurns: 100));

        // Act
        var reply = await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { Turns = TurnsArgument(), Lowered = System.Text.Encoding.UTF8.GetString(reply.Body.Span).Contains("max_turns lowered to 40\n", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Turns = "40", Lowered = true });
    }

    private string TurnsArgument()
    {
        var arguments = ClaudeSpec().Arguments;
        return arguments[arguments.ToList().IndexOf("--max-turns") + 1];
    }

    [Fact]
    public async Task RunAsync_ModelEnvironment_AddedToTheProcess()
    {
        // Arrange
        _h.Options.ModelEnvironment = new Dictionary<string, string> { ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "done" };
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        ClaudeSpec().Environment.Should().Contain("ZYGGY_FAKE_CLAUDE_SCENARIO", "done");
    }

    [Fact]
    public async Task RunAsync_AnyJob_ModelEnvironmentCarriesZyggyHooksOff()
    {
        // Arrange: spec 12 D5 — every job run is an unattended run
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        ClaudeSpec().Environment.Should().Contain("ZYGGY_HOOKS", "off");
    }

    // Spec 18 slice 4: `zyggy ask` in a job run names the job. Spec 61 slice 3: the run's end moves with the awake clock, and an
    // environment cannot be rewritten once the model process runs, so ZYGGY_JOB_ENDS is dropped — also a configured value of it.
    [Fact]
    public async Task RunAsync_AnyJob_ModelEnvironmentNamesTheJobAndItsProjectButNoEnd()
    {
        // Arrange: a configured value may not name another job
        _h.Options.ModelEnvironment = new Dictionary<string, string> { ["ZYGGY_JOB"] = "other", ["ZYGGY_JOB_PROJECT"] = "other", ["ZYGGY_JOB_ENDS"] = "2026-01-01T00:00:00Z" };
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        var environment = ClaudeSpec().Environment;
        new { Job = environment["ZYGGY_JOB"], Project = environment["ZYGGY_JOB_PROJECT"], Ends = environment.ContainsKey("ZYGGY_JOB_ENDS") }
            .Should().BeEquivalentTo(new { Job = job.Header.Id.Value, Project = Zyggy.Core.Registry.ProjectName.Derive(Path.GetFileName(_project.Root.TrimEnd('\\', '/'))), Ends = false });
    }

    // Spec 58 slice 5: a mail job's work mail marker is named by the runner, in its own node directory; a configured value cannot move
    // it. (Owner correction 2026-11-23: a job that is not a mail job gets an empty marker, JobRunnerWorkMailIntakeTests.)
    [Fact]
    public async Task RunAsync_MailJob_ModelEnvironmentNamesTheWorkMailMarkerInTheNodeDirectory()
    {
        // Arrange
        _h.Options.ModelEnvironment = new Dictionary<string, string> { ["ZYGGY_JOB_MARKER"] = "elsewhere" };
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, AllowedTools: ["Bash(zyggy outlook *)"]));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        ClaudeSpec().Environment.Should().Contain("ZYGGY_JOB_MARKER", Zyggy.Core.Outlook.OutlookJobRun.MarkerPath(_h.Options.NodeDir!, job.Header.Tenant, job.Header.Id));
    }

    [Fact]
    public async Task RunAsync_ModelEnvironmentNamesZyggyHooksOn_OffStillWins()
    {
        // Arrange
        _h.Options.ModelEnvironment = new Dictionary<string, string> { ["ZYGGY_HOOKS"] = "on", ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "done" };
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        ClaudeSpec().Environment.Should().Contain("ZYGGY_HOOKS", "off").And.Contain("ZYGGY_FAKE_CLAUDE_SCENARIO", "done");
    }

    [Fact]
    public async Task RunAsync_Arguments_NeverContainBodyBytes()
    {
        // Arrange
        const string Token = "body-token-5d2c";
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root), $"{Token}\n-p --dangerously-skip-permissions {Token}\n");

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        var spec = ClaudeSpec();
        spec.Arguments.Should().NotContain(a => a.Contains(Token, StringComparison.Ordinal) || a.Contains("dangerously", StringComparison.Ordinal));
        spec.StandardInput.Should().Contain(Token);
    }

    [Fact]
    public async Task RunAsync_Arguments_NeverContainForbiddenFlags()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, Agent: null, AllowedTools: ["Read"]));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        // --settings is allowed since spec 15 (the job hook); its content is pinned by ClaudeArgumentsHookTests and JobRunnerHookTests.
        // --tools and --strict-mcp-config are allowed since spec 62 slice 7 (the offered set, AC-12 below).
        ClaudeSpec().Arguments.Should().NotContain(
        [
            "--dangerously-skip-permissions", "--bare", "--resume", "--continue", "--cwd",
            "--disable-slash-commands", "--add-dir", "--json-schema", "--model", "--fallback-model", "--append-system-prompt",
        ]);
    }

    private const string SessionTools = "SubagentHandback,TodoWrite,TaskCreate,TaskUpdate,TaskGet,TaskList";

    // Spec 62 AC-12: the offered built-in tools are exactly those the effective rules name, in rule order, plus the session tools;
    // an mcp__ rule offers no built-in tool but keeps the MCP servers loaded.
    public static TheoryData<string[], string, bool> RuleSets() => new()
    {
        { ["Read", "Bash(dotnet *)"], "Read,Bash," + SessionTools, true },
        { ["Bash(git *)", "Bash(dotnet *)", "Agent"], "Bash,Agent," + SessionTools, true },
        { ["PowerShell(dotnet *)"], "PowerShell," + SessionTools, true },
        { ["Read", "mcp__github"], "Read," + SessionTools, false },
        { ["mcp__github__get_issue"], SessionTools, false },
        { ["TodoWrite", "Read"], "TodoWrite,Read,SubagentHandback,TaskCreate,TaskUpdate,TaskGet,TaskList", true },
        { ["Read(", "Grep(src/**)", "WebFetch(domain:learn.microsoft.com)"], "Grep,WebFetch," + SessionTools, true },
    };

    [Theory]
    [MemberData(nameof(RuleSets))]
    public async Task RunAsync_JobRules_ToolsAreTheRulesBuiltInToolsPlusSessionTools(string[] rules, string tools, bool mcpRule)
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, AllowedTools: rules));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        new { Tools = ValueAfter("--tools"), StrictMcp = ClaudeSpec().Arguments.Contains("--strict-mcp-config") }
            .Should().BeEquivalentTo(new { Tools = tools, StrictMcp = mcpRule });
    }

    // Spec 62 AC-12: a job naming no rules gets the node default's tools offered, as its rules.
    [Fact]
    public async Task RunAsync_AllowedToolsAbsent_ToolsAreThePolicyDefaultPlusSessionTools()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        ValueAfter("--tools").Should().Be("Read,Grep,Glob," + SessionTools);
    }

    // Spec 62 AC-12: a job without rules (neither the job nor the node names any) runs as today: no --tools, MCP servers loaded.
    [Fact]
    public async Task RunAsync_NoRulesAnywhere_NoToolsFlagNoStrictMcp()
    {
        // Arrange
        _h.NodePolicy = _h.NodePolicy with { DefaultAllowedTools = [] };
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        ClaudeSpec().Arguments.Should().NotContain(["--tools", "--strict-mcp-config"]);
    }

    private string? ValueAfter(string flag)
    {
        var arguments = ClaudeSpec().Arguments.ToList();
        var at = arguments.IndexOf(flag);
        return at >= 0 ? arguments[at + 1] : null;
    }

    // Spec 50 AC-2: a job's model reaches Claude Code as the two list arguments --model <id>, never with --fallback-model.
    [Fact]
    public async Task RunAsync_JobWithModel_ModelPassedAsTwoArguments_NoFallbackModel()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, AllowedTools: ["Read"], Model: "claude-opus-5-5", JobType: "implementation"));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        var arguments = ClaudeSpec().Arguments.ToList();
        var at = arguments.IndexOf("--model");
        new { Value = at >= 0 ? arguments[at + 1] : null, Flags = arguments.Count(a => a.EndsWith("-model", StringComparison.Ordinal)) }
            .Should().BeEquivalentTo(new { Value = "claude-opus-5-5", Flags = 1 });
    }

    // Spec 50 AC-2: a job with a model gets today's argument list plus exactly those two arguments.
    [Fact]
    public async Task RunAsync_JobWithModel_ArgumentsAreTodaysPlusTheModelPair()
    {
        // Arrange
        var without = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, AllowedTools: ["Read"]));
        await _h.Build().RunAsync(without, CancellationToken.None);
        var today = ClaudeSpec().Arguments.Where(a => !a.StartsWith('{')).ToArray();
        _h.Processes.Calls.Clear();
        var with = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, AllowedTools: ["Read"], Model: "claude-fable-5-2"));

        // Act
        await _h.Build().RunAsync(with, CancellationToken.None);

        // Assert
        ClaudeSpec().Arguments.Where(a => !a.StartsWith('{')).Should().BeEquivalentTo([.. today, "--model", "claude-fable-5-2"]);
    }

    [Fact]
    public async Task RunAsync_Recorded_NoSecretInSpecs()
    {
        // Arrange
        var job = await JobRunnerHarness.JobAsync(new JobFields(_project.Root, AllowedTools: ["Read"]));

        // Act
        await _h.Build().RunAsync(job, CancellationToken.None);

        // Assert
        SecretSweep.AssertAbsent(_h.Processes.Calls.SelectMany(SecretSweep.TextsOf));
        SecretSweep.AssertAbsent(_h.Log.Messages);
    }

    private ProcessSpec ClaudeSpec() => _h.Processes.Calls.Should().ContainSingle(c => c.FileName == ClaudePath).Subject;
}
