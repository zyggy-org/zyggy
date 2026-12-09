using System.Text.Json.Nodes;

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
/// Spec 64 slice 3 (AC-8) through the production host as <c>central</c> over a bare repository: the woken supervisor run, with its fixed
/// prompt and tool list unchanged, runs the real <c>zyggy submit --mandate</c> without <c>--base</c> under a mandate that names one branch;
/// the job on the bus carries that branch as its <c>base</c>.
/// </summary>
public sealed class SupervisorDefaultBaseTests : IAsyncLifetime
{
    private const string Project = "shop";

    private const string Desk = "central-desk";

    private const string Branch = "feature/x";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Central;

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);

    private NodeHostHarness _harness = null!;

    private PickupMemory _memory = null!;

    private SupervisorScript _model = null!;

    public async ValueTask InitializeAsync()
    {
        CancellationToken ct = CancellationToken.None;
        _harness = await NodeHostHarness.CreateAsync(ct);
        _model = new SupervisorScript(_harness);
        _memory = new PickupMemory();
        _harness.Environment = _memory.Env();
        await _harness.ProjectAsync(ct, name: Desk);
        string path = _harness.WriteNodeJson(machine: Central);
        JsonNode json = JsonNode.Parse(File.ReadAllText(path))!;
        json["supervision"] = new JsonObject { ["project"] = Desk, ["runsPerHour"] = 20 };
        File.WriteAllText(path, json.ToJsonString());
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

    // AC-8: the woken run submits the next step without --base; the job carries the mandate's one branch.
    [Fact]
    public async Task Wake_SubmitWithoutBaseUnderAOneBranchMandate_JobCarriesTheBranch()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        await SeedReportAsync(mandate, ct);
        _model.Script = (_, _) => new Step([SupervisorScript.Zyggy("submit", "--to", "home-laptop", "--mandate", mandate.Value, "--kind", "build", "--step", "slice 2")]);

        // Act
        int exit = await _harness.RunUntilAsync(async () => (await JobsOnMainAsync(ct)).Count == 1, Limit, ct, _model.Register);

        // Assert
        exit.Should().Be(0, Log());
        Model job = await ParseAsync((await JobsOnMainAsync(ct)).Single(), ct);
        new { job.Job!.Mandate, job.Job.Step, job.Job.Base }
            .Should().BeEquivalentTo(new { Mandate = (EnvelopeId?)mandate, Step = "slice 2", Base = (string?)Branch }, Log());
    }

    private string Log() => string.Join('\n', _harness.LogLines);

    private async Task<EnvelopeId> SeedMandateAsync(CancellationToken ct)
    {
        DateTimeOffset granted = DateTimeOffset.UtcNow.AddHours(-1);
        EnvelopeId id = EnvelopeId.New(granted);
        var fields = new MandateFields(
            Project,
            "Build the shop",
            ["Read", "Edit"],
            5,
            granted.AddDays(3),
            Spec: "_specs/12-shop.md",
            SpecCommit: "0123456789abcdef0123456789abcdef01234567",
            Branches: [Branch]);
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, id, Central, HomeLaptop, granted), fields);
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(mandate, TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), id), EnvelopeWriter.Serialize(signed.Envelope!), "acme mandate " + id.Value + " central→home-laptop", ct);
        return id;
    }

    private async Task SeedReportAsync(EnvelopeId mandate, CancellationToken ct)
    {
        DateTimeOffset created = DateTimeOffset.UtcNow.AddMinutes(-5);
        await _harness.Bus.SeedSignedReportAsync(
            HomeLaptop,
            Central,
            EnvelopeId.New(created.AddMinutes(-2)),
            TestKeys.Acme1,
            _harness.Store,
            "The step is built.\n",
            created: created,
            fields: new ReportFields(ReportStatus.Done, null, NumTurns: 3, Model: "claude-test", Mandate: mandate, Step: "slice 1"),
            ct: ct);
    }

    private async Task<Model> ParseAsync(string path, CancellationToken ct)
    {
        EnvelopeResult parsed = await new EnvelopeSigner(_harness.Store).ParseAndVerifyAsync(await _harness.Bus.ShowBytesAsync(path, ct), Acme, ct);
        parsed.IsAccepted.Should().BeTrue(parsed.Rejection?.ToString());
        return parsed.Envelope!;
    }

    private async Task<IReadOnlyList<string>> JobsOnMainAsync(CancellationToken ct)
    {
        string folder = BusPaths.Jobs(Acme, HomeLaptop);
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", folder], ct);
        return [.. listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.EndsWith(".md", StringComparison.Ordinal) && string.Equals(p[..p.LastIndexOf('/')], folder, StringComparison.Ordinal))];
    }
}
