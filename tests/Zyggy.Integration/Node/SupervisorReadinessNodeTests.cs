using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;
using Step = Zyggy.Integration.Infrastructure.SupervisorStepScript;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 63 slice 1 (AC-1, AC-2) through the production host as <c>central</c> on a Central-shaped tree (spec 55): the parent folder
/// holds the instance project and the service user's home folder. Without <c>supervision.project</c> the node starts no supervisor run,
/// says why once and names the waiting mandate report once, while the node-written escalate of a paused mandate is still written; the
/// owner's <c>zyggy settings</c> change then makes it ready without a restart, and the waiting report gets its run.
/// </summary>
public sealed class SupervisorReadinessNodeTests : IAsyncLifetime
{
    private const string Srv = "srv";

    private const string Instance = "instance";

    private const string Home = "home";

    private const string NotSet = "supervisor: no run starts, supervision.project is not set";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Central;

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(120);

    private static readonly TimeSpan CheckPeriod = TimeSpan.FromMilliseconds(250);

    private NodeHostHarness _harness = null!;

    private PickupMemory _memory = null!;

    private SupervisorScript _model = null!;

    private int _sequence;

    private DateTimeOffset? _quietSince;

    private string Parent => Path.Combine(_harness.ProjectsRoot, Srv);

    public async ValueTask InitializeAsync()
    {
        CancellationToken ct = CancellationToken.None;
        _harness = await NodeHostHarness.CreateAsync(ct);
        _model = new SupervisorScript(_harness);
        _memory = new PickupMemory();
        _harness.Environment = _memory.Env();
        await _harness.ProjectAsync(ct, name: Instance, group: Srv);

        // The service user's home: Claude Code's own .claude/ and a clone below it, both of which a scan would otherwise publish.
        Directory.CreateDirectory(Path.Combine(Parent, Home, ".claude"));
        Directory.CreateDirectory(Path.Combine(Parent, Home, "zyggy-core", ".claude"));

        // Central publishes no project and has no supervision.project: the state seen on 2026-11-28/29.
        _harness.WriteNodeJson(machine: Central, devRoots: []);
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

    // AC-1: no run; the cause once and the waiting report once over several passes; the paused mandate's escalate is still written.
    [Fact]
    public async Task NoSupervisionProject_ReportWaits_NoRun_CauseAndWaitsLoggedOnce_PauseStillEscalated()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId active = await SeedMandateAsync(ct);
        EnvelopeId report = await SeedReportAsync(active, ct);
        EnvelopeId paused = await SeedMandateAsync(ct, maxJobs: 10);
        await SeedReportAsync(paused, ct, ReportStatus.Failed);
        await SeedReportAsync(paused, ct, ReportStatus.Failed);
        EnvelopeId third = await SeedReportAsync(paused, ct, ReportStatus.Failed);
        _model.Script = (_, id) => new Step([Decide(id, active)]);

        // Act
        int exit = await _harness.RunUntilAsync(
            async () => (await DecisionsAsync(ct)).Count >= 1 && Count(Waits(report)) >= 1 && await QuietForAsync(TimeSpan.FromSeconds(8)),
            Limit,
            ct,
            Register);

        // Assert
        exit.Should().Be(0, Log());
        Model decision = (await DecisionsAsync(ct)).Should().ContainSingle(Log()).Subject;
        new
        {
            Runs = _model.Calls,
            Cause = Count(NotSet),
            Waits = Count(Waits(report)),
            decision.Decision!.Kind,
            decision.Header.InReplyTo,
        }.Should().BeEquivalentTo(new
        {
            Runs = 0,
            Cause = 1,
            Waits = 1,
            Kind = DecisionKind.Escalate,
            InReplyTo = (EnvelopeId?)third,
        }, Log());
    }

    // AC-2: the owner's zyggy settings change reaches the running node: ready once, and one run on the report that waited.
    [Fact]
    public async Task SettingsChanged_WhileWaiting_ReadyOnce_OneRunOnTheWaitingReport()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(ct);
        EnvelopeId report = await SeedReportAsync(mandate, ct);
        _model.Script = (_, id) => new Step([Decide(id, mandate)]);
        var stage = 0;

        // Act
        int exit = await _harness.RunUntilAsync(
            async () =>
            {
                if (stage == 0 && Count(Waits(report)) == 1 && await _harness.RegistryOnMainAsync(Central, ct) is not null)
                {
                    stage = 1;
                    await VerbAsync(ct, "add", "devRoots", Parent, "--exclude", Home);
                    await VerbAsync(ct, "set", "supervision.project", Instance);
                }

                return stage == 1 && Applied("supervision.project") && (await DecisionsAsync(ct)).Count == 1;
            },
            Limit,
            ct,
            Register);

