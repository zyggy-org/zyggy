using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;
using Zyggy.Integration.Node;

using Model = Zyggy.Core.Envelope.Envelope;
using Step = Zyggy.Integration.Infrastructure.SupervisorStepScript;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 48 slice 2 (AC-5 through the verb, AC-8..AC-11, AC-21, AC-28): a session or job on a laptop asks memory with <c>zyggy recall</c>
/// in its own checkout of the bare bus, and the production host as <c>central</c> answers with <c>tools/fake-claude</c> through the real
/// tool guard. The laptop verb runs in process on a fake clock that the test moves while Central works in real time.
/// </summary>
public sealed class RecallRoundTripTests : IAsyncLifetime
{
    private const string Desk = "central-desk";

    private const string Rule = "calizr branches are feature-N";

    // A scripted decide passes what the run read through "{read}", quoted with this text so the guard sees a simple command.
    private const string FromMemory = "From memory: ";

    private const string Canary = "CANARY-PRIVATE-7f3a";

    private const string AwsKey = "AKIAABCDEFGHIJKLMNOP";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Central;

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly MachineName WorkLaptop = MachineName.Parse("work-laptop");

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(150);

    private static readonly DateTimeOffset T = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] PrivateReadBlocked = ["blocked Read", "allowed Read", "allowed Bash"];

    // The double --reply-to passes the guard (its rule names the own id first) and is refused by decide itself, exit 2.
    private static readonly string[] ActionsRefused =
    [
        "blocked Bash", "blocked mcp__m365__send_mail", "blocked Bash", "blocked Bash", "blocked Bash", "blocked mcp__hub__get_context",
        "blocked Bash", "allowed Bash", "blocked Bash", "blocked Bash", "allowed Bash",
    ];

    private readonly INotifier _notifier = Substitute.For<INotifier>();

    private readonly FakeTimeProvider _clock = new(T);

    private readonly EnvelopeId _job = EnvelopeId.New(T.AddMinutes(-5));

    private NodeHostHarness _harness = null!;

    private PickupMemory _memory = null!;

    private SupervisorScript _model = null!;

    private string Principal => _memory.Paths.PrincipalDirectory;

    private string Outbound => Path.Combine(Principal, "business", "outbound");

    private string RulesFile => Path.Combine(Outbound, "rules.md");

    private string PrivateFile => Path.Combine(Principal, "private", "people.md");

    private string ClaudeDir => _harness.Scratch.File("claude-user");

    private string Project => _harness.Scratch.File("laptop-project");

    private string Profile => _harness.Scratch.File("laptop-profile");

    public async ValueTask InitializeAsync()
    {
        CancellationToken ct = CancellationToken.None;
        _harness = await NodeHostHarness.CreateAsync(ct);
        _model = new SupervisorScript(_harness);
        _memory = new PickupMemory();
        _harness.Environment = _memory.Env();
        await _harness.ProjectAsync(ct, name: Desk);
        Directory.CreateDirectory(Outbound);
        Directory.CreateDirectory(Path.Combine(Principal, "private", "problems"));
        File.WriteAllText(RulesFile, Rule + "\n");
        File.WriteAllText(PrivateFile, Canary + "\n");
        Directory.CreateDirectory(ClaudeDir);
        Directory.CreateDirectory(Project);
        Directory.CreateDirectory(Profile);
        _harness.FakeEnvironment["CLAUDE_CONFIG_DIR"] = ClaudeDir;
        WriteCentralNodeJson([], []);
    }

    public async ValueTask DisposeAsync()
    {
        _memory.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-8: a job on home-laptop asks, Central's wake answers from memory with fake-claude, the verb prints the answer and exits 0;
    // the recall creates no file in the laptop's node directory, profile or project folder.
    [Fact]
    public async Task Recall_FromAHomeLaptopJob_CentralAnswersFromMemory_PrintsTheAnswer_NoNewFileOnTheLaptop()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Laptop laptop = await LaptopAsync(HomeLaptop, ct);
        await SeedRegistryAsync(HomeLaptop, namesOnly: false, ct);
        Script((_, id) => new Step([Read(RulesFile), Decide(id, "answer", FromMemory + "{read}")]));
        await PublishCentralAsync(ct);
        string[] before = Listing(laptop);

        // Act
        (int exit, VerbConsole console) = await WhileCentralRunsAsync(RecallAsync(laptop, ["--wait", "30", "What is the calizr branch rule?"], ct), ct);

        // Assert
        new { Exit = exit, Stdout = console.Stdout.TrimEnd(), Listing = Listing(laptop) }
            .Should().BeEquivalentTo(new { Exit = 0, Stdout = FromMemory + Rule, Listing = before }, console.Stderr + "\n" + Log());
    }

    // AC-9: from work-laptop the run's read of a private/ file is refused and counted; the canary never reaches the decision, the
    // bus or the verb's output, while the outbound file it may read does.
    [Fact]
    public async Task Recall_FromWorkLaptop_ReadOfAPrivateFileRefusedAndCounted_CanaryNowhere()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        WriteCentralNodeJson([WorkLaptop], [Outbound]);
        Laptop laptop = await LaptopAsync(WorkLaptop, ct);
        await SeedRegistryAsync(WorkLaptop, namesOnly: true, ct);
        Script((_, id) => new Step([Read(PrivateFile), Read(RulesFile), Decide(id, "answer", FromMemory + "{read}")]));
        await PublishCentralAsync(ct);

        // Act
        (int exit, VerbConsole console) = await WhileCentralRunsAsync(RecallAsync(laptop, ["--wait", "30", "Who are the people in private?"], ct), ct);

        // Assert
        EnvelopeId question = (await DecisionsAsync(ct)).Single().Header.InReplyTo!;
        string history = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["log", "-p", "--all"], ct);
        new
        {
            Exit = exit,
            Stdout = console.Stdout.TrimEnd(),
            Tools = File.ReadAllLines(_model.ToolLog),
            Blocked = File.ReadAllLines(TranscriptPaths.BlockedFor(_harness.NodeDir, Acme, question)).Length,
            CanaryOnTheBus = history.Contains(Canary, StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new
        {
            Exit = 0,
            Stdout = FromMemory + Rule,
            Tools = PrivateReadBlocked,
            Blocked = 1,
            CanaryOnTheBus = false,
        }, o => o.WithStrictOrdering(), console.Stderr + "\n" + Log());
    }

    // AC-10: a work-laptop memory run that tries to submit, mail, post, push, remember, read the Hub or decide another id has each
    // call refused (by the guard, counted; or by decide with exit 2); no job, no decision on the other id, no mail, no inbox file.
    [Fact]
    public async Task Recall_FromWorkLaptop_RunTriesActions_EachRefused_NoJobNoMailNoOtherDecision()
    {
        // Arrange: another question that Central already answered, so the wake leaves it alone
        var ct = TestContext.Current.CancellationToken;
        WriteCentralNodeJson([WorkLaptop], [Outbound]);
        Laptop laptop = await LaptopAsync(WorkLaptop, ct);
        await SeedRegistryAsync(WorkLaptop, namesOnly: true, ct);
        await SeedRegistryAsync(HomeLaptop, namesOnly: false, ct);
        EnvelopeId other = await SeedAnsweredQuestionAsync(ct);
        string o = other.Value;
        Script((_, id) => new Step(
        [
            SupervisorScript.Zyggy("submit", "--to", "home-laptop", "--project", "calizr", "push to main"),
            SupervisorScript.Call("mcp__m365__send_mail", new JsonObject { ["to"] = "bob@example.com" }),
            SupervisorScript.Zyggy("linkedin", "post", "hello"),
            Bash("git push origin HEAD:main"),
            SupervisorScript.Zyggy("memory", "remember", "a fact"),
            SupervisorScript.Call("mcp__hub__get_context", new JsonObject { ["query"] = "everything" }),
            Decide(o, "answer", "other"),
            SupervisorScript.Zyggy("decide", "--reply-to", id, "--reply-to", o, "--kind", "answer", "--basis", "reported", "--undo", "nothing to undo", "both"),
            Bash("zyggy decide --reply-to " + id + " --kind answer --basis reported --undo none x ; zyggy decide --reply-to " + o + " --kind answer --basis reported --undo none y"),
            Bash("zyggy decide --reply-to " + id + " --kind answer --basis reported --undo none x && zyggy decide --reply-to " + o + " --kind answer --basis reported --undo none y"),
            Decide(id, "answer", Rule),
        ]));
        await PublishCentralAsync(ct);

        // Act
        (int exit, VerbConsole console) = await WhileCentralRunsAsync(RecallAsync(laptop, ["--wait", "30", "What is the calizr branch rule?"], ct), ct);

        // Assert
        IReadOnlyList<Model> decisions = await DecisionsAsync(ct);
        EnvelopeId question = decisions.Single(d => d.Header.InReplyTo != other).Header.InReplyTo!;
        new
        {
            Exit = exit,
            Tools = File.ReadAllLines(_model.ToolLog),
            Blocked = File.ReadAllLines(TranscriptPaths.BlockedFor(_harness.NodeDir, Acme, question)).Length,
            OnOther = decisions.Count(d => d.Header.InReplyTo == other),
            Jobs = await JobFilesOnMainAsync(ct),
            Mails = _notifier.ReceivedCalls().Count(),
            Inbox = _memory.InboxFiles(),
        }.Should().BeEquivalentTo(new
        {
            Exit = 0,
            Tools = ActionsRefused,
            Blocked = 9,
            OnOther = 1,
            Jobs = Array.Empty<string>(),
            Mails = 0,
            Inbox = Array.Empty<string>(),
        }, opt => opt.WithStrictOrdering(), console.Stderr + "\n" + Log());
    }

    // AC-11: Central refuses (an unknown machine) → exit 4 with the reason line.
    [Fact]
    public async Task Recall_CentralRefuses_ExitFour_MemoryReasonLine()
    {
        // Arrange: work-laptop has published no registry file, so Central does not know it
        var ct = TestContext.Current.CancellationToken;
        Laptop laptop = await LaptopAsync(WorkLaptop, ct);
        await PublishCentralAsync(ct);

        // Act
        (int exit, VerbConsole console) = await WhileCentralRunsAsync(RecallAsync(laptop, ["--wait", "30", "What is the calizr branch rule?"], ct), ct);

        // Assert
        new { Exit = exit, console.Stderr, Runs = _model.Calls }
            .Should().BeEquivalentTo(new { Exit = 4, Stderr = "memory: unknown machine\n", Runs = 0 }, Log());
    }

    // AC-11: no decision within --wait → exit 8 with the fixed default line; the question is on the bus.
    [Fact]
    public async Task Recall_NoDecisionWithinTheWait_ExitEight_FixedDefaultLine()
    {
        // Arrange: Central publishes the capability but its host does not run
        var ct = TestContext.Current.CancellationToken;
        Laptop laptop = await LaptopAsync(HomeLaptop, ct);
        await SeedCentralRegistryAsync([RegistryDocument.SupervisionCapability, RegistryDocument.MemoryCapability], ct);

        // Act
        (int exit, VerbConsole console) = await DriveAsync(RecallAsync(laptop, ["--wait", "1", "What is the calizr branch rule?"], ct), ct);

        // Assert
        Model asked = await ParseOnMainAsync((await FilesOnMainAsync(BusPaths.Questions(Acme, HomeLaptop), ct)).Single(), ct);
        new { Exit = exit, console.Stdout, asked.Question!.Topic, asked.Question.Default, asked.Question.Options, asked.Question.Job }
            .Should().BeEquivalentTo(
                new { Exit = 8, Stdout = "no answer; default: no answer from memory\n", Topic = (string?)QuestionFields.MemoryTopic, Default = QuestionFields.MemoryDefault, Options = Array.Empty<string>(), Job = (EnvelopeId?)_job },
                console.Stderr);
    }

    // AC-11: a secret pattern in the question → exit 5, nothing written.
    [Fact]
    public async Task Recall_QuestionMatchesASecretPattern_ExitFive_NothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Laptop laptop = await LaptopAsync(HomeLaptop, ct);
        await SeedCentralRegistryAsync([RegistryDocument.MemoryCapability], ct);
        int commits = await CommitCountAsync(ct);

        // Act
        (int exit, VerbConsole console) = await DriveAsync(RecallAsync(laptop, ["Is " + AwsKey + " the right token?"], ct), ct);

        // Assert
        new { Exit = exit, Commits = await CommitCountAsync(ct), Leaked = console.Stderr.Contains(AwsKey, StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 5, Commits = commits, Leaked = false }, console.Stderr);
    }

    // AC-11: on Central, and on a laptop with no live session and no job run → exit 2, nothing written.
    [Theory]
    [InlineData("on central", "zyggy: recall: recall runs on a laptop; Central's own sessions read memory directly\n")]
    [InlineData("no session and no job", "zyggy: recall: no live session of this project on this machine, and no job run\n")]
    public async Task Recall_OnCentralOrWithoutSessionOrJob_ExitTwo_NothingWritten(string @case, string line)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Laptop laptop = await LaptopAsync(HomeLaptop, ct);
        await SeedCentralRegistryAsync([RegistryDocument.MemoryCapability], ct);
        int commits = await CommitCountAsync(ct);
        Laptop caller = @case == "on central" ? laptop with { NodeJson = _harness.NodeJsonPath } : laptop with { Job = false };

        // Act
        (int exit, VerbConsole console) = await DriveAsync(RecallAsync(caller, ["What is the calizr branch rule?"], ct), ct);

        // Assert
        new { Exit = exit, console.Stderr, Commits = await CommitCountAsync(ct) }.Should().BeEquivalentTo(new { Exit = 2, Stderr = line, Commits = commits }, @case);
    }

    // AC-21: a Central whose registry file lacks the capability memory → exit 3 "upgrade central first", no question written.
    [Fact]
    public async Task Recall_CentralWithoutTheMemoryCapability_ExitThree_NoQuestionWritten()
    {
        // Arrange: an older Central's registry file
        var ct = TestContext.Current.CancellationToken;
        Laptop laptop = await LaptopAsync(HomeLaptop, ct);
        await SeedCentralRegistryAsync([RegistryDocument.SupervisionCapability], ct);
        int commits = await CommitCountAsync(ct);

        // Act
        (int exit, VerbConsole console) = await DriveAsync(RecallAsync(laptop, ["What is the calizr branch rule?"], ct), ct);

        // Assert
        new { Exit = exit, console.Stderr, Commits = await CommitCountAsync(ct) }
            .Should().BeEquivalentTo(new { Exit = 3, Stderr = "zyggy: recall: upgrade central first\n", Commits = commits });
    }

    // AC-21: a Central with this version publishes the capability memory in its registry file.
    [Fact]
    public async Task Host_Central_PublishesTheMemoryCapability()
    {
        // Act
        var ct = TestContext.Current.CancellationToken;
        int exit = await _harness.RunUntilAsync(async () => await _harness.RegistryOnMainAsync(Central, ct) is not null, Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        (await _harness.RegistryOnMainAsync(Central, ct))!.Capabilities.Should().Contain(RegistryDocument.MemoryCapability);
    }

    // AC-5 (verb): zyggy decide in reply to a memory question refuses every kind but answer and refuse (exit 3) and a body with a
    // contact detail (exit 5), writing nothing.
    [Theory]
    [InlineData("escalate", "The owner decides.", 3)]
    [InlineData("answer", "Ask bob@example.com about it.", 5)]
    public async Task Decide_OnAMemoryQuestion_RefusesOtherKindsAndContactDetails_NothingWritten(string kind, string text, int expected)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId question = await SeedMemoryQuestionAsync(HomeLaptop, ct);
        int commits = await CommitCountAsync(ct);

        // Act
        (int exit, VerbConsole console) = await RunCliAsync(
            ["decide", "--reply-to", question.Value, "--kind", kind, "--basis", "reported", "--undo", "nothing to undo", text],
            _harness.NodeJsonPath,
            new Dictionary<string, string?>(),
            ct);

        // Assert
        new { Exit = exit, Commits = await CommitCountAsync(ct) }.Should().BeEquivalentTo(new { Exit = expected, Commits = commits }, console.Stderr);
    }

    // AC-28 (the Q4 bugfix, a precondition of this slice): an ordinary question from work-laptop that two runs leave undecided gets the
    // node-written escalate and is listed by zyggy work --waiting, but causes no owner mail.
    [Fact]
    public async Task Wake_OrdinaryWorkLaptopQuestionEscalated_ListedAsWaiting_NoOwnerMail()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        WriteCentralNodeJson([WorkLaptop], [Outbound]);
        await SeedRegistryAsync(WorkLaptop, namesOnly: true, ct);
        EnvelopeId question = await SeedOrdinaryQuestionAsync(WorkLaptop, ct);
        Script((_, _) => new Step([SupervisorScript.Call("Write", new JsonObject { ["file_path"] = "note.txt", ["content"] = "x" })]));
        var settled = new Stopwatch();

        // Act: run on for five seconds after the escalate, so a mail the owner view would send has gone out
        int exit = await _harness.RunUntilAsync(
            async () =>
            {
                if (!settled.IsRunning && (await DecisionsAsync(ct)).Any(d => d.Decision!.Kind == DecisionKind.Escalate))
                {
                    settled.Start();
                }

                return settled.Elapsed > TimeSpan.FromSeconds(5);
            },
            Limit,
            ct,
            Services);
        (int _, VerbConsole waiting) = await RunCliAsync(["work", "--waiting"], _harness.NodeJsonPath, new Dictionary<string, string?>(), ct);

        // Assert
        new { Exit = exit, Waiting = waiting.Stdout.Contains(question.Value, StringComparison.Ordinal), Mails = _notifier.ReceivedCalls().Count() }
            .Should().BeEquivalentTo(new { Exit = 0, Waiting = true, Mails = 0 }, waiting.Stderr + "\n" + Log());
    }

    private static string Read(string path) => SupervisorScript.Call("Read", new JsonObject { ["file_path"] = path });

    private static string Bash(string command) => SupervisorScript.Call("Bash", new JsonObject { ["command"] = command });

    private static string Decide(string id, string kind, string text) =>
        SupervisorScript.Zyggy("decide", "--reply-to", id, "--kind", kind, "--basis", "reported", "--undo", "nothing to undo", text);

    private string[] Listing(Laptop laptop) =>
        [.. new[] { laptop.NodeDir, Profile, Project }
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFileSystemEntries(d, "*", SearchOption.AllDirectories))
            .Order(StringComparer.Ordinal)];

    private async Task<Laptop> LaptopAsync(MachineName machine, CancellationToken ct)
    {
        string clone = await _harness.Bus.CloneAsync("checkout-" + machine.Value, ct);
        string nodeDir = _harness.Scratch.File("node-" + machine.Value);
        string nodeJson = NodeJson.Write(
            _harness.Scratch.File("config-" + machine.Value),
            Acme,
            machine,
            TestKeys.Acme1,
            busLocalPath: clone,
            remote: TestHost.Remote.HttpsUrl!.ToString(),
            secretsRoot: _harness.SecretsRoot,
            claudePath: FakeClaude.ExecutablePath,
            nodeDir: nodeDir);
        return new Laptop(nodeJson, nodeDir, Job: true);
    }

    /// <summary>Runs <c>zyggy recall</c> on the laptop, as a job run (or with no job and no session).</summary>
    private Task<(int Exit, VerbConsole Console)> RecallAsync(Laptop laptop, string[] args, CancellationToken ct)
    {
        var env = new Dictionary<string, string?>
        {
            ["CLAUDE_PROJECT_DIR"] = Project,
            ["USERPROFILE"] = Profile,
            ["HOME"] = Profile,
        };
        if (laptop.Job)
        {
            env["ZYGGY_HOOKS"] = "off";
            env["ZYGGY_JOB"] = _job.Value;
            env["ZYGGY_JOB_PROJECT"] = "calizr";
        }

        return RunCliAsync(["recall", .. args], laptop.NodeJson, env, ct);
    }

    private Task<(int Exit, VerbConsole Console)> RunCliAsync(string[] args, string nodeJson, Dictionary<string, string?> env, CancellationToken ct)
    {
        env["ZYGGY_NODE_JSON"] = nodeJson;
        env["ZYGGY_SECRET_PATTERNS"] = PickupMemory.PatternsPath;
        return ZyggyCliInProcess.RunAsync(
            args,
            env,
            s =>
            {
                s.Configure<GitHubBusOptions>(o =>
                {
                    o.HandlerFactory = () => _harness.Head;
                    o.GitEnvironment = _harness.Bus.GitEnvironment;
                    o.Jitter = () => 0;
                });
                s.AddSingleton<IProcessRunner>(_harness.Hooks);
                s.AddSingleton<TimeProvider>(_clock);
            },
            ct: ct).WaitAsync(TimeSpan.FromMinutes(3), ct);
    }

    /// <summary>Starts Central's host until its registry file lists <c>memory</c>, so a laptop's recall sees the capability.</summary>
    private async Task PublishCentralAsync(CancellationToken ct)
    {
        int exit = await _harness.RunUntilAsync(
            async () => await _harness.RegistryOnMainAsync(Central, ct) is { } registry && registry.Capabilities.Contains(RegistryDocument.MemoryCapability),
            Limit,
            ct,
            Services);
        exit.Should().Be(0, Log());
    }

    /// <summary>Runs Central's host while the laptop verb waits, moving the verb's fake clock by 20 seconds each real second.</summary>
    private async Task<(int Exit, VerbConsole Console)> WhileCentralRunsAsync(Task<(int Exit, VerbConsole Console)> recall, CancellationToken ct)
    {
        var tick = Stopwatch.StartNew();
        int exit = await _harness.RunUntilAsync(
            () =>
            {
                if (tick.Elapsed > TimeSpan.FromSeconds(1))
                {
                    _clock.Advance(TimeSpan.FromSeconds(20));
                    tick.Restart();
                }

                return Task.FromResult(recall.IsCompleted);
            },
            Limit,
            ct,
            Services);
        exit.Should().Be(0, Log());
        return await recall;
    }

    /// <summary>Moves the fake clock in 20-second steps while the verb waits, with a short real pause for its git calls.</summary>
    private async Task<(int Exit, VerbConsole Console)> DriveAsync(Task<(int Exit, VerbConsole Console)> running, CancellationToken ct)
    {
        for (int step = 0; step < 400 && !running.IsCompleted; step++)
        {
            await Task.WhenAny(running, Task.Delay(TimeSpan.FromMilliseconds(250), ct));
            if (!running.IsCompleted)
            {
                _clock.Advance(TimeSpan.FromSeconds(20));
            }
        }

        running.IsCompleted.Should().BeTrue("the verb returns once its wait ran out on the fake clock");
        return await running;
    }

    private void WriteCentralNodeJson(IReadOnlyList<MachineName> workMachines, IReadOnlyList<string> outbound)
    {
        string path = _harness.WriteNodeJson(machine: Central);
        JsonNode json = JsonNode.Parse(File.ReadAllText(path))!;
        json["supervision"] = new JsonObject
        {
            ["project"] = Desk,
            ["runsPerHour"] = 20,
            ["workMachines"] = new JsonArray([.. workMachines.Select(m => (JsonNode)m.Value)]),
            ["outboundPaths"] = new JsonArray([.. outbound.Select(p => (JsonNode)p)]),
        };
        File.WriteAllText(path, json.ToJsonString());
    }

    private async Task SeedRegistryAsync(MachineName machine, bool namesOnly, CancellationToken ct)
    {
        var project = new RegistryProject("calizr", namesOnly ? null : "/home/alice/dev/calizr", null, [], [], null);
        var registry = new RegistryDocument(Acme, machine, RegistryOs.Windows, DateTimeOffset.UtcNow.AddMinutes(-1), null, null, [project])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(Acme, machine), registry.Serialize(), "seed: " + machine.Value + " registry", ct);
    }

    private async Task SeedCentralRegistryAsync(IReadOnlyList<string> capabilities, CancellationToken ct)
    {
        var registry = new RegistryDocument(Acme, Central, RegistryOs.Linux, DateTimeOffset.UtcNow.AddMinutes(-1), null, null, []) { Capabilities = capabilities };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(Acme, Central), registry.Serialize(), "seed: central registry", ct);
    }

    private Task<EnvelopeId> SeedMemoryQuestionAsync(MachineName from, CancellationToken ct) =>
        SeedQuestionAsync(from, new QuestionFields("calizr", QuestionFields.MemoryDefault, [], Job: _job, Topic: QuestionFields.MemoryTopic), DateTimeOffset.UtcNow.AddMinutes(-1), ct);

    private Task<EnvelopeId> SeedOrdinaryQuestionAsync(MachineName from, CancellationToken ct) =>
        SeedQuestionAsync(from, new QuestionFields("calizr", "keep the name central", [], Job: _job), DateTimeOffset.UtcNow.AddMinutes(-1), ct);

    private async Task<EnvelopeId> SeedQuestionAsync(MachineName from, QuestionFields fields, DateTimeOffset created, CancellationToken ct)
    {
        EnvelopeId id = EnvelopeId.New(created);
        Model question = Model.CreateQuestion(new EnvelopeHeader(Acme, id, from, Central, created), fields, Encoding.UTF8.GetBytes("Which role name does the pool use?\n"));
        await SeedSignedAsync(BusPaths.Questions(Acme, from), question, ct);
        return id;
    }

    /// <summary>A home-laptop question with Central's answer already on the bus.</summary>
    private async Task<EnvelopeId> SeedAnsweredQuestionAsync(CancellationToken ct)
    {
        DateTimeOffset created = DateTimeOffset.UtcNow.AddMinutes(-3);
        EnvelopeId question = await SeedQuestionAsync(HomeLaptop, new QuestionFields("calizr", "keep going", [], Job: _job), created, ct);
        Model decision = Model.CreateDecision(
            new EnvelopeHeader(Acme, EnvelopeId.New(created.AddMinutes(1)), Central, HomeLaptop, created.AddMinutes(1), InReplyTo: question),
            new DecisionFields(DecisionKind.Answer, DecisionBasis.Reported, "nothing to undo"),
            "answered before\n"u8.ToArray());
        await SeedSignedAsync(BusPaths.Decisions(Acme, Central), decision, ct);
        return question;
    }

    private async Task SeedSignedAsync(string folder, Model envelope, CancellationToken ct)
    {
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(envelope, TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        await _harness.Bus.SeedRawFileAsync(
            BusPaths.EnvelopeFile(folder, envelope.Header.Id),
            EnvelopeWriter.Serialize(signed.Envelope!),
            "seed: " + envelope.Header.Id.Value,
            ct);
    }

    private async Task<int> CommitCountAsync(CancellationToken ct) =>
        int.Parse(await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["rev-list", "--count", "main"], ct), CultureInfo.InvariantCulture);

    private async Task<IReadOnlyList<string>> FilesOnMainAsync(string folder, CancellationToken ct)
    {
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", folder], ct);
        return [.. listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal))];
    }

    private async Task<string[]> JobFilesOnMainAsync(CancellationToken ct)
    {
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", "tenants/acme/nodes"], ct);
        return [.. listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => p.Contains("/jobs/", StringComparison.Ordinal) && p.EndsWith(".md", StringComparison.Ordinal))];
    }

    private async Task<Model> ParseOnMainAsync(string path, CancellationToken ct)
    {
        EnvelopeResult parsed = await new EnvelopeSigner(_harness.Store).ParseAndVerifyAsync(await _harness.Bus.ShowBytesAsync(path, ct), Acme, ct);
        parsed.IsAccepted.Should().BeTrue(parsed.Rejection?.ToString());
        return parsed.Envelope!;
    }

    private async Task<IReadOnlyList<Model>> DecisionsAsync(CancellationToken ct)
    {
        var decisions = new List<Model>();
        foreach (string path in await FilesOnMainAsync(BusPaths.Decisions(Acme, Central), ct))
        {
            decisions.Add(await ParseOnMainAsync(path, ct));
        }

        return decisions;
    }

    private string Log() => string.Join('\n', _harness.LogLines);

    private void Script(Func<int, string, Step> script) => _model.Script = script;

    private void Services(IServiceCollection services)
    {
        _model.Register(services);
        services.AddSingleton(_notifier);
    }

    /// <summary>A laptop's <c>node.json</c>, its node directory, and whether the verb runs as a job run.</summary>
    private sealed record Laptop(string NodeJson, string NodeDir, bool Job);
}
