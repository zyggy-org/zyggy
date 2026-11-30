using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 48 slice 3 (AC-12 golden and capability, AC-13, AC-26 submit): on Central the owner runs <c>zyggy problem submit</c> in process
/// over Central's checkout of the bare bus, whose registry files the test seeds in each shape; the job lands in the one machine's
/// <c>jobs/</c> folder on <c>main</c>, or nothing is written and the exit code and line say why.
/// </summary>
public sealed partial class ProblemSubmitTests : IAsyncLifetime
{
    private const string Title = "Checkout total wrong after coupon";

    private const string Text = Title + "\nSteps: add two items, apply SAVE10, the total drops by 20.\n";

    private const string AwsKey = "AKIAABCDEFGHIJKLMNOP";

    private static readonly MachineName WorkLaptop = MachineName.Parse("work-laptop");

    private static readonly MachineName SpareLaptop = MachineName.Parse("spare-laptop");

    private static readonly string[] HomeTools = ["Read", "Grep", "Bash(dotnet test *)", "Bash(zyggy recall *)"];

    private static readonly string[] WorkSet = ["Read", "Grep", "Glob", "Edit", "Write", "Bash(zyggy recall *)"];

    private static readonly string[] AllCapabilities =
        [RegistryDocument.CommandCapability, RegistryDocument.FetchCapability, RegistryDocument.ModelCapability, RegistryDocument.ProblemsCapability, RegistryDocument.SupervisionCapability];

    private static readonly string[] WithoutProblems =
        [RegistryDocument.CommandCapability, RegistryDocument.FetchCapability, RegistryDocument.ModelCapability, RegistryDocument.SupervisionCapability];

    private CliHarness _harness = null!;

    private string _central = null!;

    private string NodeDir => _harness.NodeDirOf("central-problems");

