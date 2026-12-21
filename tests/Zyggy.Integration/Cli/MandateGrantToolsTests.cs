using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Jobs.Hook;
using Zyggy.Core.Registry;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 70 slice 11 (AC-12, BR-11) through the real <c>zyggy mandate grant</c> and <c>zyggy mandate show</c>, real git and a bare bus with
/// a prepared registry file: the grant judges the templates' own calls and the target's published needs against the ceiling with the job
/// hook's policy, is granted with one note per missing need and a closing note, and records them in the signed mandate as
/// <c>missing_needs</c>; the signed <c>allowed_tools</c> stay exactly the ones given.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MandateGrantToolsTests : IAsyncLifetime
{
    private const string ClosingTail = " call(s) of the work are not covered: a job that needs one is stopped by the node's hook; revoke and grant again with the tools added";

    private static readonly DateTimeOffset T = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] GitWriteTools = ["Read", "Write", "Bash(git *)"];

    private static readonly string[] EditOnly = ["build: Edit", "prove: Edit", "correct: Edit"];

    private readonly FakeTimeProvider _clock = new(T);

    private CliHarness _harness = null!;

    public async ValueTask InitializeAsync() => _harness = await CliHarness.CreateAsync(CancellationToken.None);

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    private static Dictionary<string, IReadOnlyList<string>> BuildNeeds() => new(StringComparer.Ordinal)
    {
        ["build"] = ["Agent", "Bash: dotnet test x"],
    };

    // AC-12: under Read, Write and Bash(git *) the build template's Edit, and the published Agent and dotnet test, are missing.
    [Fact]
    public async Task Grant_CeilingLacksEditAgentAndDotnet_GrantedWithNotesAndRecorded()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(BuildNeeds(), ct);

        // Act
        var (exit, stdout, mandate) = await GrantAsync("Read,Write,Bash(git *)", ct);

        // Assert
        string[] expected = ["build: Edit", "build: Agent", "build: Bash: dotnet test x", "prove: Edit", "correct: Edit"];
        new
        {
            exit,
            Missing = mandate.MissingNeeds,
            Notes = Notes(stdout),
            Tools = mandate.AllowedTools,
        }.Should().BeEquivalentTo(
            new
            {
                exit = 0,
                Missing = expected,
                Notes = expected.Select(e => "tools do not cover: " + e).Append("5" + ClosingTail).ToArray(),
                Tools = GitWriteTools,
            },
            o => o.WithStrictOrdering(),
            stdout);
    }

    // AC-12: a ceiling without a rule for git commit misses the commit of build, prove and correct.
    [Fact]
    public async Task Grant_CeilingLacksGitCommitRule_CommitRecordedForEachWritingKind()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal), ct);

        // Act
        var (_, _, mandate) = await GrantAsync("Read,Edit,Write,Bash(git show *),Bash(git add *)", ct);

        // Assert
        mandate.MissingNeeds.Should().Equal("build: Bash: git commit -m x", "prove: Bash: git commit -m x", "correct: Bash: git commit -m x");
    }

    // AC-12: a published shell need under a ceiling with only Bash(git *) is judged as the hook would judge it.
    [Fact]
    public async Task Grant_PublishedDotnetUnderGitOnly_VerifyNeedRecorded()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["verify"] = ["Bash: dotnet test x"] }, ct);

        // Act
        var (_, _, mandate) = await GrantAsync("Read,Edit,Write,Bash(git *)", ct);

        // Assert
        mandate.MissingNeeds.Should().Equal("verify: Bash: dotnet test x");
    }

    // AC-12: a ceiling that covers every call prints no such note and writes no missing_needs.
    [Theory]
    [InlineData("Bash,Edit,Write,Agent")]
    [InlineData("Bash(dotnet *),Bash(git *),Edit,Write,Agent")]
    public async Task Grant_CeilingCoversEverything_NoNoteNoField(string tools)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(BuildNeeds(), ct);

        // Act
        var (exit, stdout, mandate) = await GrantAsync(tools, ct);
        string raw = System.Text.Encoding.UTF8.GetString(await _harness.Bus.ShowBytesAsync(MandatePath(stdout), ct));

        // Assert
        new { exit, Notes = Notes(stdout), mandate.MissingNeeds, Raw = raw.Contains("missing_needs", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { exit = 0, Notes = Array.Empty<string>(), MissingNeeds = Array.Empty<string>(), Raw = false }, stdout);
    }

    // AC-12: without published needs the note says so and only the templates' own calls are judged.
    [Fact]
    public async Task Grant_NoPublishedNeeds_SaysSoAndJudgesTemplatesOnly()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(null, ct);

        // Act
        var (exit, stdout, mandate) = await GrantAsync("Read,Write,Bash(git *)", ct);

        // Assert
        new { exit, Notes = Notes(stdout), mandate.MissingNeeds }.Should().BeEquivalentTo(
            new
            {
                exit = 0,
                Notes = new[]
                {
                    "shop on home-laptop publishes no job needs: only the templates' own calls were checked",
                    "tools do not cover: build: Edit", "tools do not cover: prove: Edit", "tools do not cover: correct: Edit", "3" + ClosingTail,
                },
                MissingNeeds = EditOnly,
            },
            o => o.WithStrictOrdering(),
            stdout);
    }

    // AC-12: 45 missing needs are recorded as 39 entries and "and 6 more"; all 45 are printed.
    [Fact]
    public async Task Grant_FortyFiveMissing_RecordsThirtyNineAndRest_PrintsAll()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["build"] = [.. Enumerable.Range(1, 40).Select(i => "Bash: tool" + i + " x")],
                ["verify"] = [.. Enumerable.Range(1, 5).Select(i => "Bash: check" + i + " x")],
            },
            ct);

        // Act
        var (exit, stdout, mandate) = await GrantAsync("Read,Edit,Write,Bash(git *)", ct);

        // Assert
        new
        {
            exit,
            Count = mandate.MissingNeeds.Count,
            Last = mandate.MissingNeeds[^1],
            First = mandate.MissingNeeds[0],
            Printed = Notes(stdout).Count(n => n.StartsWith("tools do not cover: ", StringComparison.Ordinal)),
            Closing = Notes(stdout)[^1],
        }.Should().BeEquivalentTo(
            new { exit = 0, Count = 40, Last = "and 6 more", First = "build: Bash: tool1 x", Printed = 45, Closing = "45" + ClosingTail },
            stdout);
    }

    // AC-12: mandate show prints the recorded entries under the mandate.
    [Fact]
    public async Task Show_MandateWithMissingNeeds_ListsThem()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(BuildNeeds(), ct);
        var (_, stdout, _) = await GrantAsync("Read,Write,Bash(git *)", ct);
        string id = stdout.Split(' ', 3)[1];

        // Act
        var (exit, console) = await _harness.RunAsync(["mandate", "show"], _harness.HomeLaptopNodeJson, more: Clock, ct: ct);

        // Assert
        new { exit, console.Stdout }.Should().BeEquivalentTo(
            new
            {
                exit = 0,
                Stdout = id + "  home-laptop  shop  active  jobs 0/20  per hour: 30  per step: 8  3d 0h left  Build the booking pool\n  branches: (none)\n"
                    + "  not covered: build: Edit\n  not covered: build: Agent\n  not covered: build: Bash: dotnet test x\n  not covered: prove: Edit\n  not covered: correct: Edit\n",
            },
            console.Stderr);
    }

    // AC-12: under a mandate with missing needs the hook still refuses such a call; the record allows nothing.
    [Fact]
    public async Task HookVerb_MissingNeedUnderMandateCeiling_StillRefused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(BuildNeeds(), ct);
        var (_, _, mandate) = await GrantAsync("Read,Write,Bash(git *)", ct);

        // Act
        var (exit, console) = await HookAsync(mandate.AllowedTools, "dotnet test x", ct);

        // Assert
        new { Missing = mandate.MissingNeeds.Contains("build: Bash: dotnet test x"), Exit = exit, Rule = console.Stderr.Contains(HookDecision.NotAllowedRule, StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Missing = true, Exit = 2, Rule = true }, console.Stderr);
    }

    // AC-12: there is no option to refuse on a missing need.
    [Fact]
    public async Task Grant_AcceptMissingToolsOption_Unknown()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync(BuildNeeds(), ct);
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral();

        // Act
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--allowed-tools", "Read", "--max-jobs", "20", "--expires", "3d", "--accept-missing-tools",
            ],
            central,
            extraEnvironment: health,
            more: Clock,
            ct: ct);

        // Assert
        new { NotZero = exit != 0, Named = console.Stderr.Contains("--accept-missing-tools", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { NotZero = true, Named = true }, console.Stderr);
    }

    private static string[] Notes(string stdout) =>
        [.. stdout.Split('\n').Where(l => l.StartsWith("  note: ", StringComparison.Ordinal)).Select(l => l["  note: ".Length..])];

    private static string MandatePath(string stdout) =>
        BusPaths.EnvelopeFile(BusPaths.Mandates(CliHarness.Acme), EnvelopeId.Parse(stdout.Split(' ', 3)[1]));

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private async Task SeedRegistryAsync(IReadOnlyDictionary<string, IReadOnlyList<string>>? needs, CancellationToken ct)
    {
        var project = new RegistryProject("shop", "C:/dev/shop", "main", [], [], null) { JobNeeds = needs ?? new Dictionary<string, IReadOnlyList<string>>() };
        var registry = new RegistryDocument(CliHarness.Acme, CliHarness.HomeLaptop, RegistryOs.Windows, T.AddMinutes(-1), null, null, [project])
        {
            Capabilities = [RegistryDocument.SupervisionCapability],
        };
        await _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, CliHarness.HomeLaptop), registry.Serialize(), "seed: home-laptop registry", ct);
    }

    private async Task<(int Exit, string Stdout, MandateFields Mandate)> GrantAsync(string tools, CancellationToken ct)
    {
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral();
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", "_specs/12-booking-pool.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
                "--allowed-tools", tools, "--max-jobs", "20", "--expires", "3d",
            ],
            central,
            extraEnvironment: health,
            more: Clock,
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        Model mandate = await _harness.ParseOnMainAsync(MandatePath(console.Stdout), ct);
        return (exit, console.Stdout, mandate.Mandate!);
    }

    private async Task<(int Exit, VerbConsole Console)> HookAsync(IReadOnlyList<string> tools, string command, CancellationToken ct)
    {
        string root = _harness.Bus.SenderDir;
        string stdin = new JsonObject
        {
            ["session_id"] = "s1",
            ["hook_event_name"] = "PreToolUse",
            ["cwd"] = root,
            ["tool_name"] = "Bash",
            ["tool_input"] = new JsonObject { ["command"] = command },
        }.ToJsonString();
        var console = new VerbConsole(stdin);
        int exit = await JobHookVerb.ForThisSystem().RunAsync(
            ["pre-tool-use", "--root", root, "--blocked-file", Path.Combine(root, "blocked.txt"), .. tools.SelectMany(t => new[] { "--allow", t })],
            console.Io,
            ct);
        return (exit, console);
    }
}
