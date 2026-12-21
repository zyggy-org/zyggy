using System.Text;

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
/// Spec 70 slice 4 (AC-4) through the real verb, real git and a bare bus: <c>zyggy submit --mandate … --kind correct --ref &lt;id&gt;</c>
/// is refused with the limit <c>ref</c>, nothing written, unless the id is a <c>done</c> verify or review report of this mandate's step.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MandateCorrectRefTests : IAsyncLifetime
{
    private const string Spec = "_specs/12-booking-pool.md";

    private const string SpecCommit = "0123456789abcdef0123456789abcdef01234567";

    private const string Give = ", not a report: give the verify report of step 's1'";

    private static readonly DateTimeOffset T = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(T);

    private readonly Dictionary<string, string> _ids = [];

    private CliHarness _harness = null!;

    private string _centralJson = null!;

    private int _sequence;

    public static TheoryData<string, string> Refusals => new()
    {
        { "decision-on-verify", "{id} is a decision" + Give + " ({verify})" },
        { "decision-on-mandate", "{id} is a decision" + Give },
        { "question", "{id} is a question" + Give },
        { "job", "{id} is a job" + Give },
        { "mandate", "{id} is a mandate" + Give },
        { "unknown", "nothing on the bus has the id {id}" },
        { "verify-other-step", "{id} is not a verify or review report of step 's1' of this mandate" },
        { "verify-other-mandate", "{id} is not a verify or review report of step 's1' of this mandate" },
        { "build", "{id} is not a verify or review report of step 's1' of this mandate" },
        { "verify-failed", "{id} is not done" },
    };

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

        EnvelopeId mandate = EnvelopeId.Parse(await GrantAsync(ct));
        EnvelopeId other = EnvelopeId.Parse(await GrantAsync(ct));
        _ids["mandate"] = mandate.Value;
        _ids["verify"] = (await SeedReportAsync(mandate, "s1", "verify", ReportStatus.Done, ct)).Value;
        _ids["review"] = (await SeedReportAsync(mandate, "s1", "review", ReportStatus.Done, ct)).Value;
        _ids["verify-other-step"] = (await SeedReportAsync(mandate, "s2", "verify", ReportStatus.Done, ct)).Value;
        _ids["verify-other-mandate"] = (await SeedReportAsync(other, "s1", "verify", ReportStatus.Done, ct)).Value;
        _ids["build"] = (await SeedReportAsync(mandate, "s1", "build", ReportStatus.Done, ct)).Value;
        _ids["verify-failed"] = (await SeedReportAsync(mandate, "s1", "verify", ReportStatus.Failed, ct)).Value;
        _ids["decision-on-verify"] = (await SeedDecisionAsync(EnvelopeId.Parse(_ids["verify"]), mandate, ct)).Value;
        _ids["decision-on-mandate"] = (await SeedDecisionAsync(mandate, mandate, ct)).Value;
        _ids["question"] = (await SeedQuestionAsync(ct)).Value;
        _ids["job"] = (await _harness.Bus.SeedSignedJobAsync(CliHarness.Central, CliHarness.HomeLaptop, TestKeys.Acme1, _harness.Store, "probe\n", ct: ct)).Id.Value;
        _ids["unknown"] = EnvelopeId.New(T.AddDays(-1)).Value;
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-4: each reference that is not a done verify or review report of the step is refused with limit ref, and nothing is written.
    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task SubmitCorrect_RefNotTheStepsDoneVerifyReport_RefusedWithLimitRef_NothingWritten(string name, string detail)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string expected = "zyggy: refused: mandate ref: " + detail.Replace("{id}", _ids[name], StringComparison.Ordinal).Replace("{verify}", _ids["verify"], StringComparison.Ordinal);
        IReadOnlyList<string> before = await JobFilesAsync(ct);

        // Act
        var (exit, console) = await SubmitAsync(_ids[name], ct);

        // Assert
        new { Exit = exit, Stderr = console.Stderr.TrimEnd(), Jobs = await JobFilesAsync(ct) }
            .Should().BeEquivalentTo(new { Exit = 3, Stderr = expected, Jobs = before });
    }

    // AC-4: a done verify report and a done review report of the step are accepted, and the correct job names it.
    [Theory]
    [InlineData("verify")]
    [InlineData("review")]
    public async Task SubmitCorrect_RefIsTheStepsDoneVerifyOrReviewReport_Submitted(string name)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        var (exit, console) = await SubmitAsync(_ids[name], ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        Model job = await _harness.ParseOnMainAsync(console.Stdout.Split('(', ')')[1], ct);
        new { job.Job!.JobType, Names = job.BodyText.Contains(_ids[name], StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { JobType = (string?)"correct", Names = true }, job.BodyText);
    }

    private void Clock(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private Task<(int Exit, VerbConsole Console)> SubmitAsync(string reference, CancellationToken ct) =>
        _harness.RunAsync(["submit", "--to", "home-laptop", "--mandate", _ids["mandate"], "--kind", "correct", "--step", "s1", "--ref", reference], _centralJson, more: Clock, ct: ct);

    private async Task<IReadOnlyList<string>> JobFilesAsync(CancellationToken ct)
    {
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", BusPaths.Jobs(CliHarness.Acme, CliHarness.HomeLaptop)], ct);
        return [.. listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }

    private DateTimeOffset Next() => T.AddHours(-2).AddMinutes(++_sequence);

    private async Task<EnvelopeId> SeedReportAsync(EnvelopeId mandate, string step, string jobType, ReportStatus status, CancellationToken ct)
    {
        DateTimeOffset at = Next();
        var fields = new ReportFields(status, status == ReportStatus.Done ? null : "claude_error", NumTurns: 5, Model: "claude-test", Mandate: mandate, Step: step, JobType: jobType);
        SeededJob report = await _harness.Bus.SeedSignedReportAsync(
            CliHarness.HomeLaptop, CliHarness.Central, EnvelopeId.New(at.AddMinutes(-1)), TestKeys.Acme1, _harness.Store, "## REPORT\nsummary: ok\n", created: at, fields: fields, ct: ct);
        return report.Id;
    }

    private async Task<EnvelopeId> SeedDecisionAsync(EnvelopeId inReplyTo, EnvelopeId mandate, CancellationToken ct)
    {
        DateTimeOffset at = Next();
        var header = new EnvelopeHeader(CliHarness.Acme, EnvelopeId.New(at), CliHarness.Central, CliHarness.HomeLaptop, at, InReplyTo: inReplyTo);
        var fields = new DecisionFields(DecisionKind.Correct, DecisionBasis.Verified, "nothing to undo", mandate, Step: "s1");
        return await SeedAsync(BusPaths.Decisions(CliHarness.Acme, CliHarness.Central), Model.CreateDecision(header, fields, Encoding.UTF8.GetBytes("A criterion is not met.\n")), ct);
    }

    private async Task<EnvelopeId> SeedQuestionAsync(CancellationToken ct)
    {
        DateTimeOffset at = Next();
        Model question = Model.CreateQuestion(
            new EnvelopeHeader(CliHarness.Acme, EnvelopeId.New(at), CliHarness.HomeLaptop, CliHarness.Central, at),
            new QuestionFields("shop", "go on", [], "0b7c3d1e"),
            Encoding.UTF8.GetBytes("Which way?\n"));
        return await SeedAsync(BusPaths.Questions(CliHarness.Acme, CliHarness.HomeLaptop), question, ct);
    }

    private async Task<EnvelopeId> SeedAsync(string folder, Model envelope, CancellationToken ct)
    {
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(envelope, TestKeys.Acme1, ct);
        signed.IsAccepted.Should().BeTrue(signed.Rejection?.ToString());
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(folder, envelope.Header.Id), EnvelopeWriter.Serialize(signed.Envelope!), "seed: " + envelope.Header.Id.Value, ct);
        return envelope.Header.Id;
    }

    private async Task<string> GrantAsync(CancellationToken ct)
    {
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral();
        var (exit, console) = await _harness.RunAsync(
            [
                "mandate", "grant", "--to", "home-laptop", "--project", "shop", "--goal", "Build the booking pool",
                "--spec", Spec, "--spec-commit", SpecCommit,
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
