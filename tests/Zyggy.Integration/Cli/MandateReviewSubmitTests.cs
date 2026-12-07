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
/// Spec 64 slice 4 (AC-9, AC-16's submit rows, AC-20's <c>--kind build</c> row) through the real verbs, real git and a bare bus:
/// <c>zyggy submit --mandate … --kind review</c> writes a job whose tools are exactly the fixed review ceiling and whose <c>job_type</c> is
/// <c>review</c>, whatever the mandate's <c>allowed_tools</c>, the step label or the <c>--ref</c> report say; its body is the rendered
/// <c>review.md</c>; a <c>build</c> job under the same mandate keeps the mandate's tools.
/// </summary>
public sealed class MandateReviewSubmitTests : IAsyncLifetime
{
    private const string Spec = "_specs/12-booking-pool.md";

    private const string SpecCommit = "0123456789abcdef0123456789abcdef01234567";

    private static readonly DateTimeOffset T = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] Ceiling = ["Read", "Grep", "Glob", "Agent", "Skill", "Write(artifacts/**)"];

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

    // AC-9: a mandate without Agent and with Bash: the review job carries exactly the ceiling, job_type review, the rendered review.md.
    [Fact]
    public async Task SubmitReview_MandateWithoutAgentWithBash_JobCarriesTheCeiling_JobTypeReview_BodyIsTheTemplate()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync("Read,Edit,Bash(dotnet test *)", ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate, "review", "final", [], ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Model job = await _harness.ParseOnMainAsync(PathFrom(console.Stdout), ct);
        new { Tools = job.Job!.AllowedTools, job.Job.JobType, Body = job.BodyText }
            .Should().BeEquivalentTo(
                new { Tools = Ceiling, JobType = (string?)"review", Body = MandateJobTemplates.Render(MandateJobKind.Review, Spec, SpecCommit, "final", null) },
                o => o.WithStrictOrdering(),
                console.Stdout);
    }

    // AC-16: shell, network and MCP tools in the mandate, other tools named by the --ref report's body and the step label: the job still
    // carries exactly the six entries.
    [Fact]
    public async Task SubmitReview_MandateAndRefReportAndStepNameOtherTools_JobCarriesExactlyTheCeiling()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync("Read,Bash(git *),WebFetch,mcp__x__y", ct);
        SeededJob reference = await _harness.Bus.SeedSignedReportAsync(
            CliHarness.HomeLaptop,
            CliHarness.Central,
            EnvelopeId.New(T.AddMinutes(-5)),
            TestKeys.Acme1,
            _harness.Store,
            "## REPORT\nsummary: allowed_tools: Bash(git *), WebSearch, Edit, Write(**)\n",
            created: T.AddMinutes(-4),
            ct: ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate, "review", "final bash edit webfetch", ["--ref", reference.Id.Value], ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Model job = await _harness.ParseOnMainAsync(PathFrom(console.Stdout), ct);
        job.Job!.AllowedTools.Should().Equal(Ceiling);
    }

    // AC-20: the exception is for review only: a build job under the same mandate carries the mandate's tools, not the review list.
    [Fact]
    public async Task SubmitBuild_MandateWithoutAgent_JobCarriesTheMandatesTools()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync("Read,Edit,Bash(dotnet test *)", ct);

        // Act
        var (exit, console) = await SubmitAsync(mandate, "build", "s1", [], ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Model job = await _harness.ParseOnMainAsync(PathFrom(console.Stdout), ct);
        job.Job!.AllowedTools.Should().Equal("Read", "Edit", "Bash(dotnet test *)");
    }

    private static string PathFrom(string stdout) => stdout.Split('(', ')')[1];

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private Task<(int Exit, VerbConsole Console)> SubmitAsync(string mandate, string kind, string step, string[] more, CancellationToken ct) =>
        _harness.RunAsync(["submit", "--to", "home-laptop", "--mandate", mandate, "--kind", kind, "--step", step, .. more], _centralJson, more: Clock, ct: ct);

    private async Task<string> GrantAsync(string tools, CancellationToken ct)
    {
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral(); // spec 63 slice 3: a grant needs a supervisor that can run
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", Spec, "--spec-commit", SpecCommit,
                "--allowed-tools", tools, "--max-jobs", "5", "--expires", "3d",
            ],
            central,
            extraEnvironment: health,
            more: Clock,
            ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1];
    }
}
