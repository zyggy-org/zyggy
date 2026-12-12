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
/// Spec 67 slice 2 (AC-2, AC-3): a refusal says who refused and what unblocks it. Jobs through the real listener and job runner,
/// <c>tools/fake-claude</c> sending scripted tool calls through the real <c>zyggy hook pre-tool-use</c> process (its stderr kept in
/// the hook log, the text the job is handed) and, for Claude Code's own refusals, the <c>denied</c> scenario's <c>permission_denials</c>.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RefusalSourceRoundTripTests : IAsyncLifetime
{
    private const string SafetyRule = "Source: a node safety rule. No grant unblocks it.";

    private const string DeniedEnding = "Nobody answers a question inside a job. Unblock: the project allows the action for jobs.";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Parse("central");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly string[] ReadWrite = ["Read", "Write"];

    private readonly BusRepoFixture _bus = new(Acme);

    private readonly ScratchDirectory _scratch = new();

    private InMemorySecretStore _store = null!;

    private WorktreeProject _project = null!;

    private string HookLog => _scratch.File("hook.log");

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

    private static string ToolList(string tools) =>
        $"Source: this job's tool list. Unblock: the sender adds {tools} to the job's allowed tools (under a mandate: to its tool ceiling).";

    private static string Call(string tool, string command) =>
        JsonSerializer.Serialize(new { tool_name = tool, tool_input = new { command } });

    private static string Write(string path) =>
        JsonSerializer.Serialize(new { tool_name = "Write", tool_input = new { file_path = path, content = "x" } });

    // AC-2: a tool outside the job's list; the job is told the source and the way out, and so is the report.
    [Fact]
    public async Task ProcessOnceAsync_ToolNotInTheList_HookLineAndBlockedLineNameTheToolListAndTheTool()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var services = Build([Call("Bash", "rm -rf src")]);
        await SeedAndPullAsync(services, ct);

        // Act
        await ProcessAsync(services, ct);

        // Assert
        new
        {
            Hook = await File.ReadAllTextAsync(HookLog, ct),
            Blocked = BlockedLine(BodyOf(await SingleReportAsync(ct))),
        }.Should().BeEquivalentTo(new
        {
            Hook = "zyggy: blocked Bash: not in allowed_tools (rm -rf src). " + ToolList("Bash") + "\n",
            Blocked = "blocked: 1 tool call(s) outside this job's rules (Bash: not in allowed_tools ×1). " + ToolList("Bash"),
        });
    }

    // AC-2: a node safety rule; no grant unblocks it.
    [Fact]
    public async Task ProcessOnceAsync_WriteOutsideTheProject_HookLineAndBlockedLineNameTheSafetyRule()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var outside = _scratch.File("escape.txt");
        await using var services = Build([Write(outside)]);
        await SeedAndPullAsync(services, ct);

        // Act
        await ProcessAsync(services, ct);

        // Assert
        new
        {
            Hook = await File.ReadAllTextAsync(HookLog, ct),
            Blocked = BlockedLine(BodyOf(await SingleReportAsync(ct))),
        }.Should().BeEquivalentTo(new
        {
            Hook = $"zyggy: blocked Write: write outside the project ({outside}). {SafetyRule}\n",
            Blocked = "blocked: 1 tool call(s) outside this job's rules (Write: write outside the project ×1). " + SafetyRule,
        });
    }

    // AC-2: refused under both kinds; each sentence once, the tool list first, every tool it refused named once; no command quoted.
    [Fact]
    public async Task ProcessOnceAsync_RefusedUnderBothKinds_BothSentencesOnceToolsNamedOnceNoCommandQuoted()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var outside = _scratch.File("escape.txt");
        await using var services = Build([Call("Bash", "rm -rf src"), Call("WebSearch", "find secrets"), Call("Bash", "rm -rf docs"), Write(outside)]);
        await SeedAndPullAsync(services, ct);

        // Act
        await ProcessAsync(services, ct);

        // Assert
        var body = BodyOf(await SingleReportAsync(ct));
        new
        {
            Blocked = BlockedLine(body),
            Quotes = new[] { "rm -rf", "find secrets", outside }.Any(t => body.Contains(t, StringComparison.Ordinal)),
        }.Should().BeEquivalentTo(new
        {
            Blocked = "blocked: 4 tool call(s) outside this job's rules (Bash: not in allowed_tools ×2, WebSearch: not in allowed_tools ×1, "
                + "Write: write outside the project ×1). " + ToolList("Bash, WebSearch") + " " + SafetyRule,
            Quotes = false,
        });
    }

    // AC-3: Claude Code's own refusals with no hook refusal get the denied line, per tool.
    [Fact]
    public async Task ProcessOnceAsync_DenialsAndNoHookRefusal_DeniedLineCountsEveryTool()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var services = Build([], scenario: "denied");
        await SeedAndPullAsync(services, ct);

        // Act
        await ProcessAsync(services, ct);

        // Assert
        var lines = BodyOf(await SingleReportAsync(ct)).Split('\n');
        new
        {
            Blocked = lines.Any(l => l.StartsWith("blocked:", StringComparison.Ordinal)),
            Denied = lines.Single(l => l.StartsWith("denied:", StringComparison.Ordinal)),
        }.Should().BeEquivalentTo(new
        {
            Blocked = false,
            Denied = "denied: 3 tool call(s) by the project's own rules or Claude Code (Bash ×2, Edit ×1). " + DeniedEnding,
        });
    }

    // AC-3: a hook refusal Claude Code also lists is not counted twice; the project's denial beside it is.
    [Fact]
    public async Task ProcessOnceAsync_OneHookRefusalBesideProjectDenials_HookRefusalNotCountedTwice()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var services = Build([Call("Bash", "rm -rf src")], scenario: "denied");
        await SeedAndPullAsync(services, ct);

        // Act
        await ProcessAsync(services, ct);

        // Assert
        BodyOf(await SingleReportAsync(ct)).Should().EndWith(
            "\n\nblocked: 1 tool call(s) outside this job's rules (Bash: not in allowed_tools ×1). " + ToolList("Bash") + "\n"
            + "denied: 2 tool call(s) by the project's own rules or Claude Code (Bash ×1, Edit ×1). " + DeniedEnding + "\n");
    }

    // AC-3: when every denial Claude Code lists is one the hook made, there is no denied line.
    [Fact]
    public async Task ProcessOnceAsync_OnlyTheHooksRefusalsListed_NoDeniedLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var services = Build([Call("Bash", "rm -rf src"), Call("Edit", "x"), Call("Bash", "rm -rf docs")], scenario: "denied");
        await SeedAndPullAsync(services, ct);

        // Act
        await ProcessAsync(services, ct);

        // Assert
        var lines = BodyOf(await SingleReportAsync(ct)).Split('\n');
        new
        {
            Blocked = lines.Count(l => l.StartsWith("blocked: 3 tool call(s)", StringComparison.Ordinal)),
            Denied = lines.Count(l => l.StartsWith("denied:", StringComparison.Ordinal)),
        }.Should().BeEquivalentTo(new { Blocked = 1, Denied = 0 });
    }

    private static string BlockedLine(string body) => body.Split('\n').Single(l => l.StartsWith("blocked:", StringComparison.Ordinal));

    private static string BodyOf(Model report) => Encoding.UTF8.GetString(report.Body.Span);

    private static async Task ProcessAsync(ServiceProvider services, CancellationToken ct) =>
        (await services.GetRequiredService<BusListener>().ProcessOnceAsync(ct)).Should().Be(1);

    private ServiceProvider Build(IReadOnlyList<string> toolCalls, string scenario = "done")
    {
        var environment = new Dictionary<string, string>
        {
            ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = scenario,
            ["ZYGGY_FAKE_CLAUDE_TOOL_CALLS"] = string.Join('\n', toolCalls),
            ["ZYGGY_FAKE_CLAUDE_HOOK_LOG"] = HookLog,
        };

        NodeConfiguration configuration = TestHost.NodeConfigurationFor(_bus, HomeLaptop);
        return TestHost.BuildRunnerListener(_bus, HomeLaptop, _store, FakeClaude.ExecutablePath, configuration, o =>
        {
            o.NodeDir = _project.NodeDir;
            o.TimeoutOverride = TimeSpan.FromSeconds(60);
            o.ModelEnvironment = environment;
        });
    }

    private async Task SeedAndPullAsync(ServiceProvider services, CancellationToken ct)
    {
        (await services.GetRequiredService<BusListener>().StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        var fields = new JobFields(_project.Path, Worktree: false, TimeoutMinutes: 2, AllowedTools: ReadWrite);
        await _bus.SeedSignedJobAsync(Central, HomeLaptop, TestKeys.Acme1, _store, "Change the shop.\n", fields: fields, ct: ct);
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
