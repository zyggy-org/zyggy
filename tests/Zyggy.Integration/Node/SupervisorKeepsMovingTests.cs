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
/// Spec 63 slice 4 (AC-8, AC-10, AC-11) through the production host as <c>central</c> on a Central-shaped tree (spec 55) whose
/// supervisor is ready: <c>zyggy mandate show</c> lists each mandate's branches; a report wakes a run that reads the mandate, accepts
/// on the report and submits the next step with <c>--base</c> on the mandate's branch, through the real tool guard and the real
/// verbs; the next step's report wakes the next run with no verb called in between.
/// </summary>
public sealed class SupervisorKeepsMovingTests : IAsyncLifetime
{
    private const string Instance = "instance";

    private const string Home = "home";

    private const string Branch = "feature/shop-x";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Central;

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(120);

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

        // The service user's home: Claude Code's own .claude/ and a clone below it, excluded from the scan.
        string home = Path.Combine(_harness.ProjectsRoot, Home);
        Directory.CreateDirectory(Path.Combine(home, ".claude"));
        Directory.CreateDirectory(Path.Combine(home, "zyggy-core", ".claude"));

        // The owner steps done: the parent listed, the home excluded, supervision.project the instance project.
        string path = _harness.WriteNodeJson(machine: Central, devRoots: [_harness.ProjectsRoot], discoveryJson: "{ \"exclude\": [\"" + Home + "\"] }");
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

    // AC-8: the real verb on Central's bus lists each mandate's branches under it, in the mandate's order, or (none).
    [Fact]
    public async Task MandateShow_MandateWithTwoBranchesAndOneWithNone_BranchesLineUnderEach()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId two = await SeedMandateAsync([Branch, "feature/shop-y"], ct);
        EnvelopeId none = await SeedMandateAsync([], ct);
        var environment = new Dictionary<string, string?>(_memory.Env()) { ["ZYGGY_NODE_JSON"] = _harness.NodeJsonPath, ["ZYGGY_HEALTH_URL"] = "http://127.0.0.1:9/health" };

        // Act
        var (exit, console) = await ZyggyCliInProcess.RunAsync(["mandate", "show"], environment, s => _harness.Configure(s), ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        string[] lines = console.Stdout.Split('\n');
        new
        {
            Two = LineAfter(lines, two),
            None = LineAfter(lines, none),
        }.Should().BeEquivalentTo(new { Two = "  branches: feature/shop-x, feature/shop-y", None = "  branches: (none)" }, console.Stdout);
    }

    // AC-10: the run reads the mandate and submits the next step on the mandate's branch, --base after or before --mandate; the
    // guard allows every call and the job on main carries the base, the mandate and the step.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Wake_SubmitWithTheMandatesBranch_EitherOrder_AllowedAndTheJobCarriesTheBase(bool baseFirst)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync([Branch], ct);
        await SeedReportAsync(mandate, "slice 1", null, ct);
        _model.Script = (_, id) => new Step([ShowMandates(), Decide(id, mandate, "slice 1"), Submit(mandate, "slice 2", Branch, baseFirst)]);

        // Act
        int exit = await _harness.RunUntilAsync(async () => (await JobsAsync(ct)).Count == 1 && _model.Runs.Count == 1, Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        Model job = (await JobsAsync(ct)).Single();
        new { Tools = File.ReadAllLines(_model.ToolLog), job.Job!.Base, job.Job.Mandate, job.Job.Step }
            .Should().BeEquivalentTo(new { Tools = AllowedThrice, Base = Branch, Mandate = (EnvelopeId?)mandate, Step = "slice 2" }, Log());
    }

    // AC-10: a branch outside the mandate is refused by the mandate's own rule: the guard allowed the call, no job is written.
    [Fact]
    public async Task Wake_SubmitWithABranchOutsideTheMandate_GuardAllows_NoJobWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync([Branch], ct);
        await SeedReportAsync(mandate, "slice 1", null, ct);
        _model.Script = (_, id) => new Step([ShowMandates(), Decide(id, mandate, "slice 1"), Submit(mandate, "slice 2", "feature/other", baseFirst: false)]);

        // Act
        int exit = await _harness.RunUntilAsync(async () => (await DecisionsAsync(ct)).Count == 1 && _model.Runs.Count == 1, Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        new { Tools = File.ReadAllLines(_model.ToolLog), Jobs = (await JobsAsync(ct)).Count }
            .Should().BeEquivalentTo(new { Tools = AllowedThrice, Jobs = 0 }, Log());
    }

    // AC-11: two steps keep moving with no attended session: step 1's report wakes a run that accepts on it and submits step 2 on the
    // mandate's branch; step 2's report, written as the laptop writes it, wakes a second run; each report has exactly one decision.
    [Fact]
    public async Task Wake_TwoSteps_EachReportWakesItsRun_AcceptedAndMovedOn_NoVerbInBetween()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync([Branch], ct);
        EnvelopeId first = await SeedReportAsync(mandate, "slice 1", null, ct);
        _model.Script = (call, id) => call == 0
            ? new Step([ShowMandates(), Decide(id, mandate, "slice 1"), Submit(mandate, "slice 2", Branch, baseFirst: false)])
            : new Step([ShowMandates(), Decide(id, mandate, "slice 2")]);
        EnvelopeId? second = null;

