using System.Text;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Jobs;

/// <summary>
/// Spec 62 slice 7 (AC-12, AC-13, AC-14): a job through the real listener, job runner and <c>zyggy hook pre-tool-use</c> process, with
/// <c>tools/fake-claude</c> capturing its arguments and sending scripted tool calls: the model is offered only the built-in tools the job's
/// rules name plus the session tools, without MCP servers when no rule names one; the session tools pass the hook without a rule; and
/// the report counts the refusals per tool and rule.
/// </summary>
public sealed class JobToolSetRoundTripTests : IAsyncLifetime
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Parse("central");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly string[] ReadAndGit = ["Read", "Bash(git *)"];

    private readonly BusRepoFixture _bus = new(Acme);

    private readonly ScratchDirectory _scratch = new();

    private InMemorySecretStore _store = null!;

    private WorktreeProject _project = null!;

    private string ToolLog => _scratch.File("tools.log");

    private string ArgumentsCapture => _scratch.File("arguments.bin");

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
        _scratch.Dispose();
        await _bus.DisposeAsync();
    }

    private static string Call(string tool, object input) =>
        JsonSerializer.Serialize(new { tool_name = tool, tool_input = input });

    // AC-12: --tools carries the rules' built-in tools plus the session tools; no mcp__ rule, so no MCP server is loaded.
    [Fact]
    public async Task ProcessOnceAsync_JobWithReadAndGitRules_ClaudeOfferedThoseToolsPlusSessionToolsWithoutMcp()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var services = Build([Call("Read", new { file_path = "README.md" })]);
        await SeedAndPullAsync(services, ReadAndGit, ct);

        // Act
        await ProcessAsync(services, ct);

        // Assert
        var arguments = FakeClaude.ReadCapture(ArgumentsCapture).Arguments.ToList();
        var at = arguments.IndexOf("--tools");
        new { Tools = at >= 0 ? arguments[at + 1] : null, StrictMcp = arguments.Contains("--strict-mcp-config") }.Should().BeEquivalentTo(new
        {
            Tools = "Read,Bash,SubagentHandback,TodoWrite,TaskCreate,TaskUpdate,TaskGet,TaskList",
            StrictMcp = true,
        });
    }

    // AC-13 and AC-14: the session tools pass the real hook without a rule; every other unnamed tool is refused and counted per tool.
    [Fact]
    public async Task ProcessOnceAsync_SessionToolsAndRefusedCalls_SessionToolsAllowedReportCountsPerToolMostFirst()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var services = Build(
        [
            Call("Skill", new { skill = "brainstorming" }),
            Call("Bash", new { command = "ls" }),
            Call("TodoWrite", new { todos = Array.Empty<object>() }),
            Call("WebSearch", new { query = "x" }),
            Call("Bash", new { command = "git log; ls" }),
            Call("SubagentHandback", new { report = "done" }),
            Call("WebSearch", new { query = "y" }),
            Call("Bash", new { command = "dir" }),
            Call("TaskCreate", new { subject = "x" }),
        ]);
        await SeedAndPullAsync(services, ReadAndGit, ct);

        // Act
        await ProcessAsync(services, ct);

        // Assert
        var report = await SingleReportAsync(ct);
        new
        {
            report.Report!.Status,
            BlockedLine = BodyOf(report).Split('\n').Single(l => l.StartsWith("blocked:", StringComparison.Ordinal)),
            Log = await File.ReadAllTextAsync(ToolLog, ct),
        }.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Done,
            BlockedLine = "blocked: 6 tool call(s) outside this job's rules (Bash: not in allowed_tools ×3, WebSearch: not in allowed_tools ×2, Skill: not in allowed_tools ×1). "
                + "Source: this job's tool list. Unblock: the sender adds Bash, Skill, WebSearch to the job's allowed tools (under a mandate: to its tool ceiling).",
            Log = "blocked Skill\nblocked Bash\nallowed TodoWrite\nblocked WebSearch\nblocked Bash\nallowed SubagentHandback\nblocked WebSearch\nblocked Bash\nallowed TaskCreate\n",
        });
    }

    private static string BodyOf(Model report) => Encoding.UTF8.GetString(report.Body.Span);

    private static async Task ProcessAsync(ServiceProvider services, CancellationToken ct) =>
        (await services.GetRequiredService<BusListener>().ProcessOnceAsync(ct)).Should().Be(1);

    private ServiceProvider Build(IReadOnlyList<string> toolCalls)
    {
        var environment = new Dictionary<string, string>
        {
            ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "done",
            ["ZYGGY_FAKE_CLAUDE_TOOL_CALLS"] = string.Join('\n', toolCalls),
            ["ZYGGY_FAKE_CLAUDE_TOOL_LOG"] = ToolLog,
            ["ZYGGY_FAKE_CLAUDE_CAPTURE"] = ArgumentsCapture,
        };

        NodeConfiguration configuration = TestHost.NodeConfigurationFor(_bus, HomeLaptop);
        return TestHost.BuildRunnerListener(_bus, HomeLaptop, _store, FakeClaude.ExecutablePath, configuration, o =>
        {
            o.NodeDir = _project.NodeDir;
            o.TimeoutOverride = TimeSpan.FromSeconds(60);
            o.ModelEnvironment = environment;
        });
    }

    private async Task SeedAndPullAsync(ServiceProvider services, IReadOnlyList<string> allowedTools, CancellationToken ct)
    {
        (await services.GetRequiredService<BusListener>().StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        var fields = new JobFields(_project.Path, TimeoutMinutes: 2, AllowedTools: allowedTools);
        await _bus.SeedSignedJobAsync(Central, HomeLaptop, TestKeys.Acme1, _store, "Look around.\n", fields: fields, ct: ct);
        (await services.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();
    }

    private async Task<Model> SingleReportAsync(CancellationToken ct)
    {
        string output = await _bus.RunGitAsync(_bus.BareDir, ["ls-tree", "--name-only", "main", BusPaths.Reports(Acme, HomeLaptop) + "/"], ct);
        string path = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal)).Should().ContainSingle().Subject;
        EnvelopeResult parsed = await new EnvelopeSigner(_store).ParseAndVerifyAsync(await _bus.ShowBytesAsync(path, ct), Acme, ct);
        parsed.IsAccepted.Should().BeTrue(parsed.Rejection?.ToString());
        return parsed.Envelope!;
    }
}
