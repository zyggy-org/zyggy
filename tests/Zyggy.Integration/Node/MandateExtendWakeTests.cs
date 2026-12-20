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
/// Spec 70 slice 10 (AC-10) through the production host as <c>central</c> with a ready supervisor: a step that used its cap, whose
/// newest decision is the owner's extension (<c>next</c> with <c>step_jobs</c>) of more than 5 minutes ago, is no longer stuck: the
/// supervisor starts a run on that decision and the node writes no escalate.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MandateExtendWakeTests : IAsyncLifetime
{
    private const string Instance = "instance";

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

    // AC-10: after 5 minutes the supervisor starts on the owner's extension of a step that used its cap; no node escalate.
    [Fact]
    public async Task Wake_ExtensionSixMinutesOld_RunStartsOnTheExtension_NoNodeEscalate()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId build = await SeedReportAsync(mandate, "s1", "build", now.AddMinutes(-40), ct);
        await SeedDecisionAsync(build, mandate, DecisionKind.Next, now.AddMinutes(-35), null, ct);
        EnvelopeId verify = await SeedReportAsync(mandate, "s1", "verify", now.AddMinutes(-30), ct);
        await SeedDecisionAsync(verify, mandate, DecisionKind.Correct, now.AddMinutes(-20), null, ct);
        EnvelopeId extension = await SeedDecisionAsync(mandate, mandate, DecisionKind.Next, now.AddMinutes(-6), 2, ct);
        _model.Script = (_, _) => new Step([]);

        // Act
        int exit = await _harness.RunUntilAsync(() => Task.FromResult(_model.Runs.Count >= 1), Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        new { Event = _model.Runs[0].Event, Escalates = (await DecisionsAsync(ct)).Count(d => d.Decision!.Kind == DecisionKind.Escalate) }
            .Should().BeEquivalentTo(new { Event = extension.Value, Escalates = 0 }, Log());
    }

    private string Log() => string.Join('\n', _harness.LogLines);

    private void Services(IServiceCollection services) => _model.Register(services);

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

    private async Task<EnvelopeId> SeedDecisionAsync(EnvelopeId inReplyTo, EnvelopeId mandate, DecisionKind kind, DateTimeOffset created, int? stepJobs, CancellationToken ct)
    {
        EnvelopeId id = EnvelopeId.New(created.AddMilliseconds(++_sequence));
        Model decision = Model.CreateDecision(
            new EnvelopeHeader(Acme, id, Central, HomeLaptop, created, EnvelopePriority.Normal, inReplyTo),
            new DecisionFields(kind, DecisionBasis.Reported, "nothing to undo", mandate, Instance, stepJobs is null ? null : "s1") { By = DecisionAuthor.Session, StepJobs = stepJobs },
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
        string commit = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["rev-parse", "--verify", "main^{commit}"], ct);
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
}