        // Act: the only thing the test does in between is the laptop's part, the report of the job the run submitted
        int exit = await _harness.RunUntilAsync(
            async () =>
            {
                if (second is null && (await JobsAsync(ct)).SingleOrDefault() is { } job)
                {
                    second = await SeedReportAsync(mandate, "slice 2", job.Header.Id, ct);
                }

                return second is not null && (await DecisionsAsync(ct)).Count == 2 && _model.Runs.Count == 2;
            },
            Limit,
            ct,
            Services);

        // Assert
        exit.Should().Be(0, Log());
        IReadOnlyList<Model> decisions = await DecisionsAsync(ct);
        Model step2 = (await JobsAsync(ct)).Single();
        new
        {
            Runs = _model.Runs.Select(r => r.Event).ToArray(),
            Replies = decisions.Select(d => d.Header.InReplyTo!.Value).Order(StringComparer.Ordinal).ToArray(),
            Kinds = decisions.Select(d => d.Decision!.Kind).Distinct().ToArray(),
            Evidence = decisions.Single(d => d.Header.InReplyTo == first).Decision!.Evidence,
            step2.Job!.Base,
        }.Should().BeEquivalentTo(new
        {
            Runs = new[] { first.Value, second!.Value },
            Replies = new[] { first.Value, second.Value }.Order(StringComparer.Ordinal).ToArray(),
            Kinds = new[] { DecisionKind.Accept },
            Evidence = new[] { first.Value },
            Base = Branch,
        }, Log());
    }

    private static readonly string[] AllowedThrice = ["allowed Bash", "allowed Bash", "allowed Bash"];

    /// <summary>The line printed right after the mandate's own line.</summary>
    private static string? LineAfter(string[] lines, EnvelopeId mandate)
    {
        int index = Array.FindIndex(lines, l => l.StartsWith(mandate.Value, StringComparison.Ordinal));
        return index < 0 || index + 1 >= lines.Length ? null : lines[index + 1];
    }

    private static string ShowMandates() => SupervisorScript.Zyggy("mandate", "show");

    private static string Decide(string inReplyTo, EnvelopeId mandate, string step) =>
        SupervisorScript.Zyggy("decide", "--reply-to", inReplyTo, "--kind", "accept", "--basis", "verified", "--mandate", mandate.Value, "--step", step, "--evidence", inReplyTo, "--undo", "nothing to undo", "Every criterion of the step is met.");

    private static string Submit(EnvelopeId mandate, string step, string branch, bool baseFirst) => baseFirst
        ? SupervisorScript.Zyggy("submit", "--to", "home-laptop", "--base", branch, "--mandate", mandate.Value, "--kind", "build", "--step", step)
        : SupervisorScript.Zyggy("submit", "--to", "home-laptop", "--mandate", mandate.Value, "--kind", "build", "--step", step, "--base", branch);

    private string Log() => string.Join('\n', _harness.LogLines);

    private void Services(IServiceCollection services) => _model.Register(services);

    private async Task<EnvelopeId> SeedMandateAsync(IReadOnlyList<string> branches, CancellationToken ct)
    {
        DateTimeOffset granted = DateTimeOffset.UtcNow.AddHours(-1).AddMilliseconds(++_sequence);
        EnvelopeId id = EnvelopeId.New(granted);
        var fields = new MandateFields(
            Instance,
            "Build the shop",
            ["Read", "Edit"],
            5,
            granted.AddDays(3),
            Branches: branches,
            Spec: "_specs/12-shop.md",
            SpecCommit: "0123456789abcdef0123456789abcdef01234567");
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, id, Central, HomeLaptop, granted), fields);
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(mandate, TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), id), EnvelopeWriter.Serialize(signed.Envelope!), "acme mandate " + id.Value + " central→home-laptop", ct);
        return id;
    }

    /// <summary>A verify-done report of <c>home-laptop</c> to Central on the job of <paramref name="step"/> under <paramref name="mandate"/>.</summary>
    private async Task<EnvelopeId> SeedReportAsync(EnvelopeId mandate, string step, EnvelopeId? job, CancellationToken ct)
    {
        DateTimeOffset created = DateTimeOffset.UtcNow.AddMinutes(job is null ? -5 : 0) + TimeSpan.FromMilliseconds(++_sequence);
        SeededJob report = await _harness.Bus.SeedSignedReportAsync(
            HomeLaptop,
            Central,
            job ?? EnvelopeId.New(created.AddMinutes(-2)),
            TestKeys.Acme1,
            _harness.Store,
            "## REPORT\nsummary: every criterion of " + step + " is met.\n",
            created: created,
            fields: new ReportFields(ReportStatus.Done, null, NumTurns: 3, Model: "claude-test", Mandate: mandate, Step: step),
            ct: ct);
        return report.Id;
    }

    private Task<IReadOnlyList<Model>> DecisionsAsync(CancellationToken ct) => OnMainAsync(BusPaths.Decisions(Acme, Central), ct);

    private Task<IReadOnlyList<Model>> JobsAsync(CancellationToken ct) => OnMainAsync(BusPaths.Jobs(Acme, HomeLaptop), ct);

    // The folder as one commit of main holds it: main is resolved once, so a push of the node between the listing and the reads
    // cannot make a read miss (the verify report's `invalid object name 'main'` while the node pushed).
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

    // While the node's push updates the ref, main can be briefly unreadable on the bare repository: asked again, never failed on.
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
