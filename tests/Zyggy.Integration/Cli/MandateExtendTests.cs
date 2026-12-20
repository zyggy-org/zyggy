using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Jobs.Hook;
using Zyggy.Core.Registry;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 70 slice 10 (AC-10) through the real verbs, real git and a bare bus: <c>zyggy mandate extend &lt;id&gt; --step s --jobs n</c>
/// writes a signed <c>next</c> decision with <c>step_jobs</c>; the step's cap grows by it for <c>zyggy submit --mandate</c>; every
/// refusal writes nothing; the job hook verb refuses the verb in every guarded run, whatever the tool list.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MandateExtendTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(T);

    private CliHarness _harness = null!;

    private string _centralJson = null!;

    private EnvelopeId _mandate = null!;

    private int _sequence;

    public async ValueTask InitializeAsync()
    {
        var ct = CancellationToken.None;
        _harness = await CliHarness.CreateAsync(ct);
        _centralJson = _harness.WriteNodeJson(CliHarness.Central, _harness.Bus.SenderDir, "central");
        var registry = new RegistryDocument(CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, T.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), registry.Serialize(), "seed: home-laptop registry", ct);
        _mandate = EnvelopeId.Parse(await GrantAsync(ct));
        await SeedReportAsync("s1", "build", ReportStatus.Done, ct);
        await SeedReportAsync("s1", "verify", ReportStatus.Done, ct);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-10: the decision is a signed next in reply to the mandate, with the step, step_jobs 2 and by session; stdout says the new cap.
    [Fact]
    public async Task Extend_StuckStep_WritesSignedNextWithStepJobs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        var (exit, console) = await ExtendAsync(["--step", "s1", "--jobs", "2"], ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        string id = console.Stdout.Split(' ', 3)[1];
        Model decision = await _harness.ParseOnMainAsync(BusPaths.EnvelopeFile(BusPaths.Decisions(CliHarness.Acme, CliHarness.Central), EnvelopeId.Parse(id)), ct);
        new
        {
            Stdout = console.Stdout.TrimEnd(),
            decision.Header.InReplyTo,
            decision.Decision!.Kind,
            decision.Decision.Mandate,
            decision.Decision.Step,
            decision.Decision.StepJobs,
            decision.Decision.By,
        }.Should().BeEquivalentTo(new
        {
            Stdout = "extended " + id + "  step 's1': 2 more job(s), cap now 4",
            InReplyTo = (EnvelopeId?)_mandate,
            Kind = DecisionKind.Next,
            Mandate = (EnvelopeId?)_mandate,
            Step = (string?)"s1",
            StepJobs = (int?)2,
            By = (DecisionAuthor?)DecisionAuthor.Session,
        });
    }

    // AC-10: before the extension a submit for the step is refused at the old cap; after it two more pass and the next is refused.
    [Fact]
    public async Task Submit_AfterExtendByTwo_TwoMorePass_TheNextRefusedAtTheNewCap()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (before, _) = await SubmitAsync("build", ct);
        var (extended, extendConsole) = await ExtendAsync(["--step", "s1", "--jobs", "2"], ct);
        extended.Should().Be(0, extendConsole.Stderr);

        // Act
        var (build, _) = await SubmitAsync("build", ct);
        var (prove, _) = await SubmitAsync("prove", ct);
        var (verify, verifyConsole) = await SubmitAsync("verify", ct);

        // Assert
        new { Before = before, Build = build, Prove = prove, Verify = verify, Refusal = verifyConsole.Stderr.Contains("max_jobs_per_step", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Before = 3, Build = 0, Prove = 0, Verify = 3, Refusal = true }, verifyConsole.Stderr);
    }

    // AC-10: unattended is refused by the verb, nothing written.
    [Theory]
    [InlineData("ZYGGY_HOOKS", "off")]
    [InlineData("ZYGGY_JOB", "01MA9SBDDW2W618XPFFX86FA1W")]
    public async Task Extend_Unattended_Refused_NothingWritten(string variable, string value)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        IReadOnlyList<string> before = await DecisionFilesAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(
            ["mandate", "extend", _mandate.Value, "--step", "s1", "--jobs", "2"], _centralJson, extraEnvironment: new Dictionary<string, string?> { [variable] = value }, more: Clock, ct: ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd(), Decisions = await DecisionFilesAsync(ct) }
            .Should().BeEquivalentTo(new { Exit = 3, Stderr = "zyggy: refused: a step is extended only in an attended session", Decisions = before });
    }

    // AC-10: a machine that is not Central is refused, nothing written.
    [Fact]
    public async Task Extend_NotCentral_Refused_NothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string laptop = _harness.WriteNodeJson(CliHarness.HomeLaptop, _harness.Bus.SenderDir, "home-laptop");
        IReadOnlyList<string> before = await DecisionFilesAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "extend", _mandate.Value, "--step", "s1", "--jobs", "2"], laptop, more: Clock, ct: ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd(), Decisions = await DecisionFilesAsync(ct) }
            .Should().BeEquivalentTo(new { Exit = 3, Stderr = "zyggy: refused: only central extends a mandate", Decisions = before });
    }

    // AC-10: --jobs outside 1 to 4, a step without a job, a sum above 8: refused, nothing written.
    [Theory]
    [InlineData("s1", "0", "mandate extend: --jobs is 1 to 4")]
    [InlineData("s1", "5", "mandate extend: --jobs is 1 to 4")]
    [InlineData("s9", "2", "mandate extend: step 's9' has no job under the mandate")]
    public async Task Extend_RuleBroken_Refused_NothingWritten(string step, string jobs, string detail)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        IReadOnlyList<string> before = await DecisionFilesAsync(ct);

        // Act
        var (exit, console) = await ExtendAsync(["--step", step, "--jobs", jobs], ct);

        // Assert
        new { Exit = exit, Refused = console.Stderr.Contains(detail, StringComparison.Ordinal), Decisions = await DecisionFilesAsync(ct) }
            .Should().BeEquivalentTo(new { Exit = 3, Refused = true, Decisions = before }, console.Stderr);
    }

    // AC-10: two extensions of 4 make 8 extra; a third is refused, nothing written.
    [Fact]
    public async Task Extend_SumAboveEight_Refused_NothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        (await ExtendAsync(["--step", "s1", "--jobs", "4"], ct)).Exit.Should().Be(0);
        (await ExtendAsync(["--step", "s1", "--jobs", "4"], ct)).Exit.Should().Be(0);
        IReadOnlyList<string> before = await DecisionFilesAsync(ct);

        // Act
        var (exit, console) = await ExtendAsync(["--step", "s1", "--jobs", "1"], ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd(), Decisions = await DecisionFilesAsync(ct) }
            .Should().BeEquivalentTo(new { Exit = 3, Stderr = "zyggy: refused: step: mandate extend: step 's1' already has 8 extra jobs: grant a new mandate", Decisions = before });
    }

    // AC-10: an expired and a paused mandate are refused, nothing written.
    [Theory]
    [InlineData("expired")]
    [InlineData("paused")]
    public async Task Extend_MandateNotActive_Refused_NothingWritten(string state)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await NotActiveAsync(state, ct);
        IReadOnlyList<string> before = await DecisionFilesAsync(ct);

        // Act
        var (exit, console) = await ExtendAsync(["--step", "s1", "--jobs", "2"], ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd(), Decisions = await DecisionFilesAsync(ct) }
            .Should().BeEquivalentTo(new { Exit = 3, Stderr = "zyggy: refused: mandate: mandate extend: the mandate is " + state, Decisions = before });
    }

    // AC-10: a decision written with zyggy decide (which has no way to write step_jobs) leaves the cap unchanged.
    [Fact]
    public async Task Submit_AfterADecideNext_CapUnchanged()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (decided, decideConsole) = await _harness.RunAsync(
            ["decide", "--reply-to", _mandate.Value, "--kind", "next", "--basis", "reported", "--undo", "nothing to undo", "Go on with s1."], _centralJson, more: Clock, ct: ct);
        decided.Should().Be(0, decideConsole.Stderr);

        // Act
        var (exit, console) = await SubmitAsync("build", ct);

        // Assert
        new { Exit = exit, Refusal = console.Stderr.Contains("max_jobs_per_step", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 3, Refusal = true }, console.Stderr);
    }

    // AC-10: the job hook verb refuses every way of running the verb under a bare Bash and Bash(zyggy *), with BR-10's rule.
    [Theory]
    [InlineData("Bash", "zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s1 --jobs 2")]
    [InlineData("Bash", "zyggy.exe mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s1 --jobs 2")]
    [InlineData("Bash", "/opt/zyggy/zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s1 --jobs 2")]
    [InlineData("Bash", "env zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s1 --jobs 2")]
    [InlineData("Bash", "echo x && zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s1 --jobs 2")]
    [InlineData("Bash", "echo 01M9T710FFFFFFFFFFFFFFFFFF | xargs zyggy mandate extend")]
    [InlineData("PowerShell", "& zyggy mandate extend 01M9T710FFFFFFFFFFFFFFFFFF --step s1 --jobs 2")]
    public async Task HookVerb_MandateExtend_Blocked(string tool, string command)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        var (exit, console) = await HookAsync(tool, command, ct);

        // Assert
        new { Exit = exit, Rule = console.Stderr.Contains(HookDecision.MandateExtendRule, StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 2, Rule = true }, console.Stderr);
    }

    // AC-10: show and steps are not refused by this rule.
    [Theory]
    [InlineData("zyggy mandate show")]
    [InlineData("zyggy mandate steps 01M9T710FFFFFFFFFFFFFFFFFF")]
    public async Task HookVerb_OtherMandateVerbs_Allowed(string command)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        var (exit, console) = await HookAsync("Bash", command, ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
    }

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private Task<(int Exit, VerbConsole Console)> ExtendAsync(string[] options, CancellationToken ct) =>
        _harness.RunAsync([.. new[] { "mandate", "extend", _mandate.Value }, .. options], _centralJson, more: Clock, ct: ct);

    private Task<(int Exit, VerbConsole Console)> SubmitAsync(string kind, CancellationToken ct) =>
        _harness.RunAsync(["submit", "--to", "home-laptop", "--mandate", _mandate.Value, "--kind", kind, "--step", "s1"], _centralJson, more: Clock, ct: ct);

    // The verb `zyggy hook pre-tool-use` reads the process console (a raw verb); its entry point is driven here with the same arguments
    // the job runner and the supervisor wake pass, the hook input on its stdin.
    private async Task<(int Exit, VerbConsole Console)> HookAsync(string tool, string command, CancellationToken ct)
    {
        string root = _harness.Bus.SenderDir;
        string stdin = new JsonObject
        {
            ["session_id"] = "s1",
            ["hook_event_name"] = "PreToolUse",
            ["cwd"] = root,
            ["tool_name"] = tool,
            ["tool_input"] = new JsonObject { ["command"] = command },
        }.ToJsonString();
        var console = new VerbConsole(stdin);
        int exit = await JobHookVerb.ForThisSystem().RunAsync(
            ["pre-tool-use", "--root", root, "--blocked-file", Path.Combine(root, "blocked.txt"), "--allow", "Bash", "--allow", "PowerShell", "--allow", "Bash(zyggy *)"],
            console.Io,
            ct);
        return (exit, console);
    }

    private async Task NotActiveAsync(string state, CancellationToken ct)
    {
        if (state == "expired")
        {
            _clock.Advance(TimeSpan.FromDays(4));
            return;
        }

        await SeedReportAsync("s2", "build", ReportStatus.Failed, ct);
        await SeedReportAsync("s2", "build", ReportStatus.Failed, ct);
        await SeedReportAsync("s2", "build", ReportStatus.Failed, ct);
    }

    private async Task<IReadOnlyList<string>> DecisionFilesAsync(CancellationToken ct)
    {
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", BusPaths.Decisions(CliHarness.Acme, CliHarness.Central)], ct);
        return [.. listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }

    private async Task SeedReportAsync(string step, string jobType, ReportStatus status, CancellationToken ct)
    {
        DateTimeOffset at = T.AddHours(-2).AddMinutes(++_sequence);
        var fields = new ReportFields(status, status == ReportStatus.Done ? null : "claude_error", NumTurns: 5, Model: "claude-test", Mandate: _mandate, Step: step, JobType: jobType);
        await _harness.Bus.SeedSignedReportAsync(
            CliHarness.HomeLaptop, CliHarness.Central, EnvelopeId.New(at.AddMinutes(-1)), TestKeys.Acme1, _harness.Store, "## REPORT\nsummary: ok\n", created: at, fields: fields, ct: ct);
    }

    private async Task<string> GrantAsync(CancellationToken ct)
    {
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral();
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", "_specs/12-booking-pool.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
                "--allowed-tools", "Read,Edit", "--max-jobs", "20", "--max-jobs-per-step", "2", "--expires", "3d",
            ],
            central,
            extraEnvironment: health,
            more: Clock,
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1];
    }
}
