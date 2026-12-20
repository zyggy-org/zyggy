using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Integration.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 64 slice 2 through the real verbs, real git, a bare bus and a Central-held checkout of the project <c>shop</c> (found in Central's
/// <c>devRoots</c>) whose bare origin has only <c>main</c>: <c>zyggy mandate grant</c> notes a branch the origin lacks instead of refusing
/// it and refuses a protected name (AC-5); <c>zyggy submit --mandate … --base</c> on such a branch submits with the note on stderr (AC-6).
/// </summary>
public sealed class MandateGrantBranchTests : IAsyncLifetime
{
    private const string Missing = "feature/x";

    private static readonly DateTimeOffset T = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(T);

    private CliHarness _harness = null!;

    private WorktreeProject _project = null!;

    private string _centralJson = null!;

    private Dictionary<string, string?> _health = null!;

    private static string MissingNote => "  note: " + Missing + " is not on the origin of shop yet: the first build step that pushes creates it from the default branch\n";

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        _project = await WorktreeProject.CreateAsync(_harness.Bus, CancellationToken.None);
        // Spec 63 slice 3: a grant needs a supervisor that can run — Central supervises in the project it holds, its health answers ok.
        _centralJson = _harness.WriteNodeJson(
            CliHarness.Central, _harness.Bus.SenderDir, "central-holding-shop", devRoots: [_project.Root], extraTopLevelJson: "\"supervision\": { \"project\": \"shop\" }");
        _health = _harness.SupervisedCentral().Environment;
        var registry = new RegistryDocument(CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, T.AddMinutes(-1), null, null, [])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), registry.Serialize(), "seed: home-laptop registry", CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        _project.Dispose();
        await _harness.DisposeAsync();
    }

    // AC-5: a branch the origin of the Central-held project lacks is granted with one note line naming it, the mandate on the bus.
    [Fact]
    public async Task Grant_BranchTheOriginLacks_ExitZero_MandateOnTheBus_OneNoteLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        var (exit, console) = await GrantRunAsync(Missing, ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Model mandate = await _harness.ParseOnMainAsync(BusPaths.EnvelopeFile(BusPaths.Mandates(CliHarness.Acme), EnvelopeId.Parse(IdFrom(console.Stdout))), ct);
        // Spec 70 BR-11 adds the tool notes after the branch note; only the branch notes are counted here.
        new { mandate.Mandate!.Branches, Notes = console.Stdout.Split('\n').Count(l => l.StartsWith("  note: ", StringComparison.Ordinal) && l.Contains(" is not on the origin of ", StringComparison.Ordinal)), Ends = console.Stdout.Contains(MissingNote, StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Branches = new[] { Missing }, Notes = 1, Ends = true }, console.Stdout);
    }

    // AC-5: each protected name, the project's default branch among them (here trunk, which the origin has), is refused with exit 2 and
    // the refusal line; nothing is signed, nothing reaches the bus.
    [Theory]
    [InlineData("main")]
    [InlineData("Master")]
    [InlineData("dev")]
    [InlineData("release/2")]
    [InlineData("trunk")]
    public async Task Grant_ProtectedBranch_ExitTwo_RefusalLine_NoBusCommit(string branch)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await _project.GitAsync(["push", "-q", "origin", "main:trunk"], ct);
        await _project.GitAsync(["remote", "set-head", "origin", "trunk"], ct);
        int commits = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await GrantRunAsync(branch, ct);

        // Assert
        new { Exit = exit, console.Stderr, Commits = await _harness.CommitCountOnMainAsync(ct) }
            .Should().BeEquivalentTo(new { Exit = 2, Stderr = "zyggy: refused: mandate branches: " + branch + " is a protected branch\n", Commits = commits }, console.Stdout);
    }

    // AC-6: a submit under the mandate with --base the branch the origin lacks puts the job on the bus with that base; stderr has the note.
    [Fact]
    public async Task SubmitMandate_BaseTheOriginLacks_JobOnTheBusWithTheBase_NoteOnStderr()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (granted, grant) = await GrantRunAsync(Missing, ct);
        granted.Should().Be(0, grant.Stderr);

        // Act
        var (exit, console) = await _harness.RunAsync(
            ["submit", "--to", "home-laptop", "--mandate", IdFrom(grant.Stdout), "--kind", "build", "--step", "s1", "--base", Missing],
            _centralJson,
            more: Clock,
            ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        string path = console.Stdout.Split('(', ')')[1];
        Model job = await _harness.ParseOnMainAsync(path, ct);
        new { job.Job!.Base, console.Stderr }.Should().BeEquivalentTo(new { Base = Missing, Stderr = MissingNote });
    }

    private static string IdFrom(string stdout) => stdout.Split(' ', 3)[1];

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private Task<(int Exit, VerbConsole Console)> GrantRunAsync(string branch, CancellationToken ct) =>
        _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", "_specs/12-booking-pool.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
                "--branch", branch, "--allowed-tools", "Read,Edit,Bash(dotnet test *)", "--max-jobs", "3", "--expires", "3d",
            ],
            _centralJson,
            extraEnvironment: _health,
            more: Clock,
            ct: ct);
}
