using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Registry;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 67 slice 9 (AC-12, AC-13, BR-12) through the real verbs, real git and a bare bus: a provisional decision is signed with the
/// flag and listed; while it is open a release under its mandate is refused and other kinds are not; an unattended accept or correct
/// is refused and changes nothing; the owner's attended accept closes it; his attended correct pauses the mandate until his resume.
/// </summary>
public sealed class ProvisionalDecisionTests : IAsyncLifetime
{
    private const string ProvisionalOpen = "zyggy: refused: mandate provisional_open: 1 provisional decision(s) wait for the owner: zyggy decisions --provisional";

    private static readonly DateTimeOffset T = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(T);

    private CliHarness _harness = null!;

    private string _central = null!;

    private Dictionary<string, string?> _health = null!;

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

    // AC-12: the provisional decision is signed with the flag and is the one entry of the approval list, with its undo line.
    [Fact]
    public async Task Decisions_Provisional_ListsTheOpenDecisionWithItsUndo()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        string decision = await DecideProvisionallyAsync(mandate, ct);

        // Act
        var (exit, console) = await RunAsync(["decisions", "--provisional"], ct: ct);

        // Assert
        new { Exit = exit, Lines = console.Stdout.Split('\n').Skip(1).Take(3).ToArray() }.Should().BeEquivalentTo(new
        {
            Exit = 0,
            Lines = new[]
            {
                "  taken: One table per tenant.",
                "  undo: zyggy decide --kind correct: one table per day",
                "  stands unless you revert it: zyggy decide --reply-to " + decision + " --kind accept|correct",
            },
        });
    }

    // AC-12: the decision on the bus carries provisional: true, and the full record marks it.
    [Fact]
    public async Task Decisions_All_MarksTheProvisionalDecision()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        string decision = await DecideProvisionallyAsync(mandate, ct);

        // Act
        var (_, console) = await RunAsync(["decisions"], ct: ct);

        // Assert
        console.Stdout.Split('\n').Single(l => l.StartsWith(decision, StringComparison.Ordinal)).Should().EndWith("  (provisional)  by run"); // spec 70, BR-6: the writer follows the mark
    }

    private const string ProvisionalUsage = "zyggy: decide: --provisional needs --kind answer, correct or next, --undo and --mandate";

    private const string DecideUsage = "zyggy: decide: give --reply-to <id>, --kind, --basis, --undo <line> and the text; --kind answer|accept|correct|next|stop|escalate|refuse|resume, --basis verified|reported";

    // AC-12: --provisional with another kind, without --undo or without --mandate is refused by exit code and message.
    [Theory]
    [InlineData("accept", true, true, ProvisionalUsage)]
    [InlineData("escalate", true, true, ProvisionalUsage)]
    [InlineData("answer", false, true, DecideUsage)]
    [InlineData("answer", true, false, ProvisionalUsage)]
    public async Task Decide_ProvisionalOutsideItsRule_RefusedWithUsage(string kind, bool withUndo, bool withMandate, string message)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);

        // Act
        var (exit, console) = await RunAsync(ProvisionalArgs(mandate, kind, withUndo, withMandate), ct: ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new { Exit = 2, Stderr = message });
    }

    // AC-12: a refused --provisional writes nothing: the approval list stays empty.
    [Theory]
    [InlineData("accept", true, true)]
    [InlineData("escalate", true, true)]
    [InlineData("answer", false, true)]
    [InlineData("answer", true, false)]
    public async Task Decide_ProvisionalOutsideItsRule_WritesNothing(string kind, bool withUndo, bool withMandate)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        await RunAsync(ProvisionalArgs(mandate, kind, withUndo, withMandate), ct: ct);

        // Act
        var (_, console) = await RunAsync(["decisions", "--provisional"], ct: ct);

        // Assert
        console.Stdout.Should().Be("no provisional decisions wait for you\n");
    }

    // AC-13: with an open provisional decision a release under the mandate is refused with BR-12's message.
    [Fact]
    public async Task Submit_ReleaseWhileProvisionalOpen_Refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        await DecideProvisionallyAsync(mandate, ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate, "release", "ship", ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new { Exit = 3, Stderr = ProvisionalOpen });
    }

    // AC-13: other kinds go on while the decision is open.
    [Fact]
    public async Task Submit_BuildWhileProvisionalOpen_Accepted()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        await DecideProvisionallyAsync(mandate, ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate, "build", "slice 3", ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
    }

    // AC-12: an accept or correct from a job or a supervisor run (ZYGGY_HOOKS=off) is refused.
    [Theory]
    [InlineData("accept")]
    [InlineData("correct")]
    public async Task Decide_UnattendedCloseOfProvisional_Refused(string kind)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        string decision = await DecideProvisionallyAsync(mandate, ct);

        // Act
        var (exit, console) = await CloseAsync(decision, kind, attended: false, ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new
        {
            Exit = 5,
            Stderr = "zyggy: refused: a provisional decision is closed only in an attended session",
        });
    }

    // AC-13: after an unattended accept was tried, the decision stays open and a release stays refused.
    [Fact]
    public async Task Submit_ReleaseAfterUnattendedAccept_StillRefused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        string decision = await DecideProvisionallyAsync(mandate, ct);
        await CloseAsync(decision, "accept", attended: false, ct);

        // Act
        var (_, console) = await SubmitAsync(mandate, "release", "ship", ct);

        // Assert
        console.Stderr.TrimEnd().Should().Be(ProvisionalOpen);
    }

    // AC-12, AC-13: the owner's attended accept closes the decision: the list is empty and a release passes.
    [Fact]
    public async Task Submit_ReleaseAfterOwnerAccept_Accepted()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        string decision = await DecideProvisionallyAsync(mandate, ct);
        var (closed, closing) = await CloseAsync(decision, "accept", attended: true, ct);
        closed.Should().Be(0, closing.Stderr);

        // Act
        var (exit, console) = await SubmitAsync(mandate, "release", "ship", ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
    }

    // AC-12: after the owner's accept the approval list is empty.
    [Fact]
    public async Task Decisions_ProvisionalAfterOwnerAccept_Empty()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        string decision = await DecideProvisionallyAsync(mandate, ct);
        await CloseAsync(decision, "accept", attended: true, ct);

        // Act
        var (_, console) = await RunAsync(["decisions", "--provisional"], ct: ct);

        // Assert
        console.Stdout.Should().Be("no provisional decisions wait for you\n");
    }

    // AC-12: a provisional decision is closed only with accept or correct, even attended.
    [Fact]
    public async Task Decide_AttendedNextOnProvisional_Refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        string decision = await DecideProvisionallyAsync(mandate, ct);

        // Act
        var (exit, console) = await CloseAsync(decision, "next", attended: true, ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new
        {
            Exit = 2,
            Stderr = "zyggy: decide: a provisional decision is closed with --kind accept or reverted with --kind correct",
        });
    }

    // AC-12: after the owner's revert every submit under the mandate is refused as paused.
    [Fact]
    public async Task Submit_AfterOwnerRevert_RefusedAsPaused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        string decision = await DecideProvisionallyAsync(mandate, ct);
        var (closed, closing) = await CloseAsync(decision, "correct", attended: true, ct);
        closed.Should().Be(0, closing.Stderr);

        // Act
        var (exit, console) = await SubmitAsync(mandate, "build", "slice 3", ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd() }.Should().BeEquivalentTo(new
        {
            Exit = 3,
            Stderr = "zyggy: refused: mandate paused: paused after the owner reverted a provisional decision",
        });
    }

    // AC-12: the owner's resume lifts the pause of a revert.
    [Fact]
    public async Task Submit_AfterRevertAndResume_Accepted()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        string decision = await DecideProvisionallyAsync(mandate, ct);
        await CloseAsync(decision, "correct", attended: true, ct);
        _clock.Advance(TimeSpan.FromMinutes(1));
        var (resumed, resuming) = await RunAsync(["mandate", "resume", mandate], ct: ct);
        resumed.Should().Be(0, resuming.Stderr);

        // Act
        var (exit, console) = await SubmitAsync(mandate, "build", "slice 3", ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
    }

    private static string[] ProvisionalArgs(string mandate, string kind, bool withUndo, bool withMandate) =>
    [
        "decide", "--reply-to", mandate, "--kind", kind, "--basis", "reported", "--provisional",
        .. withMandate ? new[] { "--mandate", mandate } : [],
        .. withUndo ? new[] { "--undo", "revert it" } : [],
        "One table per tenant.",
    ];

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private Task<(int Exit, VerbConsole Console)> RunAsync(string[] args, Dictionary<string, string?>? extra = null, CancellationToken ct = default) =>
        _harness.RunAsync(args, _central, extraEnvironment: extra ?? _health, more: Clock, ct: ct);

    private Task<(int Exit, VerbConsole Console)> SubmitAsync(string mandate, string kind, string step, CancellationToken ct) =>
        RunAsync(["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", kind, "--step", step], ct: ct);

    private Task<(int Exit, VerbConsole Console)> CloseAsync(string decision, string kind, bool attended, CancellationToken ct) =>
        RunAsync(
            ["decide", "--reply-to", decision, "--kind", kind, "--basis", "verified", "--undo", "nothing to undo", "The owner's word."],
            attended ? _health : new Dictionary<string, string?>(_health) { ["ZYGGY_HOOKS"] = "off" },
            ct);

    private async Task<string> DecideProvisionallyAsync(string mandate, CancellationToken ct)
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
        return console.Stdout.Split(' ', 3)[1];
    }

    private async Task<string> GrantAsync(CancellationToken ct)
    {
        var (exit, console) = await RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", "_specs/12-booking-pool.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
                "--allowed-tools", "Read,Edit", "--grant", "accept", "--grant", "release",
                "--max-jobs", "20", "--max-jobs-per-step", "8", "--max-jobs-per-hour", "30", "--expires", "3d",
            ],
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        _clock.Advance(TimeSpan.FromSeconds(10));
        return console.Stdout.Split(' ', 3)[1];
    }
}
