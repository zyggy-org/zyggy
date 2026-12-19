using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Jobs;

/// <summary>
/// Spec 70 slice 1 (AC-1): a run that ends without Claude Code's result line still says what it used: the node's token sums over the
/// stream (a message repeated on several lines counted once, its last usage), its turn count, no cost, and the body line saying so.
/// Through the real listener, the real <c>git</c> and the fake <c>claude</c>.
/// </summary>
[Trait("Category", "Integration")]
public sealed class TimeoutUsageTests : IAsyncLifetime
{
    private const string UsageLine = "usage: counted by the node from the stream, no cost: the run gave no result line";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Parse("central");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private readonly BusRepoFixture _bus = new(Acme);

    private readonly ScratchDirectory _scratch = new();

    private InMemorySecretStore _store = null!;

    private ScratchProject _project = null!;

    public async ValueTask InitializeAsync()
    {
        await _bus.InitializeAsync();
        await _bus.SeedTenantAsync(Acme, [Central, HomeLaptop], CancellationToken.None);
        _store = await TestHost.StoreAsync(Acme, CancellationToken.None);
        _project = await ScratchProject.CreateAsync(_bus, CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        _project?.Dispose();
        _scratch.Dispose();
        await _bus.DisposeAsync();
    }

    // AC-1: a timeout after three assistant lines with usage: the four sums (msg_A counted once, its last usage), num_turns, no cost.
    [Fact]
    public async Task ProcessOnceAsync_TimeoutAfterUsageLines_ReportCarriesStreamSumsAndTurnsWithoutCost()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var environment = new Dictionary<string, string> { ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "usage-no-result", ["ZYGGY_FAKE_CLAUDE_LINGER_MS"] = "30000" };

        // Act
        Model report = await RunAsync(environment, ct);

        // Assert
        ReportFields fields = report.Report!;
        new { fields.Status, fields.Reason, fields.InputTokens, fields.OutputTokens, fields.CacheWriteTokens, fields.CacheReadTokens, fields.NumTurns, fields.CostUsd, fields.Model }
            .Should().BeEquivalentTo(new
            {
                Status = ReportStatus.Timeout,
                Reason = "timeout",
                InputTokens = 34,
                OutputTokens = 53,
                CacheWriteTokens = 24838,
                CacheReadTokens = 24441,
                NumTurns = 2,
                CostUsd = (decimal?)null,
                Model = "test-model-1",
            });
    }

    // AC-1: the body's first line after the cause says the usage was counted by the node and there is no cost.
    [Fact]
    public async Task ProcessOnceAsync_TimeoutAfterUsageLines_BodySecondLineIsTheUsageLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var environment = new Dictionary<string, string> { ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "usage-no-result", ["ZYGGY_FAKE_CLAUDE_LINGER_MS"] = "30000" };

        // Act
        Model report = await RunAsync(environment, ct);

        // Assert
        report.BodyText.Split('\n')[..2].Should().Equal("timeout after 2 min", UsageLine);
    }

    // AC-1: a run killed before any assistant line reports no token field, no num_turns and no usage line.
    [Fact]
    public async Task ProcessOnceAsync_TimeoutBeforeAnyAssistantLine_NoUsageFields()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var environment = new Dictionary<string, string> { ["ZYGGY_FAKE_CLAUDE_DELAY_MS"] = "30000" };

        // Act
        Model report = await RunAsync(environment, ct);

        // Assert
        ReportFields fields = report.Report!;
        new { fields.Status, fields.InputTokens, fields.OutputTokens, fields.CacheWriteTokens, fields.CacheReadTokens, fields.NumTurns, HasUsageLine = report.BodyText.Contains(UsageLine, StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Status = ReportStatus.Timeout, InputTokens = (int?)null, OutputTokens = (int?)null, CacheWriteTokens = (int?)null, CacheReadTokens = (int?)null, NumTurns = (int?)null, HasUsageLine = false });
    }

    // AC-1: a run with a result line reports the result's own figures, not the node's sums, and no usage line (the real capture).
    [Fact]
    public async Task ProcessOnceAsync_RunWithResultLine_ReportsTheResultsOwnFigures()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var environment = new Dictionary<string, string> { ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "done" };

        // Act
        Model report = await RunAsync(environment, ct);

        // Assert
        ReportFields fields = report.Report!;
        new { fields.Status, fields.InputTokens, fields.OutputTokens, fields.CacheWriteTokens, fields.CacheReadTokens, fields.NumTurns, fields.CostUsd, HasUsageLine = report.BodyText.Contains(UsageLine, StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Status = ReportStatus.Done, InputTokens = 66, OutputTokens = 626, CacheWriteTokens = 25000, CacheReadTokens = 49279, NumTurns = 4, CostUsd = 0.5442797500000001m, HasUsageLine = false });
    }

    // Seeds one job for the scratch project, runs one tick of the listener with the fake's behaviour, returns the verified report.
    private async Task<Model> RunAsync(Dictionary<string, string> environment, CancellationToken ct)
    {
        await using ServiceProvider services = TestHost.BuildRunnerListener(
            _bus,
            HomeLaptop,
            _store,
            FakeClaude.ExecutablePath,
            TestHost.NodeConfigurationFor(_bus, HomeLaptop),
            o =>
            {
                o.NodeDir = Path.Combine(_scratch.Path, "node");
                o.TimeoutOverride = TimeSpan.FromSeconds(2);
                o.ModelEnvironment = environment;
            });
        BusListener listener = services.GetRequiredService<BusListener>();
        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);
        await _bus.SeedSignedJobAsync(
            Central, HomeLaptop, TestKeys.Acme1, _store, "Run the mutation check.\n", fields: new JobFields(_project.Path, TimeoutMinutes: 2), ct: ct);
        (await services.GetRequiredService<IBusProvider>().PullAsync(ct)).Succeeded.Should().BeTrue();

        (await listener.ProcessOnceAsync(ct)).Should().Be(1);

        string output = await _bus.RunGitAsync(_bus.BareDir, ["ls-tree", "--name-only", "main", BusPaths.Reports(Acme, HomeLaptop) + "/"], ct);
        string path = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal)).Should().ContainSingle().Subject;
        EnvelopeResult parsed = await new EnvelopeSigner(_store).ParseAndVerifyAsync(await _bus.ShowBytesAsync(path, ct), Acme, ct);
        parsed.IsAccepted.Should().BeTrue(parsed.Rejection?.ToString());
        return parsed.Envelope!;
    }
}