        // Assert
        exit.Should().Be(0, Log());
        new
        {
            Ready = Count("supervisor: ready in " + Instance),
            Runs = _model.Runs.Select(r => r.Event).ToArray(),
            (await DecisionsAsync(ct)).Single().Header.InReplyTo,
        }.Should().BeEquivalentTo(new { Ready = 1, Runs = new[] { report.Value }, InReplyTo = (EnvelopeId?)report }, Log());
    }

    // AC-3 (cause 1): with supervision.enabled false Central's node registers no wake and says so once at start.
    [Fact]
    public async Task SupervisionDisabled_Start_OffLoggedOnce_NoRun()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        JsonNode json = JsonNode.Parse(await File.ReadAllTextAsync(_harness.NodeJsonPath, ct))!;
        json["supervision"] = new JsonObject { ["enabled"] = false };
        await File.WriteAllTextAsync(_harness.NodeJsonPath, json.ToJsonString(), ct);
        EnvelopeId mandate = await SeedMandateAsync(ct);
        await SeedReportAsync(mandate, ct);

        // Act
        int exit = await _harness.RunUntilAsync(
            async () => await _harness.RegistryOnMainAsync(Central, ct) is not null && await QuietForAsync(TimeSpan.FromSeconds(4)),
            Limit,
            ct,
            Register);

        // Assert
        exit.Should().Be(0, Log());
        new { Off = Count("supervisor: off, supervision.enabled is false"), Runs = _model.Calls }
            .Should().BeEquivalentTo(new { Off = 1, Runs = 0 }, Log());
    }

    private static string Waits(EnvelopeId report) => "supervisor: report " + report.Value + " waits, no run starts: supervision.project is not set";

    private static string Decide(string inReplyTo, EnvelopeId mandate) =>
        SupervisorScript.Zyggy("decide", "--reply-to", inReplyTo, "--kind", "accept", "--basis", "verified", "--mandate", mandate.Value, "--step", "slice 1", "--evidence", inReplyTo, "--undo", "nothing to undo", "Every criterion of the step is met.");

    private int Count(string text) => _harness.LogLines.Count(l => l.Contains(text, StringComparison.Ordinal));

    private bool Applied(string key) =>
        _harness.LogLines.Any(l => l.Contains("settings: applied ", StringComparison.Ordinal) && l.Contains(key, StringComparison.Ordinal));

    private string Log() => string.Join('\n', _harness.LogLines);

    /// <summary>True once <paramref name="time"/> has passed since the first call (the host has had several passes by then).</summary>
    private Task<bool> QuietForAsync(TimeSpan time)
    {
        _quietSince ??= DateTimeOffset.UtcNow;
        return Task.FromResult(DateTimeOffset.UtcNow - _quietSince > time);
    }

    private void Register(IServiceCollection services)
    {
        _model.Register(services);
        services.Configure<SettingsInUseOptions>(o => o.CheckPeriodOverride = CheckPeriod);
    }

    /// <summary>The real verb in process, attended (no <c>ZYGGY_HOOKS</c>), against the node's own <c>node.json</c>.</summary>
    private async Task VerbAsync(CancellationToken ct, params string[] args)
    {
        var (exit, console) = await ZyggyCliInProcess.RunAsync(["settings", .. args, "--config", _harness.NodeJsonPath], _memory.Env(), ct: ct);
        exit.Should().Be(0, console.Stderr);
    }

    private async Task<EnvelopeId> SeedMandateAsync(CancellationToken ct, int maxJobs = 5)
    {
        DateTimeOffset granted = DateTimeOffset.UtcNow.AddHours(-1).AddMilliseconds(++_sequence);
        EnvelopeId id = EnvelopeId.New(granted);
        var fields = new MandateFields(Instance, "Build the shop", ["Read", "Edit"], maxJobs, granted.AddDays(3), Spec: "_specs/12-shop.md", SpecCommit: "0123456789abcdef0123456789abcdef01234567");
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, id, Central, HomeLaptop, granted), fields);
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(mandate, TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), id), EnvelopeWriter.Serialize(signed.Envelope!), "acme mandate " + id.Value + " central→home-laptop", ct);
        return id;
    }

    /// <summary>A report of <c>home-laptop</c> to Central on a job under <paramref name="mandate"/>.</summary>
    private async Task<EnvelopeId> SeedReportAsync(EnvelopeId mandate, CancellationToken ct, ReportStatus status = ReportStatus.Done)
    {
        DateTimeOffset created = DateTimeOffset.UtcNow.AddMinutes(-5) + TimeSpan.FromMilliseconds(++_sequence);
        EnvelopeId job = EnvelopeId.New(created.AddMinutes(-2));
        SeededJob report = await _harness.Bus.SeedSignedReportAsync(
            HomeLaptop,
            Central,
            job,
            TestKeys.Acme1,
            _harness.Store,
            status == ReportStatus.Done ? "The step is built.\n" : "claude_error: exit 1\n",
            created: created,
            fields: new ReportFields(status, status == ReportStatus.Done ? null : "claude_error", NumTurns: 3, Model: "claude-test", Mandate: mandate, Step: "slice 1"),
            ct: ct);
        return report.Id;
    }

    private async Task<IReadOnlyList<Model>> DecisionsAsync(CancellationToken ct)
    {
        string folder = BusPaths.Decisions(Acme, Central);
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", folder], ct);
        var decisions = new List<Model>();
        foreach (string path in listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.EndsWith(".md", StringComparison.Ordinal) && string.Equals(p[..p.LastIndexOf('/')], folder, StringComparison.Ordinal)))
        {
            EnvelopeResult parsed = await new EnvelopeSigner(_harness.Store).ParseAndVerifyAsync(await _harness.Bus.ShowBytesAsync(path, ct), Acme, ct);
            parsed.IsAccepted.Should().BeTrue(parsed.Rejection?.ToString());
            decisions.Add(parsed.Envelope!);
        }

        return decisions;
    }
}
