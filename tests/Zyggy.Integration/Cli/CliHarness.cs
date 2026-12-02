using System.Globalization;
using System.Text;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Processes;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Cli;

/// <summary>
/// The bus and the two machines' <c>node.json</c> files for the in-process CLI verbs (plan 08 Step 3): a bare repository seeded for
/// <c>central</c> and <c>home-laptop</c> (<c>work-laptop</c> only on request, <see cref="AddWorkLaptopAsync"/>: <c>zyggy status</c> lists every machine under <c>nodes/</c>), <c>central</c> working in the sender clone and <c>home-laptop</c> in the node clone, a file secret
/// store with <c>acme/1</c> and the test PAT, every process recorded, the doorbell answered from the bare repository.
/// </summary>
internal sealed class CliHarness : IAsyncDisposable
{
    public static readonly TenantId Acme = TenantId.Parse("acme");

    public static readonly MachineName Central = MachineName.Parse("central");

    public static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    public static readonly MachineName WorkLaptop = MachineName.Parse("work-laptop");

    private StubHealthServer? _readyHealth;

    private CliHarness()
    {
        Bus = new BusRepoFixture(Acme);
        Scratch = new ScratchDirectory();
        Hooks = TestHost.Hooks();
    }

    public BusRepoFixture Bus { get; }

    public ScratchDirectory Scratch { get; }

    public HookedProcessRunner Hooks { get; }

    public InMemorySecretStore Store { get; private set; } = null!;

    public string SecretsRoot => Scratch.File("secrets");

    /// <summary>The golden secret-pattern file every run reads unless a test withholds it (spec 12).</summary>
    public static string PatternsPath => Path.Combine(Golden.Directory, "secret-patterns", "secret-patterns.txt");

    public string CentralNodeJson { get; private set; } = null!;

    public string HomeLaptopNodeJson { get; private set; } = null!;

    public static async Task<CliHarness> CreateAsync(CancellationToken ct, bool seedSecrets = true)
    {
        var harness = new CliHarness();
        await harness.Bus.InitializeAsync();
        await harness.Bus.SeedTenantAsync(Acme, [Central, HomeLaptop], ct);
        harness.Store = await TestHost.StoreAsync(Acme, ct);
        if (seedSecrets)
        {
            await using ServiceProvider services = new ServiceCollection().AddFileSecretStore(o => o.RootDirectory = harness.SecretsRoot).BuildServiceProvider();
            ISecretStore store = services.GetRequiredService<ISecretStore>();
            await store.SetAsync(Acme, TestKeys.Acme1.SecretName, TestKeys.Secret1, ct);
            await store.SetAsync(Acme, TestKeys.GitHubPat, Encoding.UTF8.GetBytes(TestKeys.TestPat), ct);
        }

        harness.CentralNodeJson = harness.WriteNodeJson(Central, harness.Bus.SenderDir, "central");
        harness.HomeLaptopNodeJson = harness.WriteNodeJson(HomeLaptop, harness.Bus.CloneDir, "home-laptop");
        return harness;
    }

    /// <summary>
    /// Opt-in third machine (plan 41 Step 5): clones the bare repository for <c>work-laptop</c> and writes its <c>node.json</c> — no
    /// <c>archive.oneDriveFolder</c>, <c>dlp.enabled: true</c>, optionally a lower <c>archive.itemMaxBytes</c> — and returns its path. Nothing
    /// is seeded under <c>nodes/work-laptop/</c>, so the tests that do not call this see the bus exactly as before.
    /// </summary>
    public async Task<string> AddWorkLaptopAsync(CancellationToken ct, long? archiveItemMaxBytes = null, string? oneDriveFolder = null)
    {
        string clone = await Bus.CloneAsync("work", ct);
        return NodeJson.Write(
            Scratch.File("config-work-laptop"),
            Acme,
            WorkLaptop,
            TestKeys.Acme1,
            busLocalPath: clone,
            remote: TestHost.Remote.HttpsUrl!.ToString(),
            secretsRoot: SecretsRoot,
            claudePath: FakeClaude.ExecutablePath,
            nodeDir: Scratch.File("node-work-laptop"),
            archiveItemMaxBytes: archiveItemMaxBytes,
            oneDriveFolder: oneDriveFolder,
            dlpEnabled: true);
    }

