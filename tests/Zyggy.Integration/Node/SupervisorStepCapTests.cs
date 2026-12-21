using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;
using Step = Zyggy.Integration.Infrastructure.SupervisorStepScript;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 70 slice 9 (AC-9) through the production host as <c>central</c> with a ready supervisor: a step whose counted jobs reached
/// <c>max_jobs_per_step</c>, every report decided and its newest decision a <c>correct</c>, is handed to the owner by one node-written
/// <c>escalate</c> with BR-9's text and the step's reports as evidence; no supervisor run starts for it, also after a restart. A step at
/// its cap whose verify report has no decision yet still gets its report run.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SupervisorStepCapTests : IAsyncLifetime
{
    private const string Instance = "instance";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Central;

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(120);

    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(10);

    private NodeHostHarness _harness = null!;

    private PickupMemory _memory = null!;

    private SupervisorScript _model = null!;

    private int _sequence;

    public async ValueTask InitializeAsync()
    {
        CancellationToken ct = CancellationToken.None;
        _harness = await NodeHostHarness.CreateAsync(ct);
        _model = new SupervisorScript(_harness);
        _memory = new PickupMemory();
        _harness.Environment = _memory.Env();
        await _harness.ProjectAsync(ct, name: Instance);
        string path = _harness.WriteNodeJson(machine: Central, devRoots: [_harness.ProjectsRoot]);
        JsonNode json = JsonNode.Parse(await File.ReadAllTextAsync(path, ct))!;
        json["supervision"] = new JsonObject { ["project"] = Instance, ["runsPerHour"] = 20 };
        await File.WriteAllTextAsync(path, json.ToJsonString(), ct);

        var registry = new RegistryDocument(Acme, HomeLaptop, RegistryOs.Windows, DateTimeOffset.UtcNow.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(Acme, HomeLaptop), registry.Serialize(), "seed: home-laptop registry", ct);
    }

    public async ValueTask DisposeAsync()
    {
        _memory.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-9: a step at its cap of 2 (build, verify), its newest decision a correct: one node escalate on the newest report with BR-9's
    // text, the step and the reports as evidence; no run starts, and a second host writes no second escalate.
    [Fact]
    public async Task Wake_StepAtItsCapNewestDecisionCorrect_NodeEscalatesOnce_NoRun_AlsoAfterARestart()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId build = await SeedReportAsync(mandate, "s1", "build", now.AddMinutes(-40), ct);
        await SeedDecisionAsync(build, mandate, DecisionKind.Next, now.AddMinutes(-35), ct);
        EnvelopeId verify = await SeedReportAsync(mandate, "s1", "verify", now.AddMinutes(-30), ct);
        await SeedDecisionAsync(verify, mandate, DecisionKind.Correct, now.AddMinutes(-20), ct);
        _model.Script = (_, _) => new Step([]);
        await _harness.RunUntilAsync(async () => (await DecisionsAsync(ct)).Any(d => d.Decision!.Kind == DecisionKind.Escalate), Limit, ct, Services);

        // Act
        await _harness.RunAsync(Quiet, ct, Services);

        // Assert
        Model[] escalates = [.. (await DecisionsAsync(ct)).Where(d => d.Decision!.Kind == DecisionKind.Escalate)];
        string expected = "step 's1' used its 2 job(s) (build 1, verify 1) and is not accepted. To finish it: zyggy mandate extend "
            + mandate.Value + " --step \"s1\" --jobs <1-4>. To stop: zyggy mandate revoke " + mandate.Value;
        new
        {
            Runs = _model.Runs.Count,
            Escalates = escalates.Length,
            Text = escalates[0].BodyText.Contains(expected, StringComparison.Ordinal),
            escalates[0].Header.InReplyTo,
            escalates[0].Decision!.Step,
            Evidence = escalates[0].Decision!.Evidence,
            By = escalates[0].Decision!.By,
        }.Should().BeEquivalentTo(
            new
            {
                Runs = 0,
                Escalates = 1,
                Text = true,
                InReplyTo = (EnvelopeId?)verify,
                Step = "s1",
                Evidence = new[] { build.Value, verify.Value },
                By = (DecisionAuthor?)DecisionAuthor.Node,
            },
            Log());
    }

    // AC-9: once the node escalated a step at its cap, the item (its newest report) is on the owner's waiting list.
    [Fact]
    public async Task WorkWaiting_AfterStepAtItsCapEscalate_ListsTheStepsReport()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId build = await SeedReportAsync(mandate, "s1", "build", now.AddMinutes(-40), ct);
        await SeedDecisionAsync(build, mandate, DecisionKind.Next, now.AddMinutes(-35), ct);
        EnvelopeId verify = await SeedReportAsync(mandate, "s1", "verify", now.AddMinutes(-30), ct);
        await SeedDecisionAsync(verify, mandate, DecisionKind.Correct, now.AddMinutes(-20), ct);
        _model.Script = (_, _) => new Step([]);
        await _harness.RunUntilAsync(async () => (await DecisionsAsync(ct)).Any(d => d.Decision!.Kind == DecisionKind.Escalate), Limit, ct, Services);

        // Act
        var (exit, console) = await WorkWaitingAsync(ct);

        // Assert
        new { Exit = exit, Listed = console.Stdout.Contains(verify.Value, StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 0, Listed = true }, console.Stdout + console.Stderr + Log());
    }

    // AC-9: a step at its cap whose verify report has no decision yet is not stuck: the report still gets its supervisor run.
    [Fact]
    public async Task Wake_StepAtItsCapVerifyUndecided_ReportRunStarts_NoNodeEscalate()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId build = await SeedReportAsync(mandate, "s1", "build", now.AddMinutes(-40), ct);
        await SeedDecisionAsync(build, mandate, DecisionKind.Next, now.AddMinutes(-35), ct);
        EnvelopeId verify = await SeedReportAsync(mandate, "s1", "verify", now.AddMinutes(-30), ct);
        _model.Script = (_, _) => new Step([]);

        // Act
        int exit = await _harness.RunUntilAsync(() => Task.FromResult(_model.Runs.Count >= 1), Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        new { Event = _model.Runs[0].Event, Escalates = (await DecisionsAsync(ct)).Count(d => d.Decision!.Kind == DecisionKind.Escalate && d.BodyText.Contains("used its", StringComparison.Ordinal)) }
            .Should().BeEquivalentTo(new { Event = verify.Value, Escalates = 0 }, Log());
    }

    private string Log() => string.Join('\n', _harness.LogLines);

    private void Services(IServiceCollection services) => _model.Register(services);

    private Task<(int Exit, VerbConsole Console)> WorkWaitingAsync(CancellationToken ct)
    {
        Dictionary<string, string?> environment = _memory.Env();
        environment["ZYGGY_NODE_JSON"] = _harness.NodeJsonPath;
        return ZyggyCliInProcess.RunAsync(
            ["work", "--waiting"],
            environment,
            s =>
            {
                s.Configure<GitHubBusOptions>(o =>
                {
                    o.HandlerFactory = () => _harness.Head;
                    o.GitEnvironment = _harness.Bus.GitEnvironment;
                    o.Jitter = () => 0;
                });
                s.AddSingleton<IProcessRunner>(_harness.Hooks);
            },
            ct: ct).WaitAsync(TimeSpan.FromMinutes(3), ct);
    }

    private async Task<EnvelopeId> SeedMandateAsync(CancellationToken ct)
    {
        DateTimeOffset granted = DateTimeOffset.UtcNow.AddHours(-1).AddMilliseconds(++_sequence);
        EnvelopeId id = EnvelopeId.New(granted);
        var fields = new MandateFields(
            Instance,
            "Build the shop",
            ["Read", "Edit"],
            10,
            granted.AddDays(3),
            Spec: "_specs/12-shop.md",
            SpecCommit: "0123456789abcdef0123456789abcdef01234567",
            MaxJobsPerStep: 2);
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, id, Central, HomeLaptop, granted), fields);
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), id), await SignedAsync(mandate, ct), "acme mandate " + id.Value + " central→home-laptop", ct);
        return id;
    }

    /// <summary>A done report of home-laptop to Central under <paramref name="mandate"/> on a job that has left the bus.</summary>
    private async Task<EnvelopeId> SeedReportAsync(EnvelopeId mandate, string step, string jobType, DateTimeOffset created, CancellationToken ct)
    {
        EnvelopeId job = EnvelopeId.New(created.AddMinutes(-2).AddMilliseconds(++_sequence));
        SeededJob report = await _harness.Bus.SeedSignedReportAsync(
            HomeLaptop,
            Central,
            job,
            TestKeys.Acme1,
            _harness.Store,
            "## REPORT\nsummary: " + step + ".\n",
            created: created.AddMilliseconds(++_sequence),
            fields: new ReportFields(ReportStatus.Done, null, NumTurns: 3, Model: "claude-test", Mandate: mandate, Step: step, JobType: jobType),
            ct: ct);
        return report.Id;
    }

    private async Task<EnvelopeId> SeedDecisionAsync(EnvelopeId inReplyTo, EnvelopeId mandate, DecisionKind kind, DateTimeOffset created, CancellationToken ct)
    {
        EnvelopeId id = EnvelopeId.New(created.AddMilliseconds(++_sequence));
        Model decision = Model.CreateDecision(
            new EnvelopeHeader(Acme, id, Central, HomeLaptop, created, EnvelopePriority.Normal, inReplyTo),
            new DecisionFields(kind, DecisionBasis.Reported, "nothing to undo", mandate, Instance) { By = DecisionAuthor.Session },
            "Decided.\n"u8.ToArray());
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Decisions(Acme, Central), id), await SignedAsync(decision, ct), "acme decision " + id.Value + " central→home-laptop", ct);
        return id;
    }

    private async Task<byte[]> SignedAsync(Model envelope, CancellationToken ct)
    {
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(envelope, TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        return EnvelopeWriter.Serialize(signed.Envelope!);
    }

    private async Task<IReadOnlyList<Model>> DecisionsAsync(CancellationToken ct)
    {
        string folder = BusPaths.Decisions(Acme, Central);
        string commit = await MainCommitAsync(ct);
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", commit, "--", folder], ct);
        var envelopes = new List<Model>();
        foreach (string path in listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.EndsWith(".md", StringComparison.Ordinal) && string.Equals(p[..p.LastIndexOf('/')], folder, StringComparison.Ordinal)))
        {
            byte[] bytes = await _harness.Bus.RunGitBytesAsync(_harness.Bus.BareDir, ["cat-file", "blob", commit + ":" + path], ct);
            EnvelopeResult parsed = await new EnvelopeSigner(_harness.Store).ParseAndVerifyAsync(bytes, Acme, ct);
            parsed.IsAccepted.Should().BeTrue(parsed.Rejection?.ToString());
            envelopes.Add(parsed.Envelope!);
        }

        return envelopes;
    }

    private async Task<string> MainCommitAsync(CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["rev-parse", "--verify", "main^{commit}"], ct);
            }
            catch (InvalidOperationException) when (attempt < 50)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
            }
        }
    }
}
