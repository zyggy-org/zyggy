using System.Text;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 64 slice 7 through the real <c>zyggy decide</c> verb, real git and a bare bus: <c>--reply-to</c> with the id of a job that has
/// reported replies to the job's newest verified report (AC-14); a job still open is decided as before, reports from two machines and
/// an id nothing answers are refused, and a report that does not verify is never used (AC-15).
/// </summary>
public sealed class DecideJobIdTests : IAsyncLifetime
{
    private const string Answer = "Accepted on the verify report.";

    private static readonly DateTimeOffset T = new(2026, 11, 15, 10, 0, 0, TimeSpan.Zero);

    private CliHarness _harness = null!;

    private static string DecisionFolder => BusPaths.Decisions(CliHarness.Acme, CliHarness.Central);

    public async ValueTask InitializeAsync() => _harness = await CliHarness.CreateAsync(CancellationToken.None);

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-14
    [Fact]
    public async Task Decide_ReportedJobId_OneLiveReport_RepliesToTheReport_ToItsWriter()
    {
        // Arrange: the job's file is gone from claimed/, its report sits in home-laptop's reports/
        var ct = TestContext.Current.CancellationToken;
        var job = EnvelopeId.New(T);
        string report = await SeedReportAsync(CliHarness.HomeLaptop, job, T.AddMinutes(5), ReportsOf(CliHarness.HomeLaptop), ct: ct);

        // Act
        var (exit, console) = await DecideAsync(job.Value, ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        await DecisionShouldAnswerAsync(report, CliHarness.HomeLaptop, ct);
        console.Stdout.Should().MatchRegex("^decided [0-9A-Z]{26}  central→home-laptop  \\(report " + report + " of job " + job.Value + "\\)\n$");
    }

    // AC-14
    [Fact]
    public async Task Decide_ReportedJobId_ReportArchived_RepliesToTheArchivedReport()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var job = EnvelopeId.New(T);
        string report = await SeedReportAsync(CliHarness.HomeLaptop, job, T.AddMinutes(5), BusPaths.Archive(CliHarness.Acme, T.Year, T.Month), ct: ct);

        // Act
        var (exit, console) = await DecideAsync(job.Value, ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        await DecisionShouldAnswerAsync(report, CliHarness.HomeLaptop, ct);
        console.Stdout.Should().Contain("(report " + report + " of job " + job.Value + ")");
    }

    // AC-14
    [Fact]
    public async Task Decide_ReportedJobId_TwoLiveReportsOfOneMachine_RepliesToTheNewest()
    {
        // Arrange: the newer report is seeded first, so file order on disk cannot stand in for id order
        var ct = TestContext.Current.CancellationToken;
        var job = EnvelopeId.New(T);
        string newer = await SeedReportAsync(CliHarness.HomeLaptop, job, T.AddMinutes(9), ReportsOf(CliHarness.HomeLaptop), ct: ct);
        await SeedReportAsync(CliHarness.HomeLaptop, job, T.AddMinutes(5), ReportsOf(CliHarness.HomeLaptop), ct: ct);

        // Act
        var (exit, console) = await DecideAsync(job.Value, ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        await DecisionShouldAnswerAsync(newer, CliHarness.HomeLaptop, ct);
    }

    // AC-15
    [Fact]
    public async Task Decide_JobStillClaimed_RepliesToTheJobAsBefore()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var job = EnvelopeId.New(T);
        Model claimed = Model.CreateJob(
            new EnvelopeHeader(CliHarness.Acme, job, CliHarness.Central, CliHarness.HomeLaptop, T),
            new JobFields("calizr", TimeoutMinutes: 2),
            "probe\n"u8.ToArray());
        await SeedAsync(BusPaths.Claimed(CliHarness.Acme, CliHarness.HomeLaptop), claimed, tamper: false, ct);

        // Act
        var (exit, console) = await DecideAsync(job.Value, ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        await DecisionShouldAnswerAsync(job.Value, CliHarness.HomeLaptop, ct);
        console.Stdout.Should().NotContain("(report ");
    }

    // AC-15
    [Fact]
    public async Task Decide_ReportsFromTwoMachines_ExitOne_TwoMachineLine_NothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var job = EnvelopeId.New(T);
        await SeedReportAsync(CliHarness.WorkLaptop, job, T.AddMinutes(5), ReportsOf(CliHarness.WorkLaptop), ct: ct);
        await SeedReportAsync(CliHarness.HomeLaptop, job, T.AddMinutes(6), ReportsOf(CliHarness.HomeLaptop), ct: ct);
        int commits = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await DecideAsync(job.Value, ct);

        // Assert
        exit.Should().Be(1);
        console.Stderr.Should().Be("zyggy: decide: reports from home-laptop, work-laptop answer job " + job.Value + ": reply to one report id\n");
        (await _harness.CommitCountOnMainAsync(ct)).Should().Be(commits);
    }

    // AC-15
    [Fact]
    public async Task Decide_IdNothingAnswers_ExitOne_FullLine_NothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        int commits = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await DecideAsync(EnvelopeId.New(T).Value, ct);

        // Assert
        exit.Should().Be(1);
        console.Stderr.Should().Be("zyggy: decide: nothing on the bus has that id (no question, job, report or mandate, and no report answers a job with that id)\n");
        (await _harness.CommitCountOnMainAsync(ct)).Should().Be(commits);
    }

