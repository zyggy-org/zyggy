using System.Text;
using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Jobs;

/// <summary>
/// Spec 62 slice 3 (AC-5, AC-6): a model job whose REPORT is longer than the 2,000-character summary, run end to end — a signed job on
/// the bare repository, the production node composition running <c>tools/fake-claude</c> on a scenario whose REPORT is 5,000 characters,
/// then <c>zyggy report &lt;id&gt;</c> and <c>zyggy status --id &lt;id&gt;</c> through the real verbs. The body ends with the cut line that
/// names <c>report.md</c> and <c>--file</c>; both verbs print the <c>attached:</c> line with the file's size; a short report prints none.
/// </summary>
public sealed class ReportCutTests : IAsyncLifetime
{
    private const string JobTask = "Read README.md and finish with a REPORT section.\n";

    // "## REPORT\n" (10 characters) and 4,990 more: the whole REPORT text is 5,000 characters, all ASCII, so 5,000 bytes too.
    private static readonly string LongReport = "## REPORT\n" + new string('x', 4990);

    private CliHarness _harness = null!;

    private ScratchProject _project = null!;

    private string ScenarioDir => _harness.Scratch.File("scenarios");

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        _harness = await CliHarness.CreateAsync(ct);
        _project = await ScratchProject.CreateAsync(_harness.Bus, ct);
    }

    public async ValueTask DisposeAsync()
    {
        _project?.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-6 / AC-5: `zyggy report <id>` prints the attached line after finished:, and the body ends with the cut line.
    [Fact]
    public async Task ReportCut_LongReport_ReportVerbPrintsAttachedLineAndBodyEndsWithCutLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string id = await RunLongReportJobAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["report", id], _harness.HomeLaptopNodeJson, ct: ct);

        // Assert
        string[] lines = console.Stdout.Split('\n');
        int finished = Array.FindIndex(lines, l => l.StartsWith("finished: ", StringComparison.Ordinal));
        new { Exit = exit, Attached = lines[finished + 1], Body = console.Stdout[(console.Stdout.IndexOf("body:\n", StringComparison.Ordinal) + 6)..] }
            .Should().BeEquivalentTo(
                new
                {
                    Exit = 0,
                    Attached = $"attached: report.md (5000 bytes) — zyggy report {id} --file",
                    Body = LongReport[..2000] + $"\n[cut: 2000 of 5000 characters shown; the whole text is attached as report.md — zyggy report {id} --file]\n",
                },
                console.Stderr);
    }

    // AC-6: `zyggy status --id <id>` prints the same attached line.
    [Fact]
    public async Task ReportCut_LongReport_StatusIdPrintsAttachedLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string id = await RunLongReportJobAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["status", "--id", id], _harness.HomeLaptopNodeJson, ct: ct);

        // Assert
        new { Exit = exit, Attached = console.Stdout.Split('\n').Count(l => l == $"attached: report.md (5000 bytes) — zyggy report {id} --file") }
            .Should().BeEquivalentTo(new { Exit = 0, Attached = 1 }, console.Stdout + console.Stderr);
    }

    // AC-6: a report without a file prints no attached line, in either verb.
    [Fact]
    public async Task ReportCut_ShortReport_NoAttachedLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string id = await RunNodeOnceAsync("done", ct);

        // Act
        var report = await _harness.RunAsync(["report", id], _harness.HomeLaptopNodeJson, ct: ct);
        var status = await _harness.RunAsync(["status", "--id", id], _harness.HomeLaptopNodeJson, ct: ct);

        // Assert
        new { Report = report.Console.Stdout.Contains("attached:", StringComparison.Ordinal), Status = status.Console.Stdout.Contains("attached:", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Report = false, Status = false }, report.Console.Stdout);
    }

    private async Task<string> RunLongReportJobAsync(CancellationToken ct)
    {
        await MaterialiseLongReportScenarioAsync(ct);
        return await RunNodeOnceAsync("long-report", ct);
    }

    // The production node composition, a signed job, one listener pass; the job's id.
    private async Task<string> RunNodeOnceAsync(string scenario, CancellationToken ct)
    {
        NodeConfiguration configuration = TestHost.NodeConfigurationFor(_harness.Bus, CliHarness.HomeLaptop);
        var environment = new Dictionary<string, string> { ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = scenario };
        if (Directory.Exists(ScenarioDir))
        {
            environment["ZYGGY_FAKE_CLAUDE_SCENARIO_DIR"] = ScenarioDir;
        }

        await using ServiceProvider services = TestHost.BuildRunnerListener(_harness.Bus, CliHarness.HomeLaptop, _harness.Store, FakeClaude.ExecutablePath, configuration, o =>
        {
            o.NodeDir = _harness.Scratch.File("node-run");
            o.TimeoutOverride = TimeSpan.FromSeconds(30);
            o.ModelEnvironment = environment;
        });
        BusListener listener = services.GetRequiredService<BusListener>();
        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        SeededJob job = await _harness.Bus.SeedSignedJobAsync(
            CliHarness.Central, CliHarness.HomeLaptop, TestKeys.Acme1, _harness.Store, JobTask,
            fields: new JobFields(_project.Path, TimeoutMinutes: 2), ct: ct);
        (await services.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();
        (await listener.ProcessOnceAsync(ct)).Should().Be(1);
        return job.Id.Value;
    }

    // fake-claude's "done" scenario with its result text replaced by a preamble and the 5,000-character REPORT.
    private async Task MaterialiseLongReportScenarioAsync(CancellationToken ct)
    {
        string[] lines = (await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(FakeClaude.ExecutablePath)!, "scenarios", "done.jsonl"), ct))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
        JsonNode result = JsonNode.Parse(lines[^1])!;
        result["result"] = "Read the README.\n\n" + LongReport;
        lines[^1] = result.ToJsonString();
        Directory.CreateDirectory(ScenarioDir);
        await File.WriteAllTextAsync(Path.Combine(ScenarioDir, "long-report.jsonl"), string.Join('\n', lines) + "\n", new UTF8Encoding(false), ct);
    }
}
