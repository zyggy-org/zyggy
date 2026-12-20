using System.Text;
using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;
using Step = Zyggy.Integration.Infrastructure.SupervisorStepScript;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 70 slice 7 (AC-6, AC-7) through the production host as <c>central</c> with a ready supervisor: a mandate whose newest decision
/// (an accept, correct, next or resume) is at least 5 minutes old and has no job after it wakes one supervisor run of kind
/// <c>decision</c>; the run's submit puts the next job on the bus; two run decisions without a job in between trip the node's bound.
/// The harness runs on the real clock, so a decision is seeded with a <c>created</c> in the past; the 5-minute edge itself is proven
/// by the unit tests of the idle rule with a fake clock.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SupervisorIdleTests : IAsyncLifetime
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

    // AC-6: an accept written by a session 10 minutes ago on a verify report, no job after it: one run of kind decision on that
    // decision; its submit puts the next step's build job on the bus and its reply settles the report.
    [Fact]
    public async Task Wake_SessionAcceptOlderThanFiveMinutes_OneDecisionRun_NextStepJobOnTheBus()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId report = await SeedReportAsync(mandate, "slice 1", DateTimeOffset.UtcNow.AddMinutes(-20), ct);
        EnvelopeId accept = await SeedDecisionAsync(report, mandate, DecisionKind.Accept, DecisionAuthor.Session, DateTimeOffset.UtcNow.AddMinutes(-10), ct);
        _model.Script = (_, id) => new Step([Submit(mandate, "slice 2"), Reply(id, mandate, "next")]);

        // Act
        int exit = await _harness.RunUntilAsync(async () => (await JobsAsync(ct)).Count == 1 && _model.Runs.Count == 1 && (await DecisionsAsync(ct)).Count == 2, Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        Model job = (await JobsAsync(ct)).Single();
        new
        {
            Runs = _model.Runs.Select(r => r.Event).ToArray(),
            Kind = _model.Runs[0].Request.Prompt.Contains("a decision from home-laptop", StringComparison.Ordinal),
            job.Job!.Step,
            job.Job.Mandate,
        }.Should().BeEquivalentTo(new { Runs = new[] { accept.Value }, Kind = true, Step = "slice 2", Mandate = (EnvelopeId?)mandate }, Log());
    }

    // AC-6: the run's job handles the decision: no second run starts on it, also after a node restart.
    [Fact]
    public async Task Wake_DecisionRunSubmitted_NoSecondRun_AlsoAfterARestart()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId report = await SeedReportAsync(mandate, "slice 1", DateTimeOffset.UtcNow.AddMinutes(-20), ct);
        await SeedDecisionAsync(report, mandate, DecisionKind.Accept, DecisionAuthor.Session, DateTimeOffset.UtcNow.AddMinutes(-10), ct);
        _model.Script = (_, _) => new Step([Submit(mandate, "slice 2")]);
        await _harness.RunUntilAsync(async () => (await JobsAsync(ct)).Count == 1 && _model.Runs.Count == 1, Limit, ct, Services);

        // Act: a second host on the same bus
        await _harness.RunAsync(Quiet, ct, Services);

        // Assert
        _model.Runs.Should().HaveCount(1, Log());
    }

    // AC-6: the same after the owner's resume of the mandate.
    [Fact]
    public async Task Wake_ResumeOlderThanFiveMinutes_OneDecisionRun()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId report = await SeedReportAsync(mandate, "slice 1", DateTimeOffset.UtcNow.AddMinutes(-20), ct);
        await SeedDecisionAsync(report, mandate, DecisionKind.Escalate, DecisionAuthor.Node, DateTimeOffset.UtcNow.AddMinutes(-15), ct);
        EnvelopeId resume = await SeedDecisionAsync(mandate, mandate, DecisionKind.Resume, DecisionAuthor.Session, DateTimeOffset.UtcNow.AddMinutes(-10), ct);
        _model.Script = (_, _) => new Step([Submit(mandate, "slice 1")]);

        // Act
        int exit = await _harness.RunUntilAsync(async () => (await JobsAsync(ct)).Count == 1 && _model.Runs.Count == 1, Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        _model.Runs.Select(r => r.Event).Should().Equal([resume.Value], Log());
    }

    // AC-6: a run that only writes `next` leaves the accept handled; the new `next` is not yet 5 minutes old, so no second run starts.
    [Fact]
    public async Task Wake_RunWritesNextAndSubmitsNothing_FirstDecisionHandled_NoRunOnTheFreshNext()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId report = await SeedReportAsync(mandate, "slice 1", DateTimeOffset.UtcNow.AddMinutes(-20), ct);
        await SeedDecisionAsync(report, mandate, DecisionKind.Accept, DecisionAuthor.Session, DateTimeOffset.UtcNow.AddMinutes(-10), ct);
        _model.Script = (_, id) => new Step([Reply(id, mandate, "next")]);
        await _harness.RunUntilAsync(async () => (await DecisionsAsync(ct)).Count == 2 && _model.Runs.Count == 1, Limit, ct, Services);

        // Act
        await _harness.RunAsync(Quiet, ct, Services);

        // Assert
        _model.Runs.Should().HaveCount(1, Log());
    }

    // AC-6: two runs that end without a decision: the node writes one escalate and no third run starts.
    [Fact]
    public async Task Wake_TwoRunsWithoutADecision_NodeEscalatesOnce_NoThirdRun()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId report = await SeedReportAsync(mandate, "slice 1", DateTimeOffset.UtcNow.AddMinutes(-20), ct);
        await SeedDecisionAsync(report, mandate, DecisionKind.Accept, DecisionAuthor.Session, DateTimeOffset.UtcNow.AddMinutes(-10), ct);
        _model.Script = (_, _) => new Step([]);

        // Act
        int exit = await _harness.RunUntilAsync(async () => (await DecisionsAsync(ct)).Any(d => d.Decision!.Kind == DecisionKind.Escalate), Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        IReadOnlyList<Model> escalates = [.. (await DecisionsAsync(ct)).Where(d => d.Decision!.Kind == DecisionKind.Escalate)];
        new { Runs = _model.Runs.Count, Escalates = escalates.Count, InReplyTo = escalates[0].Header.InReplyTo }
            .Should().BeEquivalentTo(new { Runs = 2, Escalates = 1, InReplyTo = (EnvelopeId?)report }, Log());
    }

    // AC-6: no run starts in each case the rule names.
    [Theory]
    [InlineData("fresh")]
    [InlineData("job-after")]
    [InlineData("open-job")]
    [InlineData("report-undecided")]
    [InlineData("escalate")]
    [InlineData("paused")]
    [InlineData("expired")]
    [InlineData("exhausted")]
    [InlineData("stopped")]
    public async Task Wake_CaseTheRuleExcludes_NoRun(string scenario)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        EnvelopeId mandate = await SeedMandateAsync(ct, expired: scenario == "expired", maxJobs: scenario == "exhausted" ? 1 : 5);
        EnvelopeId report = await SeedReportAsync(mandate, "slice 1", now.AddMinutes(-20), ct, failed: scenario == "paused");
        if (scenario == "paused")
        {
            await SeedReportAsync(mandate, "slice 1", now.AddMinutes(-19), ct, failed: true);
            await SeedReportAsync(mandate, "slice 1", now.AddMinutes(-18), ct, failed: true);
        }

        DecisionKind kind = scenario == "escalate" ? DecisionKind.Escalate : DecisionKind.Accept;
        EnvelopeId decision = await SeedDecisionAsync(report, mandate, kind, DecisionAuthor.Session, now.AddMinutes(scenario == "fresh" ? -1 : -10), ct);
        if (scenario == "job-after")
        {
            await SeedJobAsync(mandate, "slice 2", now.AddMinutes(-5), reported: true, ct);
        }

        if (scenario == "open-job")
        {
            await SeedJobAsync(mandate, "slice 2", now.AddMinutes(-15), reported: false, ct);
        }

        if (scenario == "report-undecided")
        {
            await SeedReportAsync(mandate, "slice 1", now.AddMinutes(-12), ct);
        }

        if (scenario == "stopped")
        {
            Directory.CreateDirectory(_harness.NodeDir);
            await File.WriteAllTextAsync(Path.Combine(_harness.NodeDir, Zyggy.Core.Supervision.SupervisionSwitch.FileName), string.Empty, ct);
        }

        _model.Script = (_, _) => new Step([]);

        // Act
        await _harness.RunAsync(Quiet, ct, Services);

        // Assert: no run on the decision (an undecided report still wakes its own report run, as before this spec)
        new { DecisionRuns = _model.Runs.Count(r => r.Event == decision.Value), Kinds = _model.Runs.Count(r => r.Request.Prompt.Contains("a decision from", StringComparison.Ordinal)) }
            .Should().BeEquivalentTo(new { DecisionRuns = 0, Kinds = 0 }, Log());
    }

    // AC-7: two newest decisions by a run (next, then next) without a job after the older: the node writes one escalate with the bound's
    // text, no run starts, and the item waits for the owner; a second host writes no second escalate.
    [Fact]
    public async Task Wake_TwoRunNextsWithoutAJob_NodeEscalatesOnce_NoRun_AlsoAfterARestart()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId report = await SeedReportAsync(mandate, "slice 1", now.AddMinutes(-30), ct);
        await SeedDecisionAsync(report, mandate, DecisionKind.Next, DecisionAuthor.Run, now.AddMinutes(-20), ct);
        await SeedDecisionAsync(report, mandate, DecisionKind.Next, DecisionAuthor.Run, now.AddMinutes(-10), ct);
        _model.Script = (_, _) => new Step([]);
        await _harness.RunUntilAsync(async () => (await DecisionsAsync(ct)).Any(d => d.Decision!.Kind == DecisionKind.Escalate), Limit, ct, Services);

        // Act
        await _harness.RunAsync(Quiet, ct, Services);

        // Assert
        Model[] decisions = [.. await DecisionsAsync(ct)];
        Model[] escalates = [.. decisions.Where(d => d.Decision!.Kind == DecisionKind.Escalate)];
        // The waiting list (OwnerView) lists an item whose newest decision is an escalate: the report's newest decision is that escalate.
        DecisionKind newestOnReport = decisions.Where(d => d.Header.InReplyTo == report).OrderByDescending(d => d.Header.Id.Value, StringComparer.Ordinal).First().Decision!.Kind;
        new { Runs = _model.Runs.Count, Escalates = escalates.Length, Text = escalates[0].BodyText.Contains("the supervisor decided twice without starting a job", StringComparison.Ordinal), escalates[0].Header.InReplyTo, Waiting = newestOnReport }
            .Should().BeEquivalentTo(new { Runs = 0, Escalates = 1, Text = true, InReplyTo = (EnvelopeId?)report, Waiting = DecisionKind.Escalate }, Log());
    }

    // AC-7: not tripped: a session's decision after one run decision; two run decisions with a job between them; two without a writer.
    [Theory]
    [InlineData("session-after-run")]
    [InlineData("job-between")]
    [InlineData("no-writer")]
    public async Task Wake_BoundNotTripped_OneDecisionRun(string scenario)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId report = await SeedReportAsync(mandate, "slice 1", now.AddMinutes(-40), ct);
        DecisionAuthor? first = scenario == "no-writer" ? null : DecisionAuthor.Run;
        DecisionAuthor? second = scenario switch { "session-after-run" => DecisionAuthor.Session, "no-writer" => null, _ => DecisionAuthor.Run };
        await SeedDecisionAsync(report, mandate, DecisionKind.Next, first, now.AddMinutes(-30), ct);
        if (scenario == "job-between")
        {
            report = await SeedReportFromJobAsync(mandate, "slice 1", EnvelopeId.New(now.AddMinutes(-25)), now.AddMinutes(-20), ct);
        }

        EnvelopeId newest = await SeedDecisionAsync(report, mandate, DecisionKind.Next, second, now.AddMinutes(-10), ct);
        _model.Script = (_, _) => new Step([Submit(mandate, "slice 2")]);

        // Act
        int exit = await _harness.RunUntilAsync(async () => (await JobsAsync(ct)).Count == 1 && _model.Runs.Count == 1, Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        new { Runs = _model.Runs.Select(r => r.Event).ToArray(), Escalates = (await DecisionsAsync(ct)).Count(d => d.Decision!.Kind == DecisionKind.Escalate) }
            .Should().BeEquivalentTo(new { Runs = new[] { newest.Value }, Escalates = 0 }, Log());
    }

    private static string Submit(EnvelopeId mandate, string step) =>
        SupervisorScript.Zyggy("submit", "--to", "home-laptop", "--mandate", mandate.Value, "--kind", "build", "--step", step);

    private static string Reply(string inReplyTo, EnvelopeId mandate, string kind) =>
        SupervisorScript.Zyggy("decide", "--reply-to", inReplyTo, "--kind", kind, "--basis", "reported", "--mandate", mandate.Value, "--undo", "nothing to undo", "The next step was started.");

    private string Log() => string.Join('\n', _harness.LogLines);

    private void Services(IServiceCollection services) => _model.Register(services);

    private async Task<EnvelopeId> SeedMandateAsync(CancellationToken ct, bool expired = false, int maxJobs = 5)
    {
        DateTimeOffset granted = DateTimeOffset.UtcNow.AddHours(-1).AddMilliseconds(++_sequence);
        EnvelopeId id = EnvelopeId.New(granted);
        var fields = new MandateFields(
            Instance,
            "Build the shop",
            ["Read", "Edit"],
            maxJobs,
            expired ? granted.AddMinutes(30) : granted.AddDays(3),
            Spec: "_specs/12-shop.md",
            SpecCommit: "0123456789abcdef0123456789abcdef01234567");
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, id, Central, HomeLaptop, granted), fields);
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), id), await SignedAsync(mandate, ct), "acme mandate " + id.Value + " central→home-laptop", ct);
        return id;
    }

    /// <summary>A report of home-laptop to Central under <paramref name="mandate"/> on a job that has left the bus.</summary>
    private Task<EnvelopeId> SeedReportAsync(EnvelopeId mandate, string step, DateTimeOffset created, CancellationToken ct, bool failed = false) =>
        SeedReportFromJobAsync(mandate, step, EnvelopeId.New(created.AddMinutes(-2).AddMilliseconds(++_sequence)), created, ct, failed);

    private async Task<EnvelopeId> SeedReportFromJobAsync(EnvelopeId mandate, string step, EnvelopeId job, DateTimeOffset created, CancellationToken ct, bool failed = false)
    {
        SeededJob report = await _harness.Bus.SeedSignedReportAsync(
            HomeLaptop,
            Central,
            job,
            TestKeys.Acme1,
            _harness.Store,
            "## REPORT\nsummary: " + step + ".\n",
            created: created.AddMilliseconds(++_sequence),
            fields: new ReportFields(failed ? ReportStatus.Failed : ReportStatus.Done, failed ? "timeout" : null, NumTurns: 3, Model: "claude-test", Mandate: mandate, Step: step, JobType: "verify"),
            ct: ct);
        return report.Id;
    }

    /// <summary>A build job of Central under <paramref name="mandate"/>: in home-laptop's <c>jobs/</c> (open), or only its id (reported later by the caller).</summary>
    private async Task<EnvelopeId> SeedJobAsync(EnvelopeId mandate, string step, DateTimeOffset created, bool reported, CancellationToken ct)
    {
        EnvelopeId id = EnvelopeId.New(created.AddMilliseconds(++_sequence));
        if (reported)
        {
            await SeedReportFromJobAsync(mandate, step, id, created.AddMinutes(1), ct);
            return id;
        }

        Model job = Model.CreateJob(
            new EnvelopeHeader(Acme, id, Central, HomeLaptop, created),
            new JobFields(Instance, Mandate: mandate, Step: step, JobType: "build"),
            Encoding.UTF8.GetBytes("Build.\n"));
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Jobs(Acme, HomeLaptop), id), await SignedAsync(job, ct), "acme job " + id.Value + " central→home-laptop", ct);
        return id;
    }

    private async Task<EnvelopeId> SeedDecisionAsync(EnvelopeId inReplyTo, EnvelopeId mandate, DecisionKind kind, DecisionAuthor? by, DateTimeOffset created, CancellationToken ct)
    {
        EnvelopeId id = EnvelopeId.New(created.AddMilliseconds(++_sequence));
        Model decision = Model.CreateDecision(
            new EnvelopeHeader(Acme, id, Central, HomeLaptop, created, EnvelopePriority.Normal, inReplyTo),
            new DecisionFields(kind, DecisionBasis.Reported, "nothing to undo", mandate, Instance) { By = by },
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

    private Task<IReadOnlyList<Model>> DecisionsAsync(CancellationToken ct) => OnMainAsync(BusPaths.Decisions(Acme, Central), ct);

    private Task<IReadOnlyList<Model>> JobsAsync(CancellationToken ct) => OnMainAsync(BusPaths.Jobs(Acme, HomeLaptop), ct);

    private async Task<IReadOnlyList<Model>> OnMainAsync(string folder, CancellationToken ct)
    {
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
