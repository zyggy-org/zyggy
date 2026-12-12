using System.Text;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Jobs;

/// <summary>
/// Spec 67 slice 1 (AC-1, BR-1): a report says in plain words what changed, what it means and what is to decide. The home laptop is the
/// production listener with the job runner and <c>tools/fake-claude</c> over its checkout of a local bare repository; the prompt the fake
/// receives on standard input is captured, and Central's <c>zyggy report &lt;id&gt;</c> runs in process over a second checkout.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ReportFormRoundTripTests : IAsyncLifetime
{
    // BR-1: the four parts in order, and the two rules (the REPORT in the answer's own text; an id only beside its words).
    private const string ReportAsk =
        "finish with a section titled REPORT, written in your own reply text and never only as a reference to a file, with these parts in this order:\n"
        + "summary: at most 10 lines, first what changed in plain words, then what it means for the owner;\n"
        + "decisions: for each decision, the question in plain language, the options with the consequence of each, your recommendation and what happens if the owner says nothing; or none;\n"
        + "files_changed;\n"
        + "open_questions.\n"
        + "In the REPORT an id (of a spec, a slice, a criterion or a decision) appears only beside the words it stands for.\n";

    // A report in BR-1's form, with a decisions part, as the job's final answer.
    private const string Report =
        "REPORT\n"
        + "summary:\n"
        + "- The sign-in page now remembers the last user name (the remember-me slice, slice 3).\n"
        + "- For the owner: nothing to do before the next release.\n"
        + "decisions:\n"
        + "- How long is the user name kept? Options: 30 days, fewer sign-ins but longer on a shared machine; 7 days, safer on a shared machine. Recommended: 7 days. If you say nothing: 7 days stays.\n"
        + "files_changed:\n"
        + "- src/SignIn.cs\n"
        + "open_questions:\n"
        + "- none";

    private static readonly string[] AllowedTools = ["Read"];

    private CliHarness _harness = null!;

    private ScratchProject _project = null!;

    private BusRepoFixture Bus => _harness.Bus;

    private string StdinPath => _harness.Scratch.File("stdin.bin");

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        _harness = await CliHarness.CreateAsync(ct);
        _project = await ScratchProject.CreateAsync(Bus, ct);
    }

    public async ValueTask DisposeAsync()
    {
        _project?.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-1: the prompt the job gets holds BR-1's four parts in order and its two rules, before the TASK.
    [Fact]
    public async Task JobRun_AnyJob_PromptAsksForTheReportForm()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        await RunJobAsync(ct);

        // Assert
        string prompt = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(StdinPath, ct));
        prompt.IndexOf(ReportAsk, StringComparison.Ordinal).Should().BeInRange(0, prompt.IndexOf("\n<<<\n", StringComparison.Ordinal), prompt);
    }

    // AC-1: a report written in the form, with a decisions part, is printed by `zyggy report` unchanged.
    [Fact]
    public async Task ZyggyReport_ReportInTheForm_PrintedUnchanged()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId job = await RunJobAsync(ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["pull", "-q", "--rebase", "origin", "main"], ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["report", job.Value], _harness.CentralNodeJson, ct: ct);

        // Assert
        new { Exit = exit, Status = console.Stdout.Split('\n')[0], Body = console.Stdout[(console.Stdout.IndexOf("\nbody:\n", StringComparison.Ordinal) + 7)..] }
            .Should().BeEquivalentTo(new { Exit = 0, Status = "status: done", Body = Report + "\n" }, console.Stdout + console.Stderr);
    }

    // Seeds a job central → home-laptop, runs it once through the production listener with the fake claude, and returns its id.
    private async Task<EnvelopeId> RunJobAsync(CancellationToken ct)
    {
        string scenarios = Scenario();
        await using ServiceProvider node = TestHost.BuildRunnerListener(
            Bus,
            CliHarness.HomeLaptop,
            _harness.Store,
            FakeClaude.ExecutablePath,
            TestHost.NodeConfigurationFor(Bus, CliHarness.HomeLaptop),
            o =>
            {
                o.NodeDir = _harness.Scratch.File("node");
                o.TimeoutOverride = TimeSpan.FromSeconds(30);
                o.ModelEnvironment = new Dictionary<string, string>
                {
                    ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "report-form",
                    ["ZYGGY_FAKE_CLAUDE_SCENARIO_DIR"] = scenarios,
                    ["ZYGGY_FAKE_CLAUDE_STDIN_CAPTURE"] = StdinPath,
                };
            });
        BusListener listener = node.GetRequiredService<BusListener>();
        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        var fields = new JobFields(_project.Path, TimeoutMinutes: 2, AllowedTools: AllowedTools);
        SeededJob job = await Bus.SeedSignedJobAsync(CliHarness.Central, CliHarness.HomeLaptop, TestKeys.Acme1, _harness.Store, "Add remember-me to the sign-in page.\n", fields: fields, ct: ct);
        (await node.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();
        (await listener.ProcessOnceAsync(ct)).Should().Be(1);
        return job.Id;
    }

    // The scenario in its own folder: one assistant text that ends in the report, and a result whose text is that answer.
    private string Scenario()
    {
        string dir = Directory.CreateDirectory(_harness.Scratch.File("scenarios")).FullName;
        string answer = JsonSerializer.Serialize("Done: the sign-in page remembers the user name.\n\n" + Report);
        var sb = new StringBuilder();
        sb.Append("{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"fake-session\",\"model\":\"fake-model-1\"}\n");
        sb.Append("{\"type\":\"assistant\",\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":").Append(answer).Append("}]}}\n");
        sb.Append("{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"num_turns\":1,\"duration_ms\":900,\"total_cost_usd\":0.01,\"usage\":{\"input_tokens\":1,\"output_tokens\":1},\"permission_denials\":[],\"result\":")
            .Append(answer).Append("}\n");
        File.WriteAllText(Path.Combine(dir, "report-form.jsonl"), sb.ToString());
        return dir;
    }
}
