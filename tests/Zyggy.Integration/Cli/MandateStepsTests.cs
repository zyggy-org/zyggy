using System.Text;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs.Hook;
using Zyggy.Core.Registry;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 70 slice 8 (AC-8) through the real verb, real git and a bare bus: <c>zyggy mandate steps &lt;id&gt;</c> prints one line per step
/// with its jobs per kind, rework, timeouts, cost, minutes and interventions, then a total, and the count of decisions without a writer.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MandateStepsTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(T);

    private CliHarness _harness = null!;

    private string _centralJson = null!;

    private EnvelopeId _mandate = null!;

    private int _sequence;

    public async ValueTask InitializeAsync()
    {
        var ct = CancellationToken.None;
        _harness = await CliHarness.CreateAsync(ct);
        _centralJson = _harness.WriteNodeJson(CliHarness.Central, _harness.Bus.SenderDir, "central");
        var registry = new RegistryDocument(CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, T.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), registry.Serialize(), "seed: home-laptop registry", ct);
        _mandate = EnvelopeId.Parse(await GrantAsync(ct));

        // Step s1: build, prove, verify, all done; an older decision without a writer, then a session's accept without --step on the verify.
        EnvelopeId build1 = await ReportAsync("s1", "build", ReportStatus.Done, null, 1.25m, 600, ct);
        await ReportAsync("s1", "prove", ReportStatus.Done, null, 0.50m, 300, ct);
        EnvelopeId verify1 = await ReportAsync("s1", "verify", ReportStatus.Done, null, 0.25m, 120, ct);
        await DecisionAsync(build1, DecisionKind.Next, null, null, ct);
        await DecisionAsync(verify1, DecisionKind.Accept, null, DecisionAuthor.Session, ct);

        // Step s2: a build that timed out without cost, a correct; a session's decision with step s2 on the mandate.
        await ReportAsync("s2", "build", ReportStatus.Timeout, "timeout", null, 7200, ct);
        await ReportAsync("s2", "correct", ReportStatus.Done, null, 2.00m, 900, ct);
        await DecisionAsync(_mandate, DecisionKind.Next, "s2", DecisionAuthor.Session, ct);

        // A session's decision with neither step nor a step's report: no step's intervention.
        await DecisionAsync(_mandate, DecisionKind.Next, null, DecisionAuthor.Session, ct);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-8: each step's line with counts, sums and state, the total, and the decisions without a writer.
    [Fact]
    public async Task MandateSteps_TwoStepsRunThrough_PrintsEachStepTheTotalAndTheUnwrittenCount()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string expected =
            "s1  accepted  jobs 3/8 (build 1, prove 1, verify 1, correct 0)  rework 0  timeouts 0  cost 2.00 USD  17 min  interventions 1\n"
            + "s2  open  jobs 2/8 (build 1, prove 0, verify 0, correct 1)  rework 1  timeouts 1  cost 2.00 USD, 1 job(s) without cost  135 min  interventions 1\n"
            + "total  jobs 5/20  rework 1  timeouts 1  cost 4.00 USD, 1 job(s) without cost  152 min  interventions 2\n"
            + "decisions without a writer: 1\n";

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "steps", _mandate.Value], _centralJson, more: Clock, ct: ct);

        // Assert
        new { Exit = exit, Stdout = console.Stdout.Replace("\r\n", "\n", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 0, Stdout = expected }, console.Stderr);
    }

    // AC-8: an id no mandate has gives the not-found line.
    [Fact]
    public async Task MandateSteps_UnknownMandate_NotFound()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string unknown = EnvelopeId.New(T.AddDays(-1)).Value;

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "steps", unknown], _centralJson, more: Clock, ct: ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }
            .Should().BeEquivalentTo(new { Exit = 1, Stderr = "zyggy: mandate steps: no mandate " + unknown + " on the bus" });
    }

    // AC-8: an id that is no ULID is a usage error.
    [Fact]
    public async Task MandateSteps_IdNotAUlid_UsageError()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "steps", "nope"], _centralJson, more: Clock, ct: ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }
            .Should().BeEquivalentTo(new { Exit = 2, Stderr = "zyggy: mandate steps: the id must be a ULID" });
    }

    // AC-8: a mandate file that does not verify is named as such, nothing summed.
    [Fact]
    public async Task MandateSteps_MandateFileDoesNotVerify_NotFound()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        EnvelopeId forged = EnvelopeId.New(T.AddDays(-2));
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(CliHarness.Acme), forged), Encoding.UTF8.GetBytes("not an envelope\n"), "seed: forged mandate", ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "steps", forged.Value], _centralJson, more: Clock, ct: ct);

        // Assert
        new { Exit = exit, Stdout = console.Stdout, Stderr = console.Stderr.TrimEnd() }
            .Should().BeEquivalentTo(new { Exit = 1, Stdout = string.Empty, Stderr = "zyggy: mandate steps: the mandate " + forged.Value + " does not verify" });
    }

    // AC-8: a node.json that is not there: nothing is read, nothing printed on stdout.
    [Fact]
    public async Task MandateSteps_NoConfiguration_ConfigurationError()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string missing = _harness.Scratch.File("missing-node.json");

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "steps", _mandate.Value], missing, more: Clock, ct: ct);

        // Assert
        new { Exit = exit, Stdout = console.Stdout }.Should().BeEquivalentTo(new { Exit = 3, Stdout = string.Empty }, console.Stderr);
    }

    // AC-8: a bus.localPath that is not a git repository: the configuration error, nothing summed.
    [Fact]
    public async Task MandateSteps_LocalPathNotARepository_ConfigurationError()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string notARepo = _harness.Scratch.File("not-a-repo");
        Directory.CreateDirectory(notARepo);
        string nodeJson = _harness.WriteNodeJson(CliHarness.Central, notARepo, "central-norepo");

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "steps", _mandate.Value], nodeJson, more: Clock, ct: ct);

        // Assert
        new { Exit = exit, Stdout = console.Stdout, Stderr = console.Stderr }
            .Should().BeEquivalentTo(new { Exit = 3, Stdout = string.Empty, Stderr = "zyggy: configuration error: bus.localPath is not a git repository\n" });
    }

    // AC-8: the bus cannot be pulled: one line says so and the checkout as it is is summed.
    [Fact]
    public async Task MandateSteps_PullFails_SaysSoAndSumsTheCheckout()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await _harness.Bus.RunGitAsync(_harness.Bus.SenderDir, ["remote", "set-url", "origin", _harness.Scratch.File("no-such-remote")], ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "steps", _mandate.Value], _centralJson, more: Clock, ct: ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.Replace("\r\n", "\n", StringComparison.Ordinal), Total = console.Stdout.Contains("total  jobs 5/20", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Exit = 0, Stderr = "zyggy: mandate steps: bus not pulled, showing the checkout as it is\n", Total = true });
    }

    // AC-8: another zyggy process holds the checkout's write lock for the whole wait: a configuration error, nothing summed.
    [Fact]
    public async Task MandateSteps_CheckoutLockedThroughout_ConfigurationError()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using IDisposable? held = await BusCheckoutLock.AcquireAsync(_harness.Bus.SenderDir, BusCheckoutLock.WriteLockName, TimeSpan.FromSeconds(1), TimeProvider.System, ct);

        // Act
        var (exit, console) = await DriveAsync(_harness.RunAsync(["mandate", "steps", _mandate.Value], _centralJson, more: Clock, ct: ct), ct);

        // Assert
        new { Held = held is not null, Exit = exit, Stdout = console.Stdout, Stderr = console.Stderr.Replace("\r\n", "\n", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new
            {
                Held = true,
                Exit = 3,
                Stdout = string.Empty,
                Stderr = "zyggy: mandate steps: bus not pulled, showing the checkout as it is\nzyggy: configuration error: the bus checkout is busy: another zyggy process held its lock\n",
            });
    }

    // AC-8: a supervisor run may call the verb: its fixed tool list allows it through the job hook's own policy.
    [Fact]
    public void SupervisorTools_MandateSteps_AllowedByTheHook()
    {
        // Arrange
        var policy = new JobHookPolicy(Path.GetTempPath(), SupervisorWake.Tools, ignoreCase: false);
        using JsonDocument input = JsonDocument.Parse("{\"command\":\"zyggy mandate steps " + _mandate.Value + "\"}");

        // Act
        HookDecision decision = policy.Decide("Bash", input.RootElement, null);

        // Assert
        decision.Allowed.Should().BeTrue(decision.ToString());
    }

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    // Moves the fake clock in steps of 10 seconds until the verb ends, so every lock wait runs out; at most 2 minutes of real time.
    private async Task<(int Exit, VerbConsole Console)> DriveAsync(Task<(int Exit, VerbConsole Console)> running, CancellationToken ct)
    {
        DateTimeOffset giveUp = DateTimeOffset.UtcNow.AddMinutes(2);
        while (!running.IsCompleted && DateTimeOffset.UtcNow < giveUp)
        {
            _clock.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }

        return await running;
    }

    private DateTimeOffset Next() => T.AddHours(-3).AddMinutes(++_sequence);

    private async Task<EnvelopeId> ReportAsync(string step, string jobType, ReportStatus status, string? reason, decimal? cost, int seconds, CancellationToken ct)
    {
        DateTimeOffset at = Next();
        var fields = new ReportFields(
            status, status == ReportStatus.Done ? null : reason ?? "claude_error", DurationSeconds: seconds, CostUsd: cost, NumTurns: 5, Model: "claude-test", Mandate: _mandate, Step: step, JobType: jobType);
        SeededJob report = await _harness.Bus.SeedSignedReportAsync(
            CliHarness.HomeLaptop, CliHarness.Central, EnvelopeId.New(at.AddSeconds(-30)), TestKeys.Acme1, _harness.Store, "## REPORT\nsummary: ok\n", created: at, fields: fields, ct: ct);
        return report.Id;
    }

    private async Task DecisionAsync(EnvelopeId inReplyTo, DecisionKind kind, string? step, DecisionAuthor? by, CancellationToken ct)
    {
        DateTimeOffset at = Next();
        var header = new EnvelopeHeader(CliHarness.Acme, EnvelopeId.New(at), CliHarness.Central, CliHarness.HomeLaptop, at, InReplyTo: inReplyTo);
        var fields = new DecisionFields(kind, DecisionBasis.Verified, "nothing to undo", _mandate, Step: step) { By = by };
        Model decision = Model.CreateDecision(header, fields, Encoding.UTF8.GetBytes("Decided.\n"));
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(decision, TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        await _harness.Bus.SeedRawFileAsync(
            BusPaths.EnvelopeFile(BusPaths.Decisions(CliHarness.Acme, CliHarness.Central), header.Id), EnvelopeWriter.Serialize(signed.Envelope!), "seed: " + header.Id.Value, ct);
    }

    private async Task<string> GrantAsync(CancellationToken ct)
    {
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral();
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", "_specs/12-booking-pool.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
                "--allowed-tools", "Read,Edit", "--max-jobs", "20", "--max-jobs-per-step", "8", "--expires", "3d",
            ],
            central,
            extraEnvironment: health,
            more: Clock,
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1];
    }
}
