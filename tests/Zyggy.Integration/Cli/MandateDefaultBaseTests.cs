using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 64 slice 3 (AC-7) through the real verbs, real git and a bare bus: <c>zyggy submit --mandate … --kind build --step s1</c> without
/// <c>--base</c> takes the mandate's one branch as the job's <c>base</c> and says so; a mandate without branches gives no <c>base</c>; a
/// mandate with two is refused with nothing on the bus; a session task and a <c>--continue</c> job get no default.
/// </summary>
public sealed class MandateDefaultBaseTests : IAsyncLifetime
{
    private const string First = "feature/x";

    private const string Second = "feature/y";

    private static readonly DateTimeOffset T = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] SessionsFlag = ["--sessions"];

    private readonly FakeTimeProvider _clock = new(T);

    private CliHarness _harness = null!;

    private string _centralJson = null!;

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _centralJson = _harness.WriteNodeJson(CliHarness.Central, _harness.Bus.SenderDir, "central");
        var registry = new RegistryDocument(CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, T.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), registry.Serialize(), "seed: home-laptop registry", CancellationToken.None);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-7: one branch: the job carries it as base and stdout says it is the mandate's branch.
    [Fact]
    public async Task SubmitMandate_OneBranchNoBase_JobCarriesTheBranch_StdoutSaysTheMandatesBranch()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync([First], ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate, [], ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Model job = await _harness.ParseOnMainAsync(PathFrom(console.Stdout), ct);
        new { job.Job!.Base, Line = console.Stdout.Split('\n').Contains("  base: " + First + " (the mandate's branch)") }
            .Should().BeEquivalentTo(new { Base = (string?)First, Line = true }, console.Stdout);
    }

    // AC-7: no branch: the job carries no base, and stdout has no base line.
    [Fact]
    public async Task SubmitMandate_NoBranchNoBase_JobWithoutBase()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync([], ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate, [], ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Model job = await _harness.ParseOnMainAsync(PathFrom(console.Stdout), ct);
        new { job.Job!.Base, BaseLine = console.Stdout.Contains("  base: ", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Base = (string?)null, BaseLine = false }, console.Stdout);
    }

    // AC-7: two branches and no --base: refused, exit 3, the refusal names the branches; nothing reaches the bus.
    [Fact]
    public async Task SubmitMandate_TwoBranchesNoBase_ExitThree_RefusalLine_NoBusCommit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync([First, Second], ct);
        int commits = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate, [], ct);

        // Assert
        new { Exit = exit, console.Stderr, Commits = await _harness.CommitCountOnMainAsync(ct) }
            .Should().BeEquivalentTo(
                new
                {
                    Exit = 3,
                    Stderr = "zyggy: refused: mandate branches: the mandate has 2 branches, give --base, one of " + First + ", " + Second + "\n",
                    Commits = commits,
                },
                console.Stdout);
    }

    // AC-7: a session task takes no default base.
    [Fact]
    public async Task SubmitMandate_OneBranchSession_JobWithoutBase()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync([First], ct, sessions: true);

        // Act
        var (exit, console) = await SubmitAsync(mandate, ["--session"], ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Model job = await _harness.ParseOnMainAsync(PathFrom(console.Stdout), ct);
        new { job.Job!.Base, job.Job.Deliver, BaseLine = console.Stdout.Contains("  base: ", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Base = (string?)null, Deliver = JobDelivery.Session, BaseLine = false }, console.Stdout);
    }

    // AC-7: a --continue job starts from the continued job's branch and takes no default base.
    [Fact]
    public async Task SubmitMandate_OneBranchContinue_JobWithoutBase()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync([First], ct);
        // the earlier job is a verify: a second open build of the step would be refused as a second driver (spec 67, BR-8)
        var (firstExit, first) = await SubmitAsync(mandate, [], ct, kind: "verify");
        firstExit.Should().Be(0, first.Stderr);
        string earlier = first.Stdout.Split(' ', 3)[1];

        // Act
        var (exit, console) = await SubmitAsync(mandate, ["--continue", earlier], ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Model job = await _harness.ParseOnMainAsync(PathFrom(console.Stdout), ct);
        new { job.Job!.Base, Continue = job.Job.Continue?.Value, BaseLine = console.Stdout.Contains("  base: ", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Base = (string?)null, Continue = earlier, BaseLine = false }, console.Stdout);
    }

    private static string PathFrom(string stdout) => stdout.Split('(', ')')[1];

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private Task<(int Exit, VerbConsole Console)> SubmitAsync(string mandate, string[] more, CancellationToken ct, string kind = "build") =>
        _harness.RunAsync(["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", kind, "--step", "s1", .. more], _centralJson, more: Clock, ct: ct);

    private async Task<string> GrantAsync(string[] branches, CancellationToken ct, bool sessions = false)
    {
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral(); // spec 63 slice 3: a grant needs a supervisor that can run
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", "_specs/12-booking-pool.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
                .. branches.SelectMany(b => new[] { "--branch", b }),
                "--allowed-tools", "Read,Edit,Bash(dotnet test *)", "--max-jobs", "5", "--expires", "3d",
                .. sessions ? SessionsFlag : [],
            ],
            central,
            extraEnvironment: health,
            more: Clock,
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1];
    }
}
