using System.Diagnostics;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Cli;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Node;

/// <summary>
/// Spec 65 slice 1 (AC-1, AC-4, AC-7): while a model job runs on <c>home-laptop</c>, its node publishes one signed <c>progress</c> record in
/// <c>nodes/home-laptop/progress/</c>, a later record replaces it in one commit, and <c>zyggy status --id</c> on Central prints the facts.
/// The home laptop is the production node composition (the listener with the job runner and <c>tools/fake-claude</c>, lingering after its
/// stream) over its own checkout of a local bare repository; Central's <c>zyggy</c> runs in process over a second checkout. Only the rate's
/// clock is a <see cref="FakeTimeProvider"/>, so the ten-minute record needs no ten-minute wait.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class JobProgressNodeTests : IAsyncLifetime
{
    private readonly HookedProcessRunner _hooks = TestHost.Hooks();

    private CliHarness _harness = null!;

    private WorktreeProject _project = null!;

    private BusRepoFixture Bus => _harness.Bus;

    private static string ProgressFolder => BusPaths.Progress(CliHarness.Acme, CliHarness.HomeLaptop);

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        _harness = await CliHarness.CreateAsync(ct);
        _project = await WorktreeProject.CreateAsync(Bus, ct);
    }

    public async ValueTask DisposeAsync()
    {
        _project?.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-1, AC-4 (the replace): one verified record of the running job on main, its facts as the node observed them (the done capture has
    // three user events, so turn ~4; nothing blocked, no tool in flight); ten minutes later with nothing moved a second record replaces the
    // first in the same commit; `zyggy status --id` on Central prints the progress line with the turn count after ~.
    [Fact]
    public async Task RunningJob_TwoPasses_OneVerifiedRecordReplacedInOneCommitAndShownByStatusId()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var rateClock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        SeededJob job = await SeedJobAsync(claimed: false, ct);
        await using ServiceProvider node = BuildNode(rateClock, enabled: true);
        BusListener listener = node.GetRequiredService<BusListener>();
        Task<Observed>? observed = null;
        _hooks.BeforeRun = spec =>
        {
            if (spec.FileName == FakeClaude.ExecutablePath && observed is null)
            {
                observed = Task.Run(() => ObserveWhileRunningAsync(listener, rateClock, job, ct), ct);
            }

            return Task.CompletedTask;
        };

        // Act
        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);

        // Assert
        Observed seen = await observed!;
        new
        {
            seen.FilesAfterFirst,
            seen.FilesAfterSecond,
            seen.Record?.Type,
            seen.Record?.Header.From,
            seen.Record?.Header.To,
            seen.Record?.Header.InReplyTo,
            seen.Record?.Progress?.Seq,
            seen.Record?.Progress?.Turns,
            seen.Record?.Progress?.MaxTurns,
            seen.Record?.Progress?.LimitMinutes,
            seen.Record?.Progress?.ElapsedMinutes,
            seen.Record?.Progress?.Blocked,
            seen.Record?.Progress?.Tool,
            seen.Record?.Progress?.DecidedTotal,
            seen.Record?.BodyText,
            seen.ReplacedInOneCommit,
            seen.StatusExit,
            ProgressLine = ProgressLine().IsMatch(seen.StatusOut),
        }.Should().BeEquivalentTo(
            new
            {
                FilesAfterFirst = 1,
                FilesAfterSecond = 1,
                Type = EnvelopeType.Progress,
                From = CliHarness.HomeLaptop,
                To = CliHarness.Central,
                InReplyTo = job.Id,
                Seq = 2,
                Turns = 4,
                MaxTurns = 60,
                LimitMinutes = 10,
                ElapsedMinutes = 0,
                Blocked = 0,
                Tool = (string?)null,
                DecidedTotal = 0,
                BodyText = string.Empty,
                ReplacedInOneCommit = true,
                StatusExit = 0,
                ProgressLine = true,
            },
            seen.StatusOut);
    }

    // AC-1 (the no-word rows): a record of 16 minutes gets the second line naming the machine, one of 14 minutes does not.
    [Theory]
    [InlineData(14, false)]
    [InlineData(16, true)]
    public async Task StatusId_RecordOfAge_NoWordLineOnlyPastFifteenMinutes(int minutesOld, bool noWord)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        SeededJob job = await SeedJobAsync(claimed: true, ct);
        await SeedRecordAsync(job.Id, DateTimeOffset.UtcNow.AddMinutes(-minutesOld), ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["status", "--id", job.Id.Value], _harness.CentralNodeJson, extraEnvironment: CliHarness.HealthAt(CliHarness.ClosedHealthUrl()), ct: ct);

        // Assert
        string[] lines = console.Stdout.Split('\n');
        new
        {
            Exit = exit,
            Progress = lines.Any(l => l.StartsWith("progress  record 1, " + minutesOld.ToString(System.Globalization.CultureInfo.InvariantCulture) + " min ago: 3 of 30 min, turn ~5 of 60, active ", StringComparison.Ordinal)),
            NoWord = lines.Contains("          no word from home-laptop for " + minutesOld.ToString(System.Globalization.CultureInfo.InvariantCulture) + " min"),
        }.Should().BeEquivalentTo(new { Exit = 0, Progress = true, NoWord = noWord }, console.Stdout);
    }

    // AC-7: with supervision.enabled false the node publishes no record, also when a record would be due.
    [Fact]
    public async Task RunningJob_SupervisionDisabled_NoRecordPublished()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var rateClock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        SeededJob job = await SeedJobAsync(claimed: false, ct);
        await using ServiceProvider node = BuildNode(rateClock, enabled: false);
        BusListener listener = node.GetRequiredService<BusListener>();
        Task<Observed>? observed = null;
        _hooks.BeforeRun = spec =>
        {
            if (spec.FileName == FakeClaude.ExecutablePath && observed is null)
            {
                observed = Task.Run(() => ObserveWhileRunningAsync(listener, rateClock, job, ct, expectRecord: false), ct);
            }

            return Task.CompletedTask;
        };

        // Act
        (await listener.StartAsync(ct)).Should().Be(BusStartupResult.Clean);

        // Assert
        Observed seen = await observed!;
        new { seen.FilesAfterFirst, seen.FilesAfterSecond }.Should().BeEquivalentTo(new { FilesAfterFirst = 0, FilesAfterSecond = 0 });
    }

    // The progress line of `zyggy status --id`: record <seq>, <age> ago: <elapsed> of <limit> min, turn ~<turns> of <max>, active <age> ago.
    [GeneratedRegex(@"^progress  record 2, \d+ s ago: 0 of 10 min, turn ~4 of 60, active \d+ s ago$", RegexOptions.Multiline)]
    private static partial Regex ProgressLine();

    // While the model lingers after its stream: one pass, the rate's clock ten minutes on, a second pass; what main and Central's verb show.
    private async Task<Observed> ObserveWhileRunningAsync(BusListener listener, FakeTimeProvider rateClock, SeededJob job, CancellationToken ct, bool expectRecord = true)
    {
        string transcript = TranscriptPaths.For(_project.NodeDir, CliHarness.Acme, job.Id);
        var waited = Stopwatch.StartNew();
        while (!(File.Exists(transcript) && ReadShared(transcript).Contains("\"type\":\"result\"", StringComparison.Ordinal)) && waited.Elapsed < TimeSpan.FromSeconds(60))
        {
            await Task.Delay(100, ct);
        }

        await listener.ProcessOnceAsync(ct);
        IReadOnlyList<string> first = await ProgressFilesOnMainAsync(ct);
        rateClock.Advance(TimeSpan.FromMinutes(10));
        await listener.ProcessOnceAsync(ct);
        IReadOnlyList<string> second = await ProgressFilesOnMainAsync(ct);
        if (!expectRecord || first.Count != 1 || second.Count != 1)
        {
            return new Observed(first.Count, second.Count, null, false, -1, string.Empty);
        }

        Model record = await _harness.ParseOnMainAsync(second[0], ct);
        string commit = (await Bus.RunGitAsync(Bus.BareDir, ["log", "-1", "--format=%H", "main", "--", second[0]], ct)).Trim();
        string changed = await Bus.RunGitAsync(Bus.BareDir, ["show", "--no-renames", "--name-status", "--format=", commit], ct);
        bool replaced = changed.Contains("A\t" + second[0], StringComparison.Ordinal) && changed.Contains("D\t" + first[0], StringComparison.Ordinal);
        await Bus.RunGitAsync(Bus.SenderDir, ["pull", "-q", "--rebase", "origin", "main"], ct);
        var (exit, console) = await _harness.RunAsync(["status", "--id", job.Id.Value], _harness.CentralNodeJson, extraEnvironment: CliHarness.HealthAt(CliHarness.ClosedHealthUrl()), ct: ct);
        return new Observed(first.Count, second.Count, record, replaced, exit, console.Stdout);
    }

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private async Task<IReadOnlyList<string>> ProgressFilesOnMainAsync(CancellationToken ct)
    {
        string output = await Bus.RunGitAsync(Bus.BareDir, ["ls-tree", "--name-only", "main", ProgressFolder + "/"], ct);
        return [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(p => p.EndsWith(".md", StringComparison.Ordinal))];
    }

    // The production node composition for home-laptop; the rate's clock and supervision.enabled are the only things the test chooses.
    private ServiceProvider BuildNode(FakeTimeProvider rateClock, bool enabled)
    {
        NodeConfiguration configuration = TestHost.NodeConfigurationFor(Bus, CliHarness.HomeLaptop);
        configuration = configuration with { Supervision = configuration.Supervision with { Enabled = enabled } };
        return TestHost.BuildRunnerListener(
            Bus,
            CliHarness.HomeLaptop,
            _harness.Store,
            FakeClaude.ExecutablePath,
            configuration,
            o =>
            {
                o.NodeDir = _project.NodeDir;
                o.TimeoutOverride = TimeSpan.FromMinutes(10);
                o.ModelEnvironment = new Dictionary<string, string>
                {
                    ["ZYGGY_FAKE_CLAUDE_SCENARIO"] = "done",
                    ["ZYGGY_FAKE_CLAUDE_LINGER_MS"] = "20000",
                };
            },
            hooks: _hooks,
            extend: s => s.AddSingleton(new RunProgress(rateClock, enabled, configuration.Supervision.ProgressMinutes)));
    }

    // A job central → home-laptop for the project: queued in jobs/, or already claimed by the home laptop.
    private async Task<SeededJob> SeedJobAsync(bool claimed, CancellationToken ct)
    {
        var fields = new JobFields(_project.Path, TimeoutMinutes: 30, AllowedTools: ["Read"]);
        SeededJob job = await Bus.SeedSignedJobAsync(CliHarness.Central, CliHarness.HomeLaptop, TestKeys.Acme1, _harness.Store, "Read the README.\n", fields: fields, ct: ct);
        if (!claimed)
        {
            return job;
        }

        string to = BusPaths.EnvelopeFile(BusPaths.Claimed(CliHarness.Acme, CliHarness.HomeLaptop), job.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Bus.SenderDir, to))!);
        await Bus.RunGitAsync(Bus.SenderDir, ["mv", job.RelativePath, to], ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["commit", "-q", "-m", "acme claim " + job.Id.Value + " central→home-laptop"], ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["push", "-q", "origin", "main"], ct);
        return job with { RelativePath = to };
    }

    // A signed record of home-laptop for the job, created at the given time: 3 of 30 min, turn ~5 of 60, active at its creation.
    private async Task SeedRecordAsync(EnvelopeId job, DateTimeOffset created, CancellationToken ct)
    {
        created = DateTimeOffset.FromUnixTimeSeconds(created.ToUnixTimeSeconds());
        var header = new EnvelopeHeader(CliHarness.Acme, EnvelopeId.New(created), CliHarness.HomeLaptop, MachineName.Central, created, InReplyTo: job);
        var fields = new ProgressFields(1, created.AddMinutes(-3), 3, 30, 5, 60, created, 0);
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(Model.CreateProgress(header, fields), TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        string path = BusPaths.EnvelopeFile(ProgressFolder, header.Id);
        await Bus.SeedRawFileAsync(path, EnvelopeWriter.Serialize(signed.Envelope!), "acme progress " + header.Id.Value + " home-laptop→central", ct);
        await Bus.RunGitAsync(Bus.SenderDir, ["pull", "-q", "--rebase", "origin", "main"], ct);
    }

    private sealed record Observed(int FilesAfterFirst, int FilesAfterSecond, Model? Record, bool ReplacedInOneCommit, int StatusExit, string StatusOut);
}
