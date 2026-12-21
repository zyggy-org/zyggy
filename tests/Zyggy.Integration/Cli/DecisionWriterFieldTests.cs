using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;
using Zyggy.Integration.Node;

using Model = Zyggy.Core.Envelope.Envelope;
using Step = Zyggy.Integration.Infrastructure.SupervisorStepScript;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 70 slice 6 through the real <c>zyggy decide</c> and <c>zyggy decisions</c> verbs, real git and a bare bus: a decision says who
/// wrote it (<c>by</c>): <c>session</c> attended, <c>run</c> with <c>ZYGGY_HOOKS=off</c> or <c>ZYGGY_JOB</c> set; the list prints the
/// writer, and a decision without the field is read and printed without it.
/// </summary>
// AC-13: a decision says who wrote it.
public sealed class DecisionWriterFieldTests : IAsyncLifetime
{
    private CliHarness _harness = null!;

    private static string DecisionFolder => BusPaths.Decisions(CliHarness.Acme, CliHarness.Central);

    public async ValueTask InitializeAsync() => _harness = await CliHarness.CreateAsync(CancellationToken.None);

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-13
    [Theory]
    [InlineData(null, null, DecisionAuthor.Session)]
    [InlineData("ZYGGY_HOOKS", "off", DecisionAuthor.Run)]
    [InlineData("ZYGGY_JOB", "01MA7H00AAAAAAAAAAAAAAAAAA", DecisionAuthor.Run)]
    public async Task Decide_FromItsEnvironment_WritesTheWriter(string? variable, string? value, DecisionAuthor expected)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string report = await SeedReportAsync(ct);
        Dictionary<string, string?> environment = variable is null ? [] : new() { [variable] = value };

        // Act
        var (exit, console) = await _harness.RunAsync(["decide", "--reply-to", report, "--kind", "accept", "--basis", "verified", "--undo", "nothing to undo", "Decided."], _harness.CentralNodeJson, extraEnvironment: environment, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        (await NewestDecisionAsync(ct)).Decision!.By.Should().Be(expected);
    }

    // AC-13
    [Fact]
    public async Task Decisions_ListPrintsTheWriter()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string report = await SeedReportAsync(ct);
        (await _harness.RunAsync(["decide", "--reply-to", report, "--kind", "accept", "--basis", "verified", "--undo", "nothing to undo", "Decided."], _harness.CentralNodeJson, ct: ct)).Exit.Should().Be(0);

        // Act
        var (exit, console) = await _harness.RunAsync(["decisions"], _harness.CentralNodeJson, ct: ct);

        // Assert
        new { Exit = exit, Ends = console.Stdout.Split('\n')[0].EndsWith("  in reply to " + report + "  by session", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 0, Ends = true }, console.Stdout + console.Stderr);
    }

    // AC-13: a decision written before the field is read and printed without a writer.
    [Fact]
    public async Task Decisions_DecisionWithoutTheField_PrintedWithoutAWriter()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-4));
        Model decision = Model.CreateDecision(
            new EnvelopeHeader(CliHarness.Acme, id, CliHarness.Central, CliHarness.HomeLaptop, DateTimeOffset.UtcNow.AddMinutes(-4), EnvelopePriority.Normal, EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-9))),
            new DecisionFields(DecisionKind.Escalate, DecisionBasis.Verified, "nothing to undo"),
            "Escalated.\n"u8.ToArray());
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(decision, TestKeys.Acme1, ct);
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(DecisionFolder, id), EnvelopeWriter.Serialize(signed.Envelope!), "seed decision", ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["decisions"], _harness.CentralNodeJson, ct: ct);

        // Assert
        new { Exit = exit, Listed = console.Stdout.Contains(id.Value, StringComparison.Ordinal), Writer = console.Stdout.Contains("  by ", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 0, Listed = true, Writer = false }, console.Stdout + console.Stderr);
    }

    private async Task<string> SeedReportAsync(CancellationToken ct) =>
        (await _harness.Bus.SeedSignedReportAsync(
            CliHarness.HomeLaptop,
            CliHarness.Central,
            EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-10)),
            TestKeys.Acme1,
            _harness.Store,
            "done\n",
            created: DateTimeOffset.UtcNow.AddMinutes(-5),
            ct: ct)).Id.Value;

    private async Task<Model> NewestDecisionAsync(CancellationToken ct)
    {
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", DecisionFolder], ct);
        string path = listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal).Last();
        return await _harness.ParseOnMainAsync(path, ct);
    }
}

