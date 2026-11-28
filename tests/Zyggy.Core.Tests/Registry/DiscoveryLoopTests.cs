using System.Text;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Health;
using Zyggy.Core.Policy;
using Zyggy.Core.Registry;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Registry;

/// <summary>Spec 14 AC-16, AC-30 (loop half): the node's discovery cycle through substitutes.</summary>
public sealed class DiscoveryLoopTests : IDisposable
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly BusRemote Remote = new("acme-org", "acme-bus", "main", new Uri("https://example.invalid/acme-org/acme-bus.git"), null);

    private readonly ScanTree _tree = new();
    private readonly TempCheckout _checkout = new(Acme, HomeLaptop);
    private readonly RecordingProcessRunner _busProcesses = new();
    private readonly IBusProvider _provider = Substitute.For<IBusProvider>();
    private readonly IPolicySource _policy = Substitute.For<IPolicySource>();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 7, 9, 0, 0, TimeSpan.Zero));
    private readonly RecordingLogger<DiscoveryLoop> _log = new();
    private readonly DiscoveryOptions _options = new();
    private readonly RegistrySnapshot _snapshot = new();
    private readonly string _root;
    private int _scans;

    public DiscoveryLoopTests()
    {
        _root = _tree.Root("src");
        _tree.Project(_root, "calizr", git: false);
        _provider.Remote.Returns(Remote);
        _provider.PullAsync(Arg.Any<CancellationToken>()).Returns(new BusSyncResult(true, string.Empty));
        _provider.PushAsync(Arg.Any<CancellationToken>()).Returns(new PushSucceeded());
        _policy.GetAsync(Arg.Any<CancellationToken>()).Returns(_ => NodePolicy.Default with { DevRoots = Roots });
    }

    private IReadOnlyList<string> Roots { get; set; } = [];

    public void Dispose()
    {
        _checkout.Dispose();
        _tree.Dispose();
    }

    private int Commits => _busProcesses.CallsOf("commit").Count();

    private DiscoveryLoop Loop(Func<string, IEnumerable<DirectoryInfo>>? listChildren = null)
    {
        Roots = [_root];
        var scanner = new DiscoveryScanner(
            new GitClient(new RecordingProcessRunner(), new GitClientOptions(), _clock),
            DiscoveryScannerTests.Patterns,
            _options,
            _clock,
            new RecordingLogger<DiscoveryScanner>(),
            root =>
            {
                Interlocked.Increment(ref _scans);
                return listChildren is null ? new DirectoryInfo(root).EnumerateDirectories() : listChildren(root);
            });
        var bus = new BusRepository(new GitClient(_busProcesses, new GitClientOptions(), _clock), _provider, new BusIdentity(Acme, HomeLaptop), _checkout.Root,
            new EnvelopeSigner(new InMemorySecretStore()), _clock, () => 0, new RecordingLogger<BusRepository>());
        var publisher = new RegistryPublisher(bus, Options.Create(_options), _clock, new RecordingLogger<RegistryPublisher>());
        var configuration = new NodeConfiguration(Acme, HomeLaptop, TestKeys.Acme1,
            new BusSettings("acme-org", "acme-bus", "main", _checkout.Root, "https://example.invalid/acme-org/acme-bus.git"),
            new PollSettings(), new SecretsSettings(SecretStoreKind.File, "/secrets"));
        return new DiscoveryLoop(scanner, _snapshot, publisher, _policy, configuration, Options.Create(_options), _clock, _log);
    }

    private async Task UntilAsync(Func<bool> condition, CancellationToken ct)
    {
        for (int i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(5, ct);
        }

        condition().Should().BeTrue("the condition should hold within the wait (scans so far: {0})", _scans);
    }

    private static async Task SettleAsync(CancellationToken ct)
    {
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(5, ct);
        }
    }

    [Fact]
    public async Task RunAsync_Schedule_ScanAtStartThenEveryInterval()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        DiscoveryLoop loop = Loop();

        // Act + Assert: each cycle settles before the clock moves on (a tick during a running cycle is skipped by design)
        Task run = loop.RunAsync(stop.Token);
        await UntilAsync(() => _scans == 1 && Commits == 1, ct);
        _clock.Advance(TimeSpan.FromMinutes(59));
        await SettleAsync(ct);
        _scans.Should().Be(1);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await UntilAsync(() => _scans == 2, ct);
        await SettleAsync(ct);
        for (int i = 0; i < 3; i++)
        {
            _clock.Advance(TimeSpan.FromHours(1));
            await UntilAsync(() => _scans == 3 + i, ct);
            await SettleAsync(ct);
        }

        _scans.Should().Be(5);
        await stop.CancelAsync();
        await run.Invoking(t => t).Should().NotThrowAsync();
    }

    [Fact]
    public async Task FirstScan_CompletesAfterSnapshotReplaced_BeforePublish()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DiscoveryLoop loop = Loop();
        var gate = new TaskCompletionSource();
        loop.BeforeFirstPublish = _ => gate.Task;

        // Act
        Task cycle = loop.RunCycleAsync(ct);
        await loop.FirstScan.WaitAsync(TimeSpan.FromSeconds(10), ct);

        // Assert
        _snapshot.Current.Should().NotBeNull();
        _snapshot.Current!.Projects.Select(p => p.Name).Should().Equal("calizr");
        Commits.Should().Be(0);
        gate.SetResult();
        await cycle;
        Commits.Should().Be(1);
    }

    [Fact]
    public async Task RunAsync_ScanThrows_WarnOnceKeepScheduleFirstScanCompleted()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        int calls = 0;
        DiscoveryLoop loop = Loop(root => ++calls <= 2 ? throw new InvalidOperationException("boom") : new DirectoryInfo(root).EnumerateDirectories());

        // Act
        Task run = loop.RunAsync(stop.Token);
        await loop.FirstScan.WaitAsync(TimeSpan.FromSeconds(10), ct);
        _snapshot.Current.Should().BeNull();
        _clock.Advance(TimeSpan.FromHours(1));
        await UntilAsync(() => _scans == 2, ct);
        _clock.Advance(TimeSpan.FromHours(1));
        await UntilAsync(() => _snapshot.Current is not null, ct);

        // Assert
        _log.AtLevel(LogLevel.Warning).Select(e => e.Message).Should().Equal("discovery: scan failed InvalidOperationException");
        await stop.CancelAsync();
        await run;
    }

    [Fact]
    public async Task RunCycleAsync_PublishFails_SnapshotStillReplaced()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        _provider.PullAsync(Arg.Any<CancellationToken>()).Returns(new BusSyncResult(false, "network down"));
        DiscoveryLoop loop = Loop();

        // Act
        await loop.RunCycleAsync(ct);

        // Assert
        _snapshot.Current.Should().NotBeNull();
        Commits.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_TickWhileCycleRuns_SkippedDebugOnce()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var block = new ManualResetEventSlim(false);
        int calls = 0;
        DiscoveryLoop loop = Loop(root =>
        {
            if (Interlocked.Increment(ref calls) == 2)
            {
                block.Wait(TimeSpan.FromSeconds(30));
            }

            return new DirectoryInfo(root).EnumerateDirectories();
        });

        // Act
        Task run = loop.RunAsync(stop.Token);
        await UntilAsync(() => _scans == 1 && Commits == 1, ct);
        await SettleAsync(ct); // the first cycle is still pushing after its commit; a tick before it ends is skipped by design
        _clock.Advance(TimeSpan.FromHours(1));
        await UntilAsync(() => _scans == 2, ct);
        _clock.Advance(TimeSpan.FromHours(1));
        await UntilAsync(() => _log.AtLevel(LogLevel.Debug).Any(e => e.Message == "discovery: scan skipped, previous still running"), ct);
        block.Set();
        await SettleAsync(ct);

        // Assert
        _scans.Should().Be(2, "the skipped tick started no second concurrent scan");
        _log.AtLevel(LogLevel.Debug).Count(e => e.Message == "discovery: scan skipped, previous still running").Should().Be(1);
        await stop.CancelAsync();
        await run;
    }

    // Spec 55 (AC-13): a rescan asked for while a cycle runs (a changed devRoots or discovery.exclude) is not skipped: one more cycle
    // follows the running one, so the new roots are published right away rather than at the next interval.
    [Fact]
    public async Task RescanAsync_WhileCycleRuns_RunsOneMoreCycleAfterIt()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var block = new ManualResetEventSlim(false);
        int calls = 0;
        DiscoveryLoop loop = Loop(root =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                block.Wait(TimeSpan.FromSeconds(30));
            }

            return new DirectoryInfo(root).EnumerateDirectories();
        });
        Task running = Task.Run(() => loop.RunCycleAsync(ct), ct);
        await UntilAsync(() => _scans == 1, ct);

        // Act
        Task rescan = loop.RescanAsync(ct);
        await SettleAsync(ct);
        bool waited = !rescan.IsCompleted;
        block.Set();
        await rescan.WaitAsync(TimeSpan.FromSeconds(10), ct);
        await running;

        // Assert
        (waited, _scans).Should().Be((true, 2));
    }

    // AC-11 (spec 62): a miss rescans unless the last scan started at or after the job's claim; the boundary (the same instant) needs none.
    [Theory]
    [InlineData(-60, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    public async Task RescanUnlessScannedSince_LastScanStartRelativeToClaim_ScansOnlyWhenOlder(int claimAfterScanSeconds, int scans)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DiscoveryLoop loop = Loop();
        DateTimeOffset scanned = _clock.GetUtcNow();
        await loop.RunCycleAsync(ct);
        _clock.Advance(TimeSpan.FromMinutes(5));

        // Act
        await loop.RescanUnlessScannedSinceAsync(scanned.AddSeconds(claimAfterScanSeconds), ct).WaitAsync(TimeSpan.FromSeconds(10), ct);

        // Assert
        _scans.Should().Be(scans);
    }

    // AC-11 (spec 62): before the first scan any miss scans.
    [Fact]
    public async Task RescanUnlessScannedSince_NoScanYet_ScansOnce()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DiscoveryLoop loop = Loop();

        // Act
        await loop.RescanUnlessScannedSinceAsync(_clock.GetUtcNow().AddHours(-1), ct).WaitAsync(TimeSpan.FromSeconds(10), ct);

        // Assert
        (_scans, _snapshot.Current is not null).Should().Be((1, true));
    }

    // AC-11 (spec 62): two misses claimed before one rescan started share it; no second rescan follows.
    [Fact]
    public async Task RescanUnlessScannedSince_TwoMissesDuringOneRescan_ShareIt()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var block = new ManualResetEventSlim(false);
        int calls = 0;
        DiscoveryLoop loop = Loop(root =>
        {
            if (Interlocked.Increment(ref calls) == 2)
            {
                block.Wait(TimeSpan.FromSeconds(30));
            }

            return new DirectoryInfo(root).EnumerateDirectories();
        });
        await loop.RunCycleAsync(ct);
        _clock.Advance(TimeSpan.FromMinutes(5));
        DateTimeOffset claimed = _clock.GetUtcNow();
        Task first = Task.Run(() => loop.RescanUnlessScannedSinceAsync(claimed, ct), ct);
        await UntilAsync(() => _scans == 2, ct);

        // Act
        Task second = Task.Run(() => loop.RescanUnlessScannedSinceAsync(claimed, ct), ct);
        await SettleAsync(ct);
        bool waited = !second.IsCompleted;
        block.Set();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), ct);

        // Assert
        (waited, _scans).Should().Be((true, 2));
    }

    // AC-11 (spec 62): a scan that was already running when the job was claimed may have missed the project: it is awaited, then one more runs.
    [Fact]
    public async Task RescanUnlessScannedSince_RunningScanStartedBeforeClaim_OneMoreAfterIt()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var block = new ManualResetEventSlim(false);
        int calls = 0;
        DiscoveryLoop loop = Loop(root =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                block.Wait(TimeSpan.FromSeconds(30));
            }

            return new DirectoryInfo(root).EnumerateDirectories();
        });
        Task running = Task.Run(() => loop.RunCycleAsync(ct), ct);
        await UntilAsync(() => _scans == 1, ct);
        _clock.Advance(TimeSpan.FromMinutes(5));

        // Act
        Task miss = Task.Run(() => loop.RescanUnlessScannedSinceAsync(_clock.GetUtcNow(), ct), ct);
        await SettleAsync(ct);
        bool waited = !miss.IsCompleted;
        block.Set();
        await miss.WaitAsync(TimeSpan.FromSeconds(10), ct);
        await running;

        // Assert
        (waited, _scans).Should().Be((true, 2));
    }

    [Fact]
    public async Task RunCycleAsync_HealthFunc_UsedOnPublish()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        DiscoveryLoop loop = Loop();
        loop.Health = () => HealthLevel.Amber;

        // Act
        await loop.RunCycleAsync(ct);

        // Assert
        Encoding.UTF8.GetString(_checkout.Read(BusPaths.Registry(Acme, HomeLaptop))).Should().Contain("health: amber\n");
    }

    [Fact]
    public async Task RunAsync_SameDuplicateTwice_OneWarning_NewDuplicate_SecondWarning()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string second = _tree.Root("more");
        _tree.Project(second, "Calizr", git: false);
        DiscoveryLoop loop = Loop();
        Roots = [_root, second];

        // Act
        await loop.RunCycleAsync(ct);
        await loop.RunCycleAsync(ct);
        _tree.Project(_root, "billing", git: false);
        _tree.Project(second, "Billing", git: false);
        await loop.RunCycleAsync(ct);

        // Assert
        _log.AtLevel(LogLevel.Warning).Select(e => e.Message).Should().Equal(
            "discovery: duplicate name calizr: " + string.Join("; ", new[] { Path.Combine(_root, "calizr"), Path.Combine(second, "Calizr") }.Select(ScanTree.Published).Order(StringComparer.Ordinal)) + DuplicateHint,
            "discovery: duplicate name billing: " + string.Join("; ", new[] { Path.Combine(_root, "billing"), Path.Combine(second, "Billing") }.Select(ScanTree.Published).Order(StringComparer.Ordinal)) + DuplicateHint);
    }

    // Spec 45 AC-8: `root nested` is logged at Information, a duplicate name at Warning, each once while unchanged.
    [Fact]
    public async Task RunAsync_NestedRootAndDuplicateTwice_RootNestedOnceAtInformation()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string nested = _tree.Folder(_root, "group");
        _tree.Project(nested, "Calizr", git: false);
        string other = _tree.Root("other");
        _tree.Project(other, "calizr", git: false);
        DiscoveryLoop loop = Loop();
        Roots = [_root, nested, other];

        // Act
        await loop.RunCycleAsync(ct);
        await loop.RunCycleAsync(ct);

        // Assert
        _log.Entries.Select(e => (e.Level, NoticeKind(e.Message))).Where(e => e.Item2 is not null)
            .Should().BeEquivalentTo([(LogLevel.Information, RootNestedPrefix), (LogLevel.Warning, DuplicatePrefix)]);
    }

    private const string RootNestedPrefix = "discovery: root nested ";
    private const string DuplicatePrefix = "discovery: duplicate name ";

    private static string? NoticeKind(string message) =>
        message.StartsWith(RootNestedPrefix, StringComparison.Ordinal) ? RootNestedPrefix
        : message.StartsWith(DuplicatePrefix, StringComparison.Ordinal) ? DuplicatePrefix
        : null;

    // Spec 45 AC-8: the node's line reads `discovery: root nested <root> under <parent>`.
    [Fact]
    public async Task RunAsync_NestedRoot_InformationLineNamesRootAndParent()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string nested = _tree.Folder(_root, "group");
        DiscoveryLoop loop = Loop();
        Roots = [_root, nested];

        // Act
        await loop.RunCycleAsync(ct);

        // Assert
        _log.AtLevel(LogLevel.Information).Select(e => e.Message).Should().Contain(
            $"discovery: root nested {ScanTree.Published(nested)} under {ScanTree.Published(_root)}");
    }

    // Spec 45 AC-12: a folder that cannot be listed is logged at Warning, once while unchanged.
    [Fact]
    public async Task RunAsync_FolderUnreadableTwice_OneWarning()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string locked = _tree.Folder(_root, "group");
        DiscoveryLoop loop = Loop(folder => string.Equals(Path.GetFullPath(folder), Path.GetFullPath(locked), StringComparison.Ordinal)
            ? throw new UnauthorizedAccessException("denied")
            : new DirectoryInfo(folder).EnumerateDirectories());

        // Act
        await loop.RunCycleAsync(ct);
        await loop.RunCycleAsync(ct);

        // Assert
        _log.AtLevel(LogLevel.Warning).Select(e => e.Message).Should().Equal($"discovery: folder unreadable {ScanTree.Published(locked)}");
    }

    // Spec 45 AC-13: the folder cap is logged at Warning.
    [Fact]
    public async Task RunAsync_FolderCapReached_Warning()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        _tree.Project(_root, "billing", git: false);
        _options.MaxFolders = 1;
        DiscoveryLoop loop = Loop();

        // Act
        await loop.RunCycleAsync(ct);

        // Assert
        _log.AtLevel(LogLevel.Warning).Select(e => e.Message).Should().Equal("discovery: folder cap reached (1)");
    }

    // Spec 45 AC-4: the duplicate notice tells the owner how to resolve it.
    private const string DuplicateHint = " - set discovery.naming to path or rename one";
}
