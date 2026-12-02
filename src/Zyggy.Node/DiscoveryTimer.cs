using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Health;
using Zyggy.Core.Jobs;
using Zyggy.Core.Registry;

namespace Zyggy.Node;

/// <summary>
/// Schedules the node's discovery cycle (spec 14, plan A3): the cycle itself is Core's <see cref="DiscoveryLoop"/>. This service only wires
/// the node's own <c>/health</c> verdict into the published file and makes the first publish wait for the listener to be up and polled (A2).
/// The <c>zyggy-core</c> commit of <c>/health</c> is re-read on the same interval (spec 15). It also runs the look at <c>node.json</c>
/// (spec 55): a valid change of <c>devRoots</c> or <c>discovery.exclude</c> runs a discovery cycle right away. A job whose project name the
/// last scan lacks gets a scan that started after its claim before it is refused (spec 62 §5), and a <c>project_add</c> clone gets one
/// before its report (spec 62 §8).
/// </summary>
internal sealed class DiscoveryTimer : BackgroundService
{
    private static readonly TimeSpan ReadyBound = TimeSpan.FromSeconds(60);

    private readonly DiscoveryLoop _loop;
    private readonly AgentCoreCommit _agentCore;
    private readonly SettingsInUse _settings;

    public DiscoveryTimer(DiscoveryLoop loop, AgentCoreCommit agentCore, SettingsInUse settings, NodeStatus status, HealthServer health, PollOptions poll, TimeProvider clock, JobRunner runner)
    {
        // Spec 62 §5: a job by a name the last scan lacks makes the runner ask for a scan that started after its claim.
        runner.RescanOnMiss = loop.RescanUnlessScannedSinceAsync;

        // Spec 62 §8: a project_add clone is scanned and published before its report, so a job by the new name finds it at once.
        runner.RescanAfterAdd = loop.RescanAsync;
        _loop = loop;
        _agentCore = agentCore;
        _settings = settings;
        loop.Health = () =>
        {
            HealthLevel level = HealthRules.Evaluate(
                health.Snapshot(),
                clock.GetUtcNow(),
                poll,
                NodeHost.InformationalVersion(),
                "http://localhost:" + health.ConfiguredPort.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/health").Level;
            return level == HealthLevel.Down ? null : level;
        };
        loop.BeforeFirstPublish = ct => status.WhenReadyAsync(clock, ReadyBound, ct);
        settings.ScanNeeded = loop.RescanAsync;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(_loop.RunAsync(stoppingToken), _agentCore.RunAsync(stoppingToken), _settings.RunAsync(stoppingToken));
}