    /// <summary>The checkout <see cref="AddWorkLaptopAsync"/> cloned for <c>work-laptop</c>.</summary>
    public string WorkLaptopDir => Path.Combine(Bus.RootDir, "work");

    /// <summary>Writes a <c>node.json</c> for <paramref name="machine"/> over <paramref name="busLocalPath"/>; signs with <c>acme/1</c> unless <paramref name="omitSignWith"/>.</summary>
    public string WriteNodeJson(
        MachineName machine,
        string busLocalPath,
        string name,
        bool omitSignWith = false,
        string? secretsRoot = null,
        string? nodeDir = null,
        IReadOnlyList<string>? devRoots = null,
        string? discoveryJson = null,
        string? extraTopLevelJson = null) =>
        NodeJson.Write(
            Scratch.File("config-" + name),
            Acme,
            machine,
            omitSignWith ? null : TestKeys.Acme1,
            busLocalPath: busLocalPath,
            remote: TestHost.Remote.HttpsUrl!.ToString(),
            secretsRoot: secretsRoot ?? SecretsRoot,
            claudePath: FakeClaude.ExecutablePath,
            nodeDir: nodeDir ?? Scratch.File("node-" + name),
            devRoots: devRoots,
            discoveryJson: discoveryJson,
            extraTopLevelJson: extraTopLevelJson);

    /// <summary>
    /// Spec 63: a Central <c>node.json</c> on the Central-shaped tree of spec 55 — a parent folder holding the instance checkout
    /// (<c>instance/.claude</c>, found as project <c>instance</c>) and the service user's home (<c>home/.claude</c>, excluded) — with
    /// <paramref name="supervisionJson"/> as its <c>supervision</c> object (absent when <see langword="null"/>). Returns its path; its node
    /// folder is <see cref="NodeDirOf"/>(<paramref name="name"/>).
    /// </summary>
    public string WriteCentralShaped(string name, string? supervisionJson)
    {
        string parent = Directory.CreateDirectory(Scratch.File("srv-" + name)).FullName;
        Directory.CreateDirectory(Path.Combine(parent, "instance", ".claude"));
        Directory.CreateDirectory(Path.Combine(parent, "home", ".claude"));
        return NodeJson.Write(
            Scratch.File("config-" + name),
            Acme,
            Central,
            TestKeys.Acme1,
            busLocalPath: Bus.SenderDir,
            remote: TestHost.Remote.HttpsUrl!.ToString(),
            secretsRoot: SecretsRoot,
            claudePath: FakeClaude.ExecutablePath,
            nodeDir: NodeDirOf(name),
            devRoots: [parent],
            discoveryJson: "{ \"exclude\": [\"home\"] }",
            extraTopLevelJson: supervisionJson is null ? null : "\"supervision\": " + supervisionJson);
    }