/// <summary>
/// Spec 70 slice 6 on Central's production Node host over a bare repository: the wake's own escalate carries <c>by: node</c>, and a
/// decision a scripted supervisor run writes through the real <c>zyggy decide</c> carries <c>by: run</c>, because the wake starts the
/// run with <c>ZYGGY_HOOKS=off</c>.
/// </summary>
// AC-13: a decision says who wrote it, on Central's Node host.
public sealed class DecisionWriterFieldTestsOnCentral : IAsyncLifetime
{
    private const string Project = "shop";

    private const string Desk = "central-desk";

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

    // AC-13: a decision the supervisor run writes carries by: run.
    [Fact]
    public async Task Wake_SupervisorRunDecides_ByRun()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        await SeedReportAsync(mandate, ct);
        _model.Script = (_, id) => new Step([SupervisorScript.Zyggy("decide", "--reply-to", id, "--kind", "accept", "--basis", "verified", "--mandate", mandate.Value, "--step", "slice 1", "--evidence", id, "--undo", "nothing to undo", "Every criterion of the step is met.")]);

        // Act
        int exit = await _harness.RunUntilAsync(async () => (await DecisionsAsync(ct)).Count == 1, Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        (await DecisionsAsync(ct)).Single().Decision!.By.Should().Be(DecisionAuthor.Run, Log());
    }

    // AC-13: the wake's own escalate carries by: node.
    [Fact]
    public async Task Wake_TwoRunsWithoutADecision_NodesEscalateByNode()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        await SeedReportAsync(mandate, ct);
        _model.Script = (_, _) => new Step([SupervisorScript.Call("Write", new JsonObject { ["file_path"] = "note.txt", ["content"] = "x" })]);

        // Act
        int exit = await _harness.RunUntilAsync(async () => (await DecisionsAsync(ct)).Count == 1, Limit, ct, Services);

        // Assert
        exit.Should().Be(0, Log());
        Model decision = (await DecisionsAsync(ct)).Single();
        new { decision.Decision!.Kind, decision.Decision.By }.Should().BeEquivalentTo(new { Kind = DecisionKind.Escalate, By = (DecisionAuthor?)DecisionAuthor.Node }, Log());
    }

    private string Log() => string.Join('\n', _harness.LogLines);

    private void Services(IServiceCollection services) => _model.Register(services);

    private async Task<EnvelopeId> SeedMandateAsync(CancellationToken ct)
    {
        DateTimeOffset granted = DateTimeOffset.UtcNow.AddHours(-1);
        EnvelopeId id = EnvelopeId.New(granted);
        var fields = new MandateFields(Project, "Build the shop", ["Read", "Edit"], 5, granted.AddDays(3), Spec: "_specs/12-shop.md", SpecCommit: "0123456789abcdef0123456789abcdef01234567");
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, id, Central, HomeLaptop, granted), fields);
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(mandate, TestKeys.Acme1, ct);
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

    private async Task<IReadOnlyList<Model>> DecisionsAsync(CancellationToken ct)
    {
        string folder = BusPaths.Decisions(Acme, Central);
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", folder], ct);
        var decisions = new List<Model>();
        foreach (string path in listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal) && string.Equals(p[..p.LastIndexOf('/')], folder, StringComparison.Ordinal)))
        {
            EnvelopeResult parsed = await new EnvelopeSigner(_harness.Store).ParseAndVerifyAsync(await _harness.Bus.ShowBytesAsync(path, ct), Acme, ct);
            decisions.Add(parsed.Envelope!);
        }

        return decisions;
    }
}
