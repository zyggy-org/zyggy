using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 62 slice 5 through the real <c>zyggy work</c> verb, real git and Central's checkout: the "last report" line of a machine is its
/// newest verified report across its live <c>reports/</c> folder and every archive month, with its age; a newest file that does not
/// verify is skipped for the next (AC-10).
/// </summary>
public sealed class WorkBoardLastReportTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T = new(2026, 11, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(T);

    private CliHarness _harness = null!;

    private static string ArchiveMonth => BusPaths.Archive(CliHarness.Acme, 2026, 11);

    public async ValueTask InitializeAsync() => _harness = await CliHarness.CreateAsync(CancellationToken.None);

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-10
    [Fact]
    public async Task Work_TwoReportsArchivedAndAnOlderOneLeftLive_ShowsTheNewestArchivedWithItsAge()
    {
        // Arrange: the leftover live report is 68 hours old; Central archived the two newer ones; Central's own newer report is not home-laptop's
        var ct = TestContext.Current.CancellationToken;
        var leftover = await SeedReportAsync(BusPaths.Reports(CliHarness.Acme, CliHarness.HomeLaptop), CliHarness.HomeLaptop, T.AddHours(-68), ct);
        await SeedReportAsync(ArchiveMonth, CliHarness.HomeLaptop, T.AddHours(-3), ct);
        var newest = await SeedReportAsync(ArchiveMonth, CliHarness.HomeLaptop, T.AddMinutes(-30), ct);
        await SeedReportAsync(ArchiveMonth, CliHarness.Central, T.AddMinutes(-10), ct, to: CliHarness.HomeLaptop);

        // Act
        var (exit, console) = await WorkAsync(ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        HomeLaptopLines(console.Stdout).Should().ContainSingle(l => l.StartsWith("  last report ", StringComparison.Ordinal))
            .Which.Should().Be("  last report " + newest.Report.Value + "  done  answers " + newest.Job.Value + "  30 min ago", "the leftover {0} is older", leftover.Report.Value);
    }

    // AC-10
    [Fact]
    public async Task Work_NewestArchivedReportTampered_ShowsTheNextThatVerifies()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedReportAsync(BusPaths.Reports(CliHarness.Acme, CliHarness.HomeLaptop), CliHarness.HomeLaptop, T.AddHours(-68), ct);
        var next = await SeedReportAsync(ArchiveMonth, CliHarness.HomeLaptop, T.AddHours(-3), ct);
        await SeedReportAsync(ArchiveMonth, CliHarness.HomeLaptop, T.AddMinutes(-30), ct, tamper: true);

        // Act
        var (exit, console) = await WorkAsync(ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        HomeLaptopLines(console.Stdout).Should().ContainSingle(l => l.StartsWith("  last report ", StringComparison.Ordinal))
            .Which.Should().Be("  last report " + next.Report.Value + "  done  answers " + next.Job.Value + "  3 h ago");
    }

    // AC-10
    [Fact]
    public async Task Work_NewerReportInTheFolderSentByAnotherMachine_ShowsTheMachinesOwn()
    {
        // Arrange: a report Central signed sits, newer, in home-laptop's reports/ folder; it is not home-laptop's report
        var ct = TestContext.Current.CancellationToken;
        var own = await SeedReportAsync(ArchiveMonth, CliHarness.HomeLaptop, T.AddHours(-3), ct);
        await SeedReportAsync(BusPaths.Reports(CliHarness.Acme, CliHarness.HomeLaptop), CliHarness.Central, T.AddMinutes(-10), ct);

        // Act
        var (exit, console) = await WorkAsync(ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        HomeLaptopLines(console.Stdout).Should().ContainSingle(l => l.StartsWith("  last report ", StringComparison.Ordinal))
            .Which.Should().Be("  last report " + own.Report.Value + "  done  answers " + own.Job.Value + "  3 h ago");
    }

    /// <summary>The lines of home-laptop's block on the board: its name line, then every indented line under it.</summary>
    private static IReadOnlyList<string> HomeLaptopLines(string stdout) =>
        [.. stdout.Split('\n').SkipWhile(l => l != "home-laptop").Skip(1).TakeWhile(l => l.StartsWith("  ", StringComparison.Ordinal))];

    /// <summary>Pushes a signed <c>done</c> report into <paramref name="folder"/>, answering a job created a minute earlier; returns both ids.</summary>
    private async Task<(EnvelopeId Report, EnvelopeId Job)> SeedReportAsync(string folder, MachineName from, DateTimeOffset created, CancellationToken ct, MachineName? to = null, bool tamper = false)
    {
        var id = EnvelopeId.New(created);
        var job = EnvelopeId.New(created.AddMinutes(-1));
        Func<byte[], byte[]>? mutate = tamper
            ? b => System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(b).Replace("ok\n", "OK\n", StringComparison.Ordinal))
            : null;
        byte[] bytes = await TestEnvelopes.SignedReportBytesAsync(from, to ?? CliHarness.Central, job, _harness.Store, TestKeys.Acme1, "ok\n", ct, mutate, id: id, created: created);
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(folder, id), bytes, "seed: report " + id.Value, ct);
        return (id, job);
    }

    private async Task<(int Exit, VerbConsole Console)> WorkAsync(CancellationToken ct)
    {
        await _harness.Bus.RunGitAsync(_harness.Bus.SenderDir, ["pull", "--rebase", "origin", "main"], ct);
        return await _harness.RunAsync(["work"], _harness.CentralNodeJson, more: s => s.AddSingleton<TimeProvider>(_clock), ct: ct);
    }
}
