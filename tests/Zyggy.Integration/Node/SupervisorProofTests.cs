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
/// Spec 70 slice 3 (AC-3) through the production host as <c>central</c>: the verify body holds BR-3's sentences, the supervisor's
/// prompt holds BR-2's order, the continue-after-timeout rule and BR-3's two rules, and on a verify report that says
/// <c>evidence differs:</c> a run scripted to accept writes an accept the binary takes, with the verify report as evidence, while
/// <c>zyggy report</c> of that verify prints the line unchanged. These are rules of text: the test proves they are sent.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SupervisorProofTests : IAsyncLifetime
{
    private const string Instance = "instance";

    private const string Spec = "_specs/12-shop.md";

    private const string SpecCommit = "0123456789abcdef0123456789abcdef01234567";

    private const string Differs = "evidence differs: recorded mutation 91%, my run 89%";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Central;

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(120);

    private NodeHostHarness _harness = null!;

    private PickupMemory _memory = null!;

    private SupervisorScript _model = null!;

    private EnvelopeId _verifyJob = null!;

    public async ValueTask InitializeAsync()
    {
        CancellationToken ct = CancellationToken.None;
        _harness = await NodeHostHarness.CreateAsync(ct);
        _model = new SupervisorScript(_harness);
        _memory = new PickupMemory();
        _harness.Environment = _memory.Env();
        await _harness.ProjectAsync(ct, name: Instance);

        string home = Path.Combine(_harness.ProjectsRoot, "home");
        Directory.CreateDirectory(Path.Combine(home, ".claude"));
        string path = _harness.WriteNodeJson(machine: Central, devRoots: [_harness.ProjectsRoot], discoveryJson: "{ \"exclude\": [\"home\"] }");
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

    // AC-3: the verify body says to rerun the recorded proof, judge by its own run and write `evidence differs:` on a difference.
    [Fact]
    public void VerifyTemplate_HoldsTheOwnRunAndEvidenceDiffersSentences()
    {
        // Act
        string body = MandateJobTemplates.Render(MandateJobKind.Verify, Spec, SpecCommit, "s1", null);

        // Assert
        new
        {
            Rerun = body.Contains("Rerun the project's proof with the command and at the commit the step's evidence records", StringComparison.Ordinal),
            OwnRun = body.Contains("Judge every criterion by your own run.", StringComparison.Ordinal),
            Differs = body.Contains("When your result differs from the recorded evidence, write one line `evidence differs:` with both results, and still judge by your own run.", StringComparison.Ordinal),
            NoFile = body.Contains("Change no file", StringComparison.Ordinal),
        }.Should().BeEquivalentTo(new { Rerun = true, OwnRun = true, Differs = true, NoFile = true }, body);
    }

    // AC-3: a verify report saying `evidence differs:` wakes a run whose prompt holds the rules; its scripted accept is taken with
    // the verify report as evidence and the difference quoted; `zyggy report` prints the line unchanged.
    [Fact]
    public async Task Wake_VerifyReportWithEvidenceDiffers_PromptHoldsTheRules_AcceptTakenAndReportPrintsTheLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId verify = await SeedVerifyReportAsync(mandate, ct);
        _model.Script = (_, id) => new Step([SupervisorScript.Zyggy(
            "decide", "--reply-to", id, "--kind", "accept", "--basis", "verified", "--mandate", mandate.Value, "--step", "s1", "--evidence", id,
            "--undo", "nothing to undo", "Every criterion met in the verify's own run; " + Differs)]);

        // Act
        int exit = await _harness.RunUntilAsync(async () => (await DecisionsAsync(ct)).Count == 1 && _model.Runs.Count == 1, Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        Model decision = (await DecisionsAsync(ct)).Single();
        string prompt = _model.Runs.Single().Request.Prompt;
        var environment = new Dictionary<string, string?>(_memory.Env()) { ["ZYGGY_NODE_JSON"] = _harness.NodeJsonPath, ["ZYGGY_HEALTH_URL"] = "http://127.0.0.1:9/health" };
        var (reportExit, console) = await ZyggyCliInProcess.RunAsync(["report", _verifyJob.Value], environment, s => _harness.Configure(s), ct: ct);
        new
        {
            decision.Decision!.Kind,
            decision.Decision.Evidence,
            Quoted = decision.BodyText.Contains(Differs, StringComparison.Ordinal),
            Order = prompt.Contains("The order of a step's jobs is build, then prove, then verify; after a `correct`, prove and verify again.", StringComparison.Ordinal),
            Continue = prompt.Contains("After a `timeout` report of a build, correct or prove job, submit the same kind once more with `--continue <that job>`; a second timeout in a row is escalated.", StringComparison.Ordinal),
            AcceptDiffers = prompt.Contains("Accept a verify report whose own run shows every criterion met, also when it says `evidence differs`, and quote the difference in the accept's text.", StringComparison.Ordinal),
            CorrectOnlyNotMet = prompt.Contains("Send a `correct` job only for a criterion the verify's own run shows not met; the evidence file stays as the builder wrote it.", StringComparison.Ordinal),
            ReportExit = reportExit,
            Printed = console.Stdout.Split('\n').Any(l => l.TrimEnd('\r') == Differs),
        }.Should().BeEquivalentTo(new
        {
            Kind = DecisionKind.Accept,
            Evidence = new[] { verify.Value },
            Quoted = true,
            Order = true,
            Continue = true,
            AcceptDiffers = true,
            CorrectOnlyNotMet = true,
            ReportExit = 0,
            Printed = true,
        }, prompt + "\n---\n" + console.Stdout + console.Stderr + "\n---\n" + Log());
    }

    private string Log() => string.Join('\n', _harness.LogLines);

    private void Services(IServiceCollection services) => _model.Register(services);

    private async Task<EnvelopeId> SeedMandateAsync(CancellationToken ct)
    {
        DateTimeOffset granted = DateTimeOffset.UtcNow.AddHours(-1);
        EnvelopeId id = EnvelopeId.New(granted);
        var fields = new MandateFields(Instance, "Build the shop", ["Read", "Edit"], 5, granted.AddDays(3), Branches: [], Spec: Spec, SpecCommit: SpecCommit);
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, id, Central, HomeLaptop, granted), fields);
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(mandate, TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), id), EnvelopeWriter.Serialize(signed.Envelope!), "acme mandate " + id.Value + " central→home-laptop", ct);
        return id;
    }

    /// <summary>A verify-done report of <c>home-laptop</c> on step s1 whose body holds an <c>evidence differs:</c> line.</summary>
    private async Task<EnvelopeId> SeedVerifyReportAsync(EnvelopeId mandate, CancellationToken ct)
    {
        DateTimeOffset created = DateTimeOffset.UtcNow.AddMinutes(-5);
        _verifyJob = EnvelopeId.New(created.AddMinutes(-2));
        SeededJob report = await _harness.Bus.SeedSignedReportAsync(
            HomeLaptop,
            Central,
            _verifyJob,
            TestKeys.Acme1,
            _harness.Store,
            "## REPORT\nsummary: every criterion of s1 is met in my own run.\n" + Differs + "\n",
            created: created,
            fields: new ReportFields(ReportStatus.Done, null, NumTurns: 3, Model: "claude-test", Mandate: mandate, Step: "s1", JobType: "verify"),
            ct: ct);
        return report.Id;
    }

    private async Task<IReadOnlyList<Model>> DecisionsAsync(CancellationToken ct)
    {
        string commit = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["rev-parse", "--verify", "main^{commit}"], ct);
        string folder = BusPaths.Decisions(Acme, Central);
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", commit, "--", folder], ct);
        var envelopes = new List<Model>();
        foreach (string path in listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal)))
        {
            byte[] bytes = await _harness.Bus.RunGitBytesAsync(_harness.Bus.BareDir, ["cat-file", "blob", commit + ":" + path], ct);
            EnvelopeResult parsed = await new EnvelopeSigner(_harness.Store).ParseAndVerifyAsync(bytes, Acme, ct);
            parsed.IsAccepted.Should().BeTrue(parsed.Rejection?.ToString());
            envelopes.Add(parsed.Envelope!);
        }

        return envelopes;
    }
}
