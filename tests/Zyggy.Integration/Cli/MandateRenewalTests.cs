using System.Globalization;
using System.Text;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Memory;
using Zyggy.Core.Registry;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 67 slice 11 (AC-15, BR-14) through the real verbs, real git and a bare bus: a mandate within 24 hours of its expiry is told once in
/// Central's frame; <c>zyggy mandate renew</c> publishes the successor with the same fields and <c>renews</c>, and revokes the old one in
/// the same commit; under the successor the allowance, the hourly cap and the per-step count include the old mandate's jobs (a rejected
/// one left out) and a job from before the renewal is continued; the renewal is refused with an open job, an open provisional decision,
/// a pause, no allowance left, after expiry and unattended.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MandateRenewalTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(T);

    private CliHarness _harness = null!;

    private string _central = null!;

    private Dictionary<string, string?> _health = null!;

    private int _sequence;

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        (_central, _health) = _harness.SupervisedCentral();
        var registry = new RegistryDocument(CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, T.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), registry.Serialize(), "seed: home-laptop registry", CancellationToken.None);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-15: a mandate 23 hours before its expiry is told once, with BR-14's line; the next pass tells nothing.
    [Fact]
    public async Task Pass_MandateWithinADayOfExpiry_ToldOnceWithItsLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId mandate = await SeedMandateAsync(T.AddHours(23), ct);
        await SeedReportAsync(mandate, ReportStatus.Done, "slice 1", T.AddHours(-3), ct);
        await PassAsync(ct);
        string first = await PromptAsync(ct);
        await PassAsync(ct);

        // Act
        string second = await PromptAsync(ct);

        // Assert
        new { First = first.Split('\n').Contains(ExpiringLine(mandate, 23, 1)), Second = second }
            .Should().BeEquivalentTo(new { First = true, Second = string.Empty }, first);
    }

    // AC-15: a mandate more than 24 hours from its expiry is not told.
    [Fact]
    public async Task Pass_MandateTwentyFiveHoursFromExpiry_NotTold()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedMandateAsync(T.AddHours(25), ct);
        await PassAsync(ct);

        // Act
        string frame = await PromptAsync(ct);

        // Assert
        frame.Should().NotContain("- mandate ");
    }

    // AC-15: renew publishes the successor with the same fields, the new expiry and renews, and moves the old one to revoked/.
    [Fact]
    public async Task Renew_ActiveMandate_SuccessorPublishedOldRevoked()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct, maxJobs: 7);
        Model granted = await _harness.ParseOnMainAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(CliHarness.Acme), EnvelopeId.Parse(old)), ct);
        DateTimeOffset renewedAt = _clock.GetUtcNow();

        // Act
        string successor = await RenewAsync(old, ct);

        // Assert
        Model renewed = await _harness.ParseOnMainAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(CliHarness.Acme), EnvelopeId.Parse(successor)), ct);
        Model revoked = await _harness.ParseOnMainAsync(BusPaths.EnvelopeFile(BusPaths.RevokedMandates(CliHarness.Acme), EnvelopeId.Parse(old)), ct);
        new { renewed.Mandate, Revoked = revoked.Header.Id.Value }.Should().BeEquivalentTo(new
        {
            Mandate = granted.Mandate! with { Expires = renewedAt.AddDays(7), Renews = EnvelopeId.Parse(old) },
            Revoked = old,
        });
    }

    // AC-15: the successor and the revoke are one commit.
    [Fact]
    public async Task Renew_ActiveMandate_OneCommit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        int before = await _harness.CommitCountOnMainAsync(ct);

        // Act
        await RenewAsync(old, ct);

        // Assert
        (await _harness.CommitCountOnMainAsync(ct)).Should().Be(before + 1);
    }

    // AC-15: the allowance counts the old mandate's jobs; a rejected one is left out, so one job is left of two.
    [Fact]
    public async Task Submit_UnderSuccessor_AllowanceCountsOldJobsRejectedLeftOut()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct, maxJobs: 2);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Done, "slice 1", T.AddHours(-3), ct);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Rejected, "slice 1", T.AddHours(-3), ct);
        string successor = await RenewAsync(old, ct);
        var (first, firstConsole) = await SubmitAsync(successor, "build", "slice 2", ct);
        first.Should().Be(0, firstConsole.Stderr);

        // Act
        var (exit, console) = await SubmitAsync(successor, "build", "slice 3", ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new
        {
            Exit = 3,
            Stderr = "zyggy: refused: mandate max_jobs: the mandate's 2 job(s) are used",
        });
    }

    // AC-15: the hourly cap counts the old mandate's jobs of the last hour: the job above the cap is refused.
    [Fact]
    public async Task Submit_UnderSuccessor_HourlyCapCountsOldJobs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct, perHour: 1);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Done, "slice 1", T.AddMinutes(-10), ct);
        string successor = await RenewAsync(old, ct);

        // Act
        var (exit, console) = await SubmitAsync(successor, "build", "slice 2", ct);

        // Assert
        console.Stderr.TrimEnd().Should().Be("zyggy: refused: mandate max_jobs_per_hour: the mandate allows 1 job(s) an hour", exit.ToString(CultureInfo.InvariantCulture));
    }

    // AC-15: the per-step count includes the old mandate's jobs of that step.
    [Fact]
    public async Task Submit_UnderSuccessor_StepCountIncludesOldJobs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct, perStep: 1);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Done, "slice 2", T.AddHours(-3), ct);
        string successor = await RenewAsync(old, ct);

        // Act
        var (_, console) = await SubmitAsync(successor, "build", "slice 2", ct);

        // Assert
        console.Stderr.Should().StartWith("zyggy: refused: mandate max_jobs_per_step: step 'slice 2' has had its 1 job(s)");
    }

    // AC-15: a job from before the renewal is continued under the successor.
    [Fact]
    public async Task Submit_UnderSuccessor_ContinuesAJobFromBeforeTheRenewal()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        EnvelopeId earlier = await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Done, "slice 2", T.AddHours(-3), ct);
        string successor = await RenewAsync(old, ct);

        // Act
        var (exit, console) = await RunAsync(["submit", "--to", "home-laptop", "--mandate", successor, "--kind", "build", "--step", "slice 2", "--continue", earlier.Value], ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
    }

    // AC-15: renew is refused while the old mandate has an open job.
    [Fact]
    public async Task Renew_WithOpenJob_Refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        var (submitted, submitting) = await SubmitAsync(old, "build", "slice 1", ct);
        submitted.Should().Be(0, submitting.Stderr);

        // Act
        var (exit, console) = await RenewRawAsync(old, ct);

        // Assert
        new { Exit = exit, Refused = console.Stderr.StartsWith("zyggy: refused: mandate: the mandate has an open job ", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 3, Refused = true }, console.Stderr);
    }

    // AC-15: renew is refused while a provisional decision of the old mandate is open.
    [Fact]
    public async Task Renew_WithOpenProvisionalDecision_Refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        await DecideProvisionallyAsync(old, ct);

        // Act
        var (exit, console) = await RenewRawAsync(old, ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new
        {
            Exit = 3,
            Stderr = "zyggy: refused: mandate: 1 provisional decision(s) wait for the owner: zyggy decisions --provisional",
        });
    }

    // AC-15: after the refused renewal, the kind that takes work to the default branch stays refused under the old mandate.
    [Fact]
    public async Task Submit_ReleaseUnderOldAfterRefusedRenewal_StillRefused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        await DecideProvisionallyAsync(old, ct);
        await RenewRawAsync(old, ct);

        // Act
        var (_, console) = await SubmitAsync(old, "release", "ship", ct);

        // Assert
        console.Stderr.TrimEnd().Should().Be("zyggy: refused: mandate provisional_open: 1 provisional decision(s) wait for the owner: zyggy decisions --provisional");
    }

    // AC-15: renew is refused while the old mandate is paused.
    [Fact]
    public async Task Renew_Paused_Refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Failed, "slice 1", T.AddHours(-3), ct);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Failed, "slice 1", T.AddHours(-3), ct);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Failed, "slice 1", T.AddHours(-3), ct);

        // Act
        var (_, console) = await RenewRawAsync(old, ct);

        // Assert
        console.Stderr.TrimEnd().Should().Be("zyggy: refused: mandate: the mandate is paused: resume it first");
    }

    // AC-15: renew is refused when the old mandate has no allowance left.
    [Fact]
    public async Task Renew_NoAllowanceLeft_Refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct, maxJobs: 1);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Done, "slice 1", T.AddHours(-3), ct);

        // Act
        var (_, console) = await RenewRawAsync(old, ct);

        // Assert
        console.Stderr.TrimEnd().Should().Be("zyggy: refused: mandate: the mandate's 1 job(s) are used: grant a new one");
    }

    // AC-15: renew after expiry is refused with the edge case's message.
    [Fact]
    public async Task Renew_AfterExpiry_Refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        _clock.Advance(TimeSpan.FromDays(4));

        // Act
        var (_, console) = await RenewRawAsync(old, ct);

        // Assert
        console.Stderr.TrimEnd().Should().Be("zyggy: refused: mandate: the mandate expired: grant a new one");
    }

    // AC-15: renew from a job or a supervisor run is refused and writes nothing.
    [Fact]
    public async Task Renew_Unattended_RefusedNothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        int before = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await RunAsync(["mandate", "renew", old, "--expires", "7d"], new Dictionary<string, string?>(_health) { ["ZYGGY_HOOKS"] = "off" }, ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd(), Commits = await _harness.CommitCountOnMainAsync(ct) }.Should().BeEquivalentTo(new
        {
            Exit = 3,
            Stderr = "zyggy: refused: a mandate is renewed only in an attended session",
            Commits = before,
        });
    }

    // AC-15: a renewal of a renewal still counts the first mandate's jobs: renews is followed back through every predecessor.
    [Fact]
    public async Task Submit_UnderSecondSuccessor_AllowanceCountsTheFirstMandatesJobs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string first = await GrantAsync(ct, maxJobs: 2);
        await SeedReportAsync(EnvelopeId.Parse(first), ReportStatus.Done, "slice 1", T.AddHours(-3), ct);
        string second = await RenewAsync(first, ct);
        await SeedReportAsync(EnvelopeId.Parse(second), ReportStatus.Done, "slice 2", T.AddHours(-2), ct);

        // Act
        var (_, console) = await RenewRawAsync(second, ct);

        // Assert
        console.Stderr.TrimEnd().Should().Be("zyggy: refused: mandate: the mandate's 2 job(s) are used: grant a new one");
    }

    // AC-15: three generations: the third counts the first mandate's job, read through the revoked second's renews.
    [Fact]
    public async Task Renew_ThirdGeneration_AllowanceCountsTheFirstMandatesJobs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string first = await GrantAsync(ct, maxJobs: 2);
        await SeedReportAsync(EnvelopeId.Parse(first), ReportStatus.Done, "slice 1", T.AddHours(-3), ct);
        string second = await RenewAsync(first, ct);
        string third = await RenewAsync(second, ct);
        await SeedReportAsync(EnvelopeId.Parse(third), ReportStatus.Done, "slice 2", T.AddHours(-2), ct);

        // Act
        var (_, console) = await RenewRawAsync(third, ct);

        // Assert
        console.Stderr.TrimEnd().Should().Be("zyggy: refused: mandate: the mandate's 2 job(s) are used: grant a new one");
    }

    // AC-15: the owner's resume of the old mandate carries to the successor: it is not paused.
    [Fact]
    public async Task Submit_UnderSuccessorAfterResumeOfOld_Accepted()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Failed, "slice 1", T.AddHours(-3), ct);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Failed, "slice 1", T.AddHours(-3), ct);
        await SeedReportAsync(EnvelopeId.Parse(old), ReportStatus.Failed, "slice 1", T.AddHours(-3), ct);
        var (resumed, resuming) = await RunAsync(["mandate", "resume", old], ct: ct);
        resumed.Should().Be(0, resuming.Stderr);
        _clock.Advance(TimeSpan.FromSeconds(10));
        string successor = await RenewAsync(old, ct);

        // Act
        var (exit, console) = await SubmitAsync(successor, "build", "slice 2", ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
    }

    // AC-15: at the moment of expiry the mandate is expired: renew is refused.
    [Fact]
    public async Task Renew_AtTheMomentOfExpiry_Refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        _clock.Advance(TimeSpan.FromDays(3) - TimeSpan.FromSeconds(10));

        // Act
        var (_, console) = await RenewRawAsync(old, ct);

        // Assert
        console.Stderr.TrimEnd().Should().Be("zyggy: refused: mandate: the mandate expired: grant a new one");
    }

    // AC-15: a mandate already renewed (revoked) is not renewed again.
    [Fact]
    public async Task Renew_RevokedMandate_NotFound()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        await RenewAsync(old, ct);

        // Act
        var (exit, console) = await RenewRawAsync(old, ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new { Exit = 1, Stderr = "zyggy: mandate renew: no live mandate " + old });
    }

    // AC-15: the open job is named in the refusal.
    [Fact]
    public async Task Renew_WithOpenJob_RefusalNamesTheJob()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        var (_, submitting) = await SubmitAsync(old, "build", "slice 1", ct);
        string job = submitting.Stdout.Split(' ', 3)[1].Trim();

        // Act
        var (_, console) = await RenewRawAsync(old, ct);

        // Assert
        console.Stderr.TrimEnd().Should().Be("zyggy: refused: mandate: the mandate has an open job " + job + ": renew when it has reported", submitting.Stdout);
    }

    // The renew verb: --expires that is not a time is refused and nothing is written; without --expires it is a usage error.
    // Security review of part 2: a renewal never widens the mandate's time either — more than 7 days ahead, or not after now, is refused.
    [Theory]
    [InlineData("soon", 3, "zyggy: refused: expires: give a UTC timestamp (yyyy-MM-ddTHH:mm:ssZ) or a duration such as 3d or 36h")]
    [InlineData("8d", 3, "zyggy: refused: expires: breaks its rule")]
    [InlineData("2020-01-01T00:00:00Z", 3, "zyggy: refused: expires: breaks its rule")]
    [InlineData(null, 2, "Option '--expires' is required.")]
    public async Task Renew_ExpiresMissingOrNotATime_RefusedNothingWritten(string? expires, int code, string? message)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string old = await GrantAsync(ct);
        int before = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await RunAsync(expires is null ? ["mandate", "renew", old] : ["mandate", "renew", old, "--expires", expires], ct: ct);

        // Assert
        new { Exit = exit, Message = message is null || console.Stderr.TrimEnd() == message, Commits = await _harness.CommitCountOnMainAsync(ct) }
            .Should().BeEquivalentTo(new { Exit = code, Message = true, Commits = before }, console.Stderr);
    }

    private static string ExpiringLine(EnvelopeId mandate, int hours, int used) =>
        "- mandate " + mandate.Value + " (shop on home-laptop) expires in " + hours.ToString(CultureInfo.InvariantCulture) + " h, "
        + used.ToString(CultureInfo.InvariantCulture) + " of 5 jobs used: zyggy mandate renew " + mandate.Value + " --expires 7d";

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private Task<(int Exit, VerbConsole Console)> RunAsync(string[] args, Dictionary<string, string?>? extra = null, CancellationToken ct = default) =>
        _harness.RunAsync(args, _central, extraEnvironment: extra ?? _health, more: Clock, ct: ct);

    private Task<(int Exit, VerbConsole Console)> SubmitAsync(string mandate, string kind, string step, CancellationToken ct) =>
        RunAsync(["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", kind, "--step", step], ct: ct);

    private Task<(int Exit, VerbConsole Console)> RenewRawAsync(string mandate, CancellationToken ct) =>
        RunAsync(["mandate", "renew", mandate, "--expires", "7d"], ct: ct);

    private async Task<string> RenewAsync(string mandate, CancellationToken ct)
    {
        var (exit, console) = await RenewRawAsync(mandate, ct);
        exit.Should().Be(0, console.Stderr);
        _clock.Advance(TimeSpan.FromSeconds(10));
        return console.Stdout.Split(' ', 3)[1].Trim();
    }

    private async Task DecideProvisionallyAsync(string mandate, CancellationToken ct)
    {
        var (exit, console) = await RunAsync(
            [
                "decide", "--reply-to", mandate, "--kind", "answer", "--basis", "reported", "--mandate", mandate, "--provisional",
                "--undo", "zyggy decide --kind correct: one table per day", "One table per tenant.",
            ],
            new Dictionary<string, string?>(_health) { ["ZYGGY_HOOKS"] = "off" },
            ct);
        exit.Should().Be(0, console.Stderr);
        _clock.Advance(TimeSpan.FromSeconds(10));
    }

    private async Task<string> GrantAsync(CancellationToken ct, int maxJobs = 20, int perHour = 30, int perStep = 8)
    {
        var (exit, console) = await RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", "_specs/12-booking-pool.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
                "--allowed-tools", "Read,Edit", "--grant", "accept", "--grant", "release",
                "--max-jobs", maxJobs.ToString(CultureInfo.InvariantCulture),
                "--max-jobs-per-step", perStep.ToString(CultureInfo.InvariantCulture),
                "--max-jobs-per-hour", perHour.ToString(CultureInfo.InvariantCulture), "--expires", "3d",
            ],
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        _clock.Advance(TimeSpan.FromSeconds(10));
        return console.Stdout.Split(' ', 3)[1];
    }

    // A report from home-laptop under the mandate for a job created at `jobCreated` (no job file: the job has reported); the model ran.
    private async Task<EnvelopeId> SeedReportAsync(EnvelopeId mandate, ReportStatus status, string step, DateTimeOffset jobCreated, CancellationToken ct)
    {
        EnvelopeId job = EnvelopeId.New(jobCreated.AddMilliseconds(++_sequence));
        var fields = new ReportFields(status, status == ReportStatus.Done ? null : "timeout", NumTurns: 3, Model: "claude-test", Mandate: mandate, Step: step, JobType: "build");
        await _harness.Bus.SeedSignedReportAsync(CliHarness.HomeLaptop, CliHarness.Central, job, TestKeys.Acme1, _harness.Store, "The step ran.\n", created: jobCreated.AddMinutes(5).AddMilliseconds(_sequence), fields: fields, ct: ct);
        return job;
    }

    // A mandate signed straight onto the bus, granted two hours ago, with `expires` as given (the expiry tests' clock starts near it).
    private async Task<EnvelopeId> SeedMandateAsync(DateTimeOffset expires, CancellationToken ct)
    {
        DateTimeOffset granted = T.AddHours(-2);
        EnvelopeId id = EnvelopeId.New(granted);
        var fields = new MandateFields("shop", "Build the shop", ["Read", "Edit"], 5, expires, Spec: "_specs/12-shop.md", SpecCommit: "0123456789abcdef0123456789abcdef01234567");
        Model mandate = Model.CreateMandate(new EnvelopeHeader(CliHarness.Acme, id, CliHarness.Central, CliHarness.HomeLaptop, granted), fields);
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(mandate, TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(CliHarness.Acme), id), EnvelopeWriter.Serialize(signed.Envelope!), "acme mandate " + id.Value + " central→home-laptop", ct);
        return id;
    }

    // One supervisor pass of a freshly composed Central node: the production composition read from Central's node.json.
    private async Task PassAsync(CancellationToken ct)
    {
        NodeConfigurationResult read = NodeConfigurationReader.Read(_harness.CentralNodeJson);
        read.IsOk.Should().BeTrue(read.ToString());
        var services = new ServiceCollection().AddNodeServices(read.Configuration!);
        services.AddSupervisorWake();
        services.AddSecretPatterns(new Dictionary<string, string?> { ["ZYGGY_SECRET_PATTERNS"] = CliHarness.PatternsPath }).Should().BeNull();
        _harness.Configure(services);
        services.AddSingleton<TimeProvider>(_clock);
        await using ServiceProvider central = services.BuildServiceProvider();
        await central.GetRequiredService<SupervisorWake>().RunAsync(ct);
    }

    // `zyggy work --hook prompt` on Central: the added context, or empty when nothing was printed.
    private async Task<string> PromptAsync(CancellationToken ct)
    {
        string session = _harness.Scratch.File("desk");
        Directory.CreateDirectory(session);
        var (exit, console) = await _harness.RunAsync(["work", "--hook", "prompt"], _harness.CentralNodeJson, stdin: HookJson.Prompt(cwd: session), more: Clock, ct: ct);
        exit.Should().Be(0, console.Stderr);
        if (console.Stdout.Length == 0)
        {
            return string.Empty;
        }

        using JsonDocument answer = JsonDocument.Parse(console.Stdout);
        return answer.RootElement.GetProperty("hookSpecificOutput").GetProperty("additionalContext").GetString()!;
    }
}