    /// <summary>
    /// Spec 63: a loopback stand-in for the node's <c>/health</c> answering <c>claudeAuthOk</c> as given; set its URL with
    /// <see cref="HealthAt"/>. The caller disposes it.
    /// </summary>
    public static StubHealthServer StartHealth(bool? claudeAuthOk)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var health = new Zyggy.Core.Health.NodeHealth(
            Zyggy.Cli.Commands.BusHost.InformationalVersion(), "acme", "central", now, null, now, "0123456789ab", 0, 0, null, 4999, null, claudeAuthOk, null);
        return new StubHealthServer(Zyggy.Core.Health.NodeHealthJson.Serialize(health));
    }

    /// <summary>A loopback health URL on a port nothing listens on: the node does not answer.</summary>
    public static Uri ClosedHealthUrl()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return new Uri($"http://127.0.0.1:{port}/health");
    }

    /// <summary>The environment that points a verb's health read at <paramref name="url"/> (<c>ZYGGY_HEALTH_URL</c>).</summary>
    public static Dictionary<string, string?> HealthAt(Uri url) => new() { ["ZYGGY_HEALTH_URL"] = url.ToString() };

    /// <summary>
    /// Spec 63 slice 3: a Central <c>node.json</c> whose supervisor is ready — the Central-shaped tree with <c>supervision.project</c>
    /// <c>instance</c> — and the environment that points its health read at a stand-in answering ok, so <c>zyggy mandate grant</c> grants
    /// as before the readiness check. Same bus checkout as <see cref="CentralNodeJson"/>; its own node folder
    /// (<see cref="NodeDirOf"/>(<c>central-supervised</c>)).
    /// </summary>
    public (string NodeJson, Dictionary<string, string?> Environment) SupervisedCentral()
    {
        _readyHealth ??= StartHealth(claudeAuthOk: true);
        return (WriteCentralShaped("central-supervised", "{ \"project\": \"instance\" }"), HealthAt(_readyHealth.Url));
    }

    /// <summary>The test-side registrations on top of the production ones: the doorbell, the fixture's git configuration, no jitter, recorded processes.</summary>
    public void Configure(IServiceCollection services)
    {
        services.Configure<GitHubBusOptions>(o =>
        {
            o.HandlerFactory = () => new BareRepoHeadHandler(HeadShaOrNullAsync);
            o.GitEnvironment = Bus.GitEnvironment;
            o.Jitter = () => 0;
        });
        services.AddSingleton<IProcessRunner>(Hooks);
    }

    /// <summary>Runs a verb in process with <paramref name="nodeJson"/> as <c>ZYGGY_NODE_JSON</c>.</summary>
    public Task<(int Exit, VerbConsole Console)> RunAsync(
        string[] args,
        string nodeJson,
        string? stdin = null,
        IReadOnlyDictionary<string, string?>? extraEnvironment = null,
        Action<IServiceCollection>? more = null,
        bool withPatterns = true,
        CancellationToken ct = default)
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["ZYGGY_NODE_JSON"] = nodeJson };
        if (withPatterns)
        {
            environment["ZYGGY_SECRET_PATTERNS"] = PatternsPath;
        }

        foreach (var (name, value) in extraEnvironment ?? new Dictionary<string, string?>())
        {
            environment[name] = value;
        }

        return ZyggyCliInProcess.RunAsync(
            args,
            environment,
            s =>
            {
                Configure(s);
                more?.Invoke(s);
            },
            stdin,
            ct);
    }

    /// <summary>The <c>nodeDir</c> <see cref="WriteNodeJson"/> gave the machine named <paramref name="name"/>.</summary>
    public string NodeDirOf(string name) => Scratch.File("node-" + name);

    public Task<string> PorcelainAsync(string checkout, CancellationToken ct) => Bus.RunGitAsync(checkout, ["status", "--porcelain"], ct);

    public async Task<int> CommitCountOnMainAsync(CancellationToken ct) =>
        int.Parse(await Bus.RunGitAsync(Bus.BareDir, ["rev-list", "--count", "main"], ct), CultureInfo.InvariantCulture);

    public async Task<Zyggy.Core.Envelope.Envelope> ParseOnMainAsync(string relativePath, CancellationToken ct)
    {
        EnvelopeResult parsed = await new EnvelopeSigner(Store).ParseAndVerifyAsync(await Bus.ShowBytesAsync(relativePath, ct), Acme, ct);
        parsed.IsAccepted.Should().BeTrue(parsed.Rejection?.ToString());
        return parsed.Envelope!;
    }

    public async ValueTask DisposeAsync()
    {
        if (_readyHealth is not null)
        {
            await _readyHealth.DisposeAsync();
        }

        Scratch.Dispose();
        await Bus.DisposeAsync();
    }

    private async Task<string?> HeadShaOrNullAsync(CancellationToken ct)
    {
        try
        {
            return await Bus.HeadShaAsync(ct);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
