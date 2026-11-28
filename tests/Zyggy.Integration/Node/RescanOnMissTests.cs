using Zyggy.Core.Envelope;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 62 slice 6 through the production Node host: a project folder added after the node's last scan is found when a job by its name
/// arrives, without a restart (AC-11); a name still unknown is rejected after one more scan, as before.
/// </summary>
public sealed class RescanOnMissTests : IAsyncLifetime
{
    private const string Scanned = "discover: scanned ";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);

    private static readonly string[] BothProjects = ["billing", "calizr"];

    private NodeHostHarness _harness = null!;

    public async ValueTask InitializeAsync() => _harness = await NodeHostHarness.CreateAsync(CancellationToken.None);

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-11: the node scanned at start (one project); the owner then adds "billing" under devRoots and a job by that name arrives well
    // inside the 60-minute interval: it runs to done, and the node has published billing.
    [Fact]
    public async Task JobByNameAddedAfterLastScan_RunsWithoutRestart()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await _harness.ProjectAsync(ct, "calizr");
        var seeded = false;

        // Act
        int exit = await _harness.RunUntilAsync(
            async () =>
            {
                if (!seeded)
                {
                    if (await _harness.RegistryOnMainAsync(NodeHostHarness.HomeLaptop, ct) is null)
                    {
                        return false;
                    }

                    var billing = await _harness.ProjectAsync(ct, "billing");
                    await _harness.SeedJobAsync(billing, ct, projectField: "billing");
                    seeded = true;
                    return false;
                }

                return (await _harness.ReportsOnMainAsync(ct)).Count == 1;
            },
            Limit,
            ct);

        // Assert
        exit.Should().Be(0, Log());
        Model report = await _harness.ReportAsync((await _harness.ReportsOnMainAsync(ct)).Single(), ct);
        new
        {
            report.Report!.Status,
            report.Report.Reason,
            Published = (await _harness.RegistryOnMainAsync(NodeHostHarness.HomeLaptop, ct))!.Projects.Select(p => p.Name).ToArray(),
        }.Should().BeEquivalentTo(new { Status = ReportStatus.Done, Reason = (string?)null, Published = BothProjects }, Log());
    }

    // AC-11: a name that no folder carries is still rejected `unknown_project: unknown name`, after exactly one more scan than the start's.
    [Fact]
    public async Task UnknownName_RejectedAfterOneRescan()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var calizr = await _harness.ProjectAsync(ct, "calizr");
        var seeded = false;

        // Act
        int exit = await _harness.RunUntilAsync(
            async () =>
            {
                if (!seeded)
                {
                    if (await _harness.RegistryOnMainAsync(NodeHostHarness.HomeLaptop, ct) is null)
                    {
                        return false;
                    }

                    await _harness.SeedJobAsync(calizr, ct, projectField: "nowhere");
                    seeded = true;
                    return false;
                }

                return (await _harness.ReportsOnMainAsync(ct)).Count == 1;
            },
            Limit,
            ct);

        // Assert
        exit.Should().Be(0, Log());
        Model report = await _harness.ReportAsync((await _harness.ReportsOnMainAsync(ct)).Single(), ct);
        new { report.Report!.Status, report.Report.Reason, report.BodyText, Scans = _harness.LogLines.Count(l => l.Contains(Scanned, StringComparison.Ordinal)) }
            .Should().BeEquivalentTo(new { Status = ReportStatus.Rejected, Reason = "unknown_project", BodyText = "unknown_project: unknown name\n", Scans = 2 }, Log());
    }

    private string Log() => string.Join('\n', _harness.LogLines);
}