    // AC-15
    [Fact]
    public async Task Decide_NewestReportDoesNotVerify_RepliesToTheOlderVerifiedOne()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var job = EnvelopeId.New(T);
        string verified = await SeedReportAsync(CliHarness.HomeLaptop, job, T.AddMinutes(5), ReportsOf(CliHarness.HomeLaptop), ct: ct);
        await SeedReportAsync(CliHarness.HomeLaptop, job, T.AddMinutes(9), ReportsOf(CliHarness.HomeLaptop), tamper: true, ct: ct);

        // Act
        var (exit, console) = await DecideAsync(job.Value, ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        await DecisionShouldAnswerAsync(verified, CliHarness.HomeLaptop, ct);
    }

    private static string ReportsOf(MachineName machine) => BusPaths.Reports(CliHarness.Acme, machine);

    private Task<(int Exit, VerbConsole Console)> DecideAsync(string replyTo, CancellationToken ct) =>
        _harness.RunAsync(["decide", "--reply-to", replyTo, "--kind", "accept", "--basis", "verified", "--undo", "nothing to undo", Answer], _harness.CentralNodeJson, ct: ct);

    private async Task DecisionShouldAnswerAsync(string inReplyTo, MachineName to, CancellationToken ct)
    {
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", DecisionFolder], ct);
        string path = listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Should().ContainSingle().Subject;
        Model decision = await _harness.ParseOnMainAsync(path, ct);
        decision.Header.InReplyTo!.Value.Should().Be(inReplyTo);
        decision.Header.To.Should().Be(to);
    }

    /// <summary>Signs a <c>done</c> report of <paramref name="from"/> answering <paramref name="job"/> and pushes it into <paramref name="folder"/>; returns its id.</summary>
    private async Task<string> SeedReportAsync(MachineName from, EnvelopeId job, DateTimeOffset at, string folder, bool tamper = false, CancellationToken ct = default)
    {
        Model report = Model.CreateReport(
            new EnvelopeHeader(CliHarness.Acme, EnvelopeId.New(at), from, CliHarness.Central, at, EnvelopePriority.Normal, job),
            new ReportFields(ReportStatus.Done, null),
            "done\n"u8.ToArray());
        return await SeedAsync(folder, report, tamper, ct);
    }

    private async Task<string> SeedAsync(string folder, Model envelope, bool tamper, CancellationToken ct)
    {
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(envelope, TestKeys.Acme1, ct);
        byte[] bytes = EnvelopeWriter.Serialize(signed.Envelope!);
        bytes = tamper ? [.. bytes, .. Encoding.UTF8.GetBytes("tampered\n")] : bytes;
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(folder, envelope.Header.Id), bytes, "seed: " + envelope.Header.Id.Value, ct);
        return envelope.Header.Id.Value;
    }
}