    private string Register => Path.Combine(NodeDir, "problems", "register.jsonl");

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _central = CentralNodeJson([WorkLaptop]);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-12, AC-13: a problem for a home project goes to the one machine publishing it as kind problem in a worktree on zyggy/<id>,
    // with the agent, limits and Central's problems.allowedTools as given, the problem text as body and its first line as description;
    // the register holds the id, machine, project and title, never the text.
    [Fact]
    public async Task Submit_HomeProject_ProblemJobOnTheOneMachinePublishingIt_RegisterHoldsNoText()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);
        await SeedRegistryAsync(WorkLaptop, "ledger", namesOnly: true, AllCapabilities, ct);
        string file = WriteProblem(Text);

        // Act
        var (exit, console) = await _harness.RunAsync(["problem", "submit", "--project", "shop", "--agent", "shop-debugger", "--timeout", "60", "--max-turns", "40", file], _central, ct: ct);

        // Assert
        Model job = await SubmittedJobAsync(console.Stdout, CliHarness.HomeLaptop, ct);
        new
        {
            Exit = exit,
            job.Header.To,
            job.Job!.Kind,
            job.Job.Worktree,
            job.Job.Branch,
            job.Job.Project,
            job.Job.Agent,
            job.Job.Description,
            job.Job.TimeoutMinutes,
            job.Job.MaxTurns,
            job.Job.AllowedTools,
            job.BodyText,
            Register = RegisterEntries(),
        }.Should().BeEquivalentTo(new
        {
            Exit = 0,
            To = CliHarness.HomeLaptop,
            Kind = JobKind.Problem,
            Worktree = true,
            Branch = (string?)null,
            Project = "shop",
            Agent = "shop-debugger",
            Description = Title,
            TimeoutMinutes = 60,
            MaxTurns = 40,
            AllowedTools = HomeTools,
            BodyText = Text,
            Register = new[] { Entry(job.Header.Id, CliHarness.HomeLaptop, "shop", Title) },
        }, o => o.WithStrictOrdering(), console.Stderr);
    }

    // AC-13: without --agent the job carries none (the project's default); the problem text read from standard input with "-".
    [Fact]
    public async Task Submit_WithoutAgent_TextOnStdin_JobCarriesNoAgent()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["problem", "submit", "--project", "shop", "-"], _central, stdin: Text, ct: ct);

        // Assert
        Model job = await SubmittedJobAsync(console.Stdout, CliHarness.HomeLaptop, ct);
        new { Exit = exit, job.Job!.Agent, job.BodyText }.Should().BeEquivalentTo(new { Exit = 0, Agent = (string?)null, BodyText = Text }, console.Stderr);
    }

    // AC-13, Q13: to a work machine only the title travels: body and description are the title, the tools are the fixed work set
    // whatever problems.allowedTools says, the output names the detail command, and the register holds the title only.
    [Fact]
    public async Task Submit_WorkProjectWithTitleOnly_TitleIsTheBody_WorkSet_OutputNamesTheDetailCommand()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(WorkLaptop, "ledger", namesOnly: true, AllCapabilities, ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["problem", "submit", "--project", "ledger", "--title", Title], _central, ct: ct);

        // Assert
        Model job = await SubmittedJobAsync(console.Stdout, WorkLaptop, ct);
        string id = job.Header.Id.Value;
        new
        {
            Exit = exit,
            job.Job!.Kind,
            job.Job.Worktree,
            job.Job.Description,
            job.Job.AllowedTools,
            job.BodyText,
            Detail = console.Stdout.Split('\n')[1],
            Register = RegisterEntries(),
        }.Should().BeEquivalentTo(new
        {
            Exit = 0,
            Kind = JobKind.Problem,
            Worktree = true,
            Description = Title,
            AllowedTools = WorkSet,
            BodyText = Title + "\n",
            Detail = $"paste the detail on work-laptop: zyggy problem detail {id} <file | ->",
            Register = new[] { Entry(job.Header.Id, WorkLaptop, "ledger", Title) },
        }, o => o.WithStrictOrdering(), console.Stderr);
    }

    // AC-13: routing never guesses: no machine or two machines publishing the name → exit 3, the line names them, nothing written.
    [Theory]
    [InlineData("nope", "zyggy: refused: no machine publishes nope")]
    [InlineData("shop", "zyggy: refused: more than one machine publishes shop: home-laptop, spare-laptop")]
    public async Task Submit_NoOrSeveralMachinesPublishTheProject_ExitThreeNothingWritten(string project, string line)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);
        await SeedRegistryAsync(SpareLaptop, "shop", namesOnly: false, AllCapabilities, ct);

        // Act + Assert
        await AssertRefusedAsync(["problem", "submit", "--project", project, WriteProblem(Text)], _central, null, 3, line, ct);
    }

    // AC-13 and the order of the checks: an unattended run is refused first, even when --title is missing for a work target.
    [Theory]
    [InlineData("ZYGGY_HOOKS", "off", "shop")]
    [InlineData("ZYGGY_JOB", "01M8PF0000QJMS6AKNS351RKK9", "shop")]
    [InlineData("ZYGGY_HOOKS", "off", "ledger")]
    public async Task Submit_InAnUnattendedRun_ExitThreeNothingWritten(string variable, string value, string project)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);
        await SeedRegistryAsync(WorkLaptop, "ledger", namesOnly: true, AllCapabilities, ct);
        string[] args = project == "shop" ? ["problem", "submit", "--project", "shop", WriteProblem(Text)] : ["problem", "submit", "--project", "ledger"];

        // Act + Assert
        await AssertRefusedAsync(args, _central, new Dictionary<string, string?> { [variable] = value }, 3, "zyggy: refused: problem submit runs only in the owner's session on central", ct);
    }

    // AC-13: only Central submits a problem.
    [Fact]
    public async Task Submit_OnALaptop_ExitThreeNothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);

        // Act + Assert
        await AssertRefusedAsync(["problem", "submit", "--project", "shop", WriteProblem(Text)], _harness.HomeLaptopNodeJson, null, 3, "zyggy: refused: problem submit runs only in the owner's session on central", ct);
    }

    // AC-12, AC-13 order: a target without the capability problems is refused before any target-kind usage check.
    [Theory]
    [InlineData("shop", false, "upgrade home-laptop first")]
    [InlineData("ledger", true, "upgrade work-laptop first")]
    public async Task Submit_TargetWithoutProblemsCapability_ExitThreeUpgradeFirst(string project, bool namesOnly, string upgrade)
    {
        // Arrange: the work target also gets a problem text, which step 6 would refuse with exit 2
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(namesOnly ? WorkLaptop : CliHarness.HomeLaptop, project, namesOnly, WithoutProblems, ct);

        // Act + Assert
        await AssertRefusedAsync(["problem", "submit", "--project", project, WriteProblem(Text)], _central, null, 3, "zyggy: refused: " + upgrade, ct);
    }

    // AC-26: a names-only machine outside workMachines, and a full-detail machine inside it, are refused: the signals disagree.
    [Theory]
    [InlineData("spare-laptop", true)]
    [InlineData("work-laptop", false)]
    public async Task Submit_WorkSignalsDisagree_ExitThreeNothingWritten(string machine, bool namesOnly)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(MachineName.Parse(machine), "ledger", namesOnly, AllCapabilities, ct);

        // Act + Assert
        await AssertRefusedAsync(["problem", "submit", "--project", "ledger", "--title", Title], _central, null, 3, "zyggy: refused: work machine signals disagree", ct);
    }

    public static TheoryData<string, string[], string?, string> UsageCases => new()
    {
        { "a work target with a problem file", ["--project", "ledger", "--title", Title, "{file}"], null, "zyggy: problem: a work problem carries only a title; paste the detail on work-laptop with zyggy problem detail <id>" },
        { "a work target with stdin", ["--project", "ledger", "--title", Title, "-"], Text, "zyggy: problem: a work problem carries only a title; paste the detail on work-laptop with zyggy problem detail <id>" },
        { "a work target without --title", ["--project", "ledger"], null, "zyggy: problem: a work problem needs --title" },
        { "a home target without a problem text", ["--project", "shop"], null, "zyggy: problem: give the problem as a file or - for standard input" },
        { "--timeout 0 before routing", ["--project", "nope", "--timeout", "0", "{file}"], null, "zyggy: timeout_minutes: timeout_minutes must be between 1 and 1440" },
        { "--max-turns 0 before routing", ["--project", "nope", "--max-turns", "0", "{file}"], null, "zyggy: max_turns: max_turns must be at least 1" },
        { "an agent name of another shape before routing", ["--project", "nope", "--agent", "shop debugger", "{file}"], null, "zyggy: agent: agent must be 1–64 characters of A–Z a–z 0–9 . _ -" },
    };

    // AC-13 and the order of the checks: usage → exit 2, nothing written; target-independent usage before routing.
    [Theory]
    [MemberData(nameof(UsageCases))]
    public async Task Submit_Usage_ExitTwoNothingWritten(string because, string[] options, string? stdin, string line)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);
        await SeedRegistryAsync(WorkLaptop, "ledger", namesOnly: true, AllCapabilities, ct);
        string file = WriteProblem(Text);

        // Act + Assert
        await AssertRefusedAsync(["problem", "submit", .. options.Select(o => o == "{file}" ? file : o)], _central, null, 2, line, ct, stdin, because);
    }

    public static TheoryData<string, string[], string> PatternCases => new()
    {
        { "a work title with a secret", ["--project", "ledger", "--title", "key " + AwsKey], "zyggy: refused: title matches secret pattern aws-access-key" },
        { "a work title with an e-mail address", ["--project", "ledger", "--title", "ask bob@example.com"], "zyggy: refused: title matches a contact-detail pattern" },
        { "a home title with a phone number", ["--project", "shop", "--title", "call +32 470 12 34 56", "{file}"], "zyggy: refused: title matches a contact-detail pattern" },
        { "a home problem text with a secret", ["--project", "shop", "{secret}"], "zyggy: refused: body matches secret pattern aws-access-key" },
        { "a home problem text over 64 KiB", ["--project", "shop", "{large}"], "zyggy: refused: body is longer than 64 KiB" },
    };

    // AC-13: a secret or contact detail in the title, a secret in the text or a text over 64 KiB → exit 5, nothing written.
    [Theory]
    [MemberData(nameof(PatternCases))]
    public async Task Submit_PatternOrSize_ExitFiveNothingWritten(string because, string[] options, string line)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);
        await SeedRegistryAsync(WorkLaptop, "ledger", namesOnly: true, AllCapabilities, ct);
        var files = new Dictionary<string, string>
        {
            ["{file}"] = WriteProblem(Text),
            ["{secret}"] = WriteProblem("Login fails\nThe log shows " + AwsKey + "\n", "secret.md"),
            ["{large}"] = WriteProblem("Too long\n" + new string('x', 65_536) + "\n", "large.md"),
        };

        // Act + Assert
        await AssertRefusedAsync(["problem", "submit", .. options.Select(o => files.GetValueOrDefault(o, o))], _central, null, 5, line, ct, because: because);
    }

    // AC-13: the description of a home problem is its first line cut to the description limit; the body keeps the whole text.
    [Fact]
    public async Task Submit_HomeProblemWithLongFirstLine_DescriptionCutToTheLimit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);
        string text = string.Concat(Enumerable.Repeat("coupon total ", 20)).TrimEnd() + "\nmore\n";

        // Act
        var (exit, console) = await _harness.RunAsync(["problem", "submit", "--project", "shop", WriteProblem(text)], _central, ct: ct);

        // Assert
        Model job = await SubmittedJobAsync(console.Stdout, CliHarness.HomeLaptop, ct);
        new { Exit = exit, job.Job!.Description, job.BodyText }
            .Should().BeEquivalentTo(new { Exit = 0, Description = string.Concat(Enumerable.Repeat("coupon total ", 15)) + "coupo", BodyText = text }, console.Stderr + console.Stdout);
    }

    // AC-13: a byte-order mark and Windows line ends on standard input are not part of the problem: the title is the first line.
    [Fact]
    public async Task Submit_TextOnStdinWithBomAndCrLf_TitleWithoutTheMark()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["problem", "submit", "--project", "shop", "-"], _central, stdin: "﻿" + Text.Replace("\n", "\r\n", StringComparison.Ordinal), ct: ct);

        // Assert
        Model job = await SubmittedJobAsync(console.Stdout, CliHarness.HomeLaptop, ct);
        new { Exit = exit, job.Job!.Description, job.BodyText }.Should().BeEquivalentTo(new { Exit = 0, Description = Title, BodyText = Text }, console.Stderr);
    }

    // AC-13: a home problem text with no line to use as its title, a problem file that cannot be read → exit 2, nothing written.
    [Theory]
    [InlineData("blank", "zyggy: problem: the problem has no line to use as its title; give --title")]
    [InlineData("missing", "zyggy: problem: cannot read {path}")]
    public async Task Submit_HomeProblemTextUnusable_ExitTwoNothingWritten(string kind, string line)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);
        string path = kind == "blank" ? WriteProblem("\n  \n\n", "blank.md") : _harness.Scratch.File("no-such-problem.md");

        // Act + Assert
        await AssertRefusedAsync(["problem", "submit", "--project", "shop", path], _central, null, 2, line.Replace("{path}", path, StringComparison.Ordinal), ct);
    }

    // Configuration errors before any routing: Central's node.json without signWith, a bus that cannot be pulled → exit 3, nothing written.
    [Fact]
    public async Task Submit_SignWithMissing_ExitThreeNothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);
        string nodeJson = _harness.WriteNodeJson(CliHarness.Central, _harness.Bus.SenderDir, "central-nosign", omitSignWith: true);

        // Act + Assert
        await AssertRefusedAsync(["problem", "submit", "--project", "shop", WriteProblem(Text)], nodeJson, null, 3, "zyggy: configuration error: signWith missing", ct);
    }

    // The registry files are read only after a pull; a pull that fails refuses the submit with git's line.
    [Fact]
    public async Task Submit_BusPullFails_ExitThreeNothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(CliHarness.HomeLaptop, "shop", namesOnly: false, AllCapabilities, ct);
        int before = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(
            ["problem", "submit", "--project", "shop", WriteProblem(Text)],
            _central,
            more: s => s.AddSingleton<IProcessRunner>(new FailingPull(_harness.Hooks)),
            ct: ct);

        // Assert
        new
        {
            Exit = exit,
            Refused = console.Stderr.StartsWith("zyggy: configuration error: bus pull failed: ", StringComparison.Ordinal),
            Stdout = console.Stdout,
            Commits = await _harness.CommitCountOnMainAsync(ct),
            Register = File.Exists(Register),
        }.Should().BeEquivalentTo(new { Exit = 3, Refused = true, Stdout = string.Empty, Commits = before, Register = false }, console.Stderr);
    }

    [GeneratedRegex(@"^submitted (?<id>[0-9A-Z]{26}) to (?<to>[a-z0-9-]+) \(")]
    private static partial Regex SubmittedLine();

    // The register's keys are exactly these: ids, machine, project, title and when — no field that could hold a problem text.
    private static RegisterEntry Entry(EnvelopeId id, MachineName machine, string project, string title) =>
        new("id,machine,project,submitted,title", id.Value, machine.Value, project, title);

    private RegisterEntry[] RegisterEntries() =>
        File.Exists(Register)
            ? [.. File.ReadAllLines(Register).Select(l => (JsonObject)JsonNode.Parse(l)!).Select(o => new RegisterEntry(
                string.Join(",", o.Select(p => p.Key).Order(StringComparer.Ordinal)),
                o["id"]?.GetValue<string>(),
                o["machine"]?.GetValue<string>(),
                o["project"]?.GetValue<string>(),
                o["title"]?.GetValue<string>()))]
            : [];

    private async Task<Model> SubmittedJobAsync(string stdout, MachineName to, CancellationToken ct)
    {
        Match line = SubmittedLine().Match(stdout);
        line.Success.Should().BeTrue(stdout);
        var id = EnvelopeId.Parse(line.Groups["id"].Value);
        return await _harness.ParseOnMainAsync(BusPaths.EnvelopeFile(BusPaths.Jobs(CliHarness.Acme, to), id), ct);
    }

    private async Task AssertRefusedAsync(
        string[] args,
        string nodeJson,
        IReadOnlyDictionary<string, string?>? environment,
        int expectedExit,
        string line,
        CancellationToken ct,
        string? stdin = null,
        string because = "")
    {
        int before = await _harness.CommitCountOnMainAsync(ct);
        var (exit, console) = await _harness.RunAsync(args, nodeJson, stdin: stdin, extraEnvironment: environment, ct: ct);
        new
        {
            Exit = exit,
            Stderr = console.Stderr.TrimEnd(),
            Stdout = console.Stdout,
            Commits = await _harness.CommitCountOnMainAsync(ct),
            Register = File.Exists(Register),
        }.Should().BeEquivalentTo(new { Exit = expectedExit, Stderr = line, Stdout = string.Empty, Commits = before, Register = false }, because);
    }

    private string WriteProblem(string text, string name = "problem.md")
    {
        string path = _harness.Scratch.File(name);
        File.WriteAllText(path, text);
        return path;
    }

    private string CentralNodeJson(IReadOnlyList<MachineName> workMachines)
    {
        string outbound = _harness.Scratch.File("memory-business-outbound").Replace('\\', '/');
        string machines = string.Join(", ", workMachines.Select(m => "\"" + m.Value + "\""));
        string tools = string.Join(", ", HomeTools.Select(t => "\"" + t + "\""));
        return NodeJson.Write(
            _harness.Scratch.File("config-central-problems"),
            CliHarness.Acme,
            CliHarness.Central,
            TestKeys.Acme1,
            busLocalPath: _harness.Bus.SenderDir,
            remote: TestHost.Remote.HttpsUrl!.ToString(),
            secretsRoot: _harness.SecretsRoot,
            claudePath: FakeClaude.ExecutablePath,
            nodeDir: NodeDir,
            extraTopLevelJson: $"\"supervision\": {{ \"workMachines\": [{machines}], \"outboundPaths\": [\"{outbound}\"] }},\n  \"problems\": {{ \"allowedTools\": [{tools}] }}");
    }

    private async Task SeedRegistryAsync(MachineName machine, string project, bool namesOnly, IReadOnlyList<string> capabilities, CancellationToken ct)
    {
        var entry = new RegistryProject(project, namesOnly ? null : "/home/alice/dev/" + project, namesOnly ? null : "main", [], [], null);
        var registry = new RegistryDocument(CliHarness.Acme, machine, RegistryOs.Windows, DateTimeOffset.UtcNow.AddMinutes(-1), null, null, [entry])
        {
            Capabilities = capabilities,
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, machine), registry.Serialize(), "seed: " + machine.Value + " registry", ct);
    }

    private sealed record RegisterEntry(string Keys, string? Id, string? Machine, string? Project, string? Title);

    // The real git for every command but `git pull`, which fails as an unreachable remote would.
    private sealed class FailingPull(IProcessRunner inner) : IProcessRunner
    {
        public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken cancellationToken) =>
            spec.Arguments.Contains("pull")
                ? Task.FromResult(new ProcessResult(1, string.Empty, "fatal: unable to access the remote", TimedOut: false, StartFailed: false, StdoutTruncated: false, TimeSpan.Zero))
                : inner.RunAsync(spec, cancellationToken);
    }
}
