using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 70 slice 5 through the real <c>zyggy decide</c> verb, real git and a bare bus: <c>--reply-to</c> with the id of a decision
/// writes a decision that settles what that decision settled (a report, a question, a mandate), prints BR-5's line, and an escalated
/// report answered this way leaves the waiting list; an unknown id still gives the not-found line.
/// </summary>
// AC-5: a decision can be replied to.
public sealed class DecideDecisionIdTests : IAsyncLifetime
{
    private const string Project = "calizr";

    private const string NotFound = "zyggy: decide: nothing on the bus has that id (no question, job, report or mandate, and no report answers a job with that id)\n";

    private CliHarness _harness = null!;

    private static string DecisionFolder => BusPaths.Decisions(CliHarness.Acme, CliHarness.Central);

    public async ValueTask InitializeAsync() => _harness = await CliHarness.CreateAsync(CancellationToken.None);

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-5
    [Fact]
    public async Task Decide_ReplyToDecisionOnReport_SettlesTheReport_PrintsTheLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string report = await SeedReportAsync(ct);
        string first = await DecideOkAsync(report, "escalate", ct);

        // Act
        var (exit, console) = await DecideAsync(first, "accept", ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        console.Stdout.Should().MatchRegex("^decided [0-9A-Z]{26}  central→home-laptop  \\(decision " + first + " settles " + report + "\\)\n$");
        (await InReplyToOfNewestAsync(ct)).Should().Be((report, CliHarness.HomeLaptop));
    }

    // AC-5
    [Fact]
    public async Task Decide_ReplyToDecisionOnEscalatedReport_LeavesTheWaitingList()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string report = await SeedReportAsync(ct);
        string first = await DecideOkAsync(report, "escalate", ct);
        (await _harness.RunAsync(["work", "--waiting"], _harness.CentralNodeJson, ct: ct)).Console.Stdout.Should().Contain(report);
        (await DecideAsync(first, "accept", ct)).Exit.Should().Be(0);

        // Act
        var (exit, console) = await _harness.RunAsync(["work", "--waiting"], _harness.CentralNodeJson, ct: ct);

        // Assert
        new { Exit = exit, Out = console.Stdout }.Should().BeEquivalentTo(new { Exit = 0, Out = "nothing waits for you\n" }, console.Stderr);
    }

    // AC-5
    [Fact]
    public async Task Decide_ReplyToDecisionOnQuestion_SettlesTheQuestion()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var question = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-3));
        Model asked = Model.CreateQuestion(
            new EnvelopeHeader(CliHarness.Acme, question, CliHarness.HomeLaptop, CliHarness.Central, DateTimeOffset.UtcNow.AddMinutes(-3)),
            new QuestionFields(Project, "a", ["a", "b"], Session: "sess0001"),
            "Which one?\n"u8.ToArray());
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(asked, TestKeys.Acme1, ct);
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(BusPaths.Questions(CliHarness.Acme, CliHarness.HomeLaptop), question), EnvelopeWriter.Serialize(signed.Envelope!), "seed question", ct);
        string first = await DecideOkAsync(question.Value, "answer", ct);

        // Act
        var (exit, console) = await DecideAsync(first, "answer", ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        (await InReplyToOfNewestAsync(ct)).Should().Be((question.Value, CliHarness.HomeLaptop));
    }

    // AC-5
    [Fact]
    public async Task Decide_ReplyToDecisionOnMandate_SettlesTheMandate()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string mandate = await GrantAsync(ct);
        string first = await DecideOkAsync(mandate, "next", ct);

        // Act
        var (exit, console) = await DecideAsync(first, "next", ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        (await InReplyToOfNewestAsync(ct)).Should().Be((mandate, CliHarness.HomeLaptop));
    }

    // AC-5
    [Fact]
    public async Task Decide_ReplyToDecisionOnDecision_FollowsToTheFirstTarget()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string report = await SeedReportAsync(ct);
        string first = await DecideOkAsync(report, "escalate", ct);
        var secondId = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-1));
        await SeedDecisionAsync(secondId, EnvelopeId.Parse(first), ct); // an older writer's reply: in_reply_to is the decision itself
        string second = secondId.Value;

        // Act
        var (exit, console) = await DecideAsync(second, "accept", ct);

        // Assert: the line names the decision replied to, the target is the first one
        new { Exit = exit, Out = console.Stdout, Target = await InReplyToOfNewestAsync(ct) }.Should().BeEquivalentTo(
            new { Exit = 0, Out = "decided " + console.Stdout.Split(' ', 3)[1].Trim() + "  central→home-laptop  (decision " + second + " settles " + report + ")\n", Target = (report, CliHarness.HomeLaptop) },
            console.Stderr);
    }

    // AC-5: a decision on a report keeps the plain line, with nothing after the machine.
    [Fact]
    public async Task Decide_ReplyToReport_PlainLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        string report = await SeedReportAsync(ct);

        // Act
        var (exit, console) = await DecideAsync(report, "accept", ct);

        // Assert
        new { Exit = exit, Out = console.Stdout }.Should().BeEquivalentTo(new { Exit = 0, Out = "decided " + console.Stdout.Split(' ', 3)[1].Trim() + "  central→home-laptop\n" }, console.Stderr);
    }

    // AC-5: a decision that settled a job whose file has left the bus is followed to the job's report.
    [Fact]
    public async Task Decide_ReplyToDecisionOnReportedJob_SettlesTheJobsReport()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var job = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-20));
        string report = (await _harness.Bus.SeedSignedReportAsync(CliHarness.HomeLaptop, CliHarness.Central, job, TestKeys.Acme1, _harness.Store, "done\n", created: DateTimeOffset.UtcNow.AddMinutes(-5), ct: ct)).Id.Value;
        var first = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-4));
        await SeedDecisionAsync(first, job, ct);

        // Act
        var (exit, console) = await DecideAsync(first.Value, "accept", ct);

        // Assert
        new { Exit = exit, Out = console.Stdout, Target = await InReplyToOfNewestAsync(ct) }.Should().BeEquivalentTo(
            new { Exit = 0, Out = "decided " + console.Stdout.Split(' ', 3)[1].Trim() + "  central→home-laptop  (decision " + first.Value + " settles " + report + ")\n", Target = (report, CliHarness.HomeLaptop) },
            console.Stderr);
    }

    // AC-5: a job that has reported is answered through its latest report, and the line names that report and the job.
    [Fact]
    public async Task Decide_ReplyToReportedJob_AnswersTheLatestReport_PrintsTheReportLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var job = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-20));
        string report = (await _harness.Bus.SeedSignedReportAsync(CliHarness.HomeLaptop, CliHarness.Central, job, TestKeys.Acme1, _harness.Store, "done\n", created: DateTimeOffset.UtcNow.AddMinutes(-5), ct: ct)).Id.Value;

        // Act
        var (exit, console) = await DecideAsync(job.Value, "accept", ct);

        // Assert
        new { Exit = exit, Out = console.Stdout, Target = await InReplyToOfNewestAsync(ct) }.Should().BeEquivalentTo(
            new { Exit = 0, Out = "decided " + console.Stdout.Split(' ', 3)[1].Trim() + "  central→home-laptop  (report " + report + " of job " + job.Value + ")\n", Target = (report, CliHarness.HomeLaptop) },
            console.Stderr);
    }

    // Edge case: a reply to a decision whose target is gone from the bus gives the existing not-found line.
    [Fact]
    public async Task Decide_ReplyToDecisionWhoseTargetIsGone_NotFoundLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var first = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-4));
        await SeedDecisionAsync(first, EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-9)), ct);

        // Act
        var (exit, console) = await DecideAsync(first.Value, "accept", ct);

        // Assert
        new { Exit = exit, Err = console.Stderr }.Should().BeEquivalentTo(new { Exit = 1, Err = NotFound });
    }

    // Two decisions that reply to each other end in the not-found line, never in a loop.
    [Fact]
    public async Task Decide_ReplyToDecisionsInACycle_NotFoundLine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var a = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-4));
        var b = EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-3));
        await SeedDecisionAsync(a, b, ct);
        await SeedDecisionAsync(b, a, ct);

        // Act
        var (exit, console) = await DecideAsync(a.Value, "accept", ct);

        // Assert
        new { Exit = exit, Err = console.Stderr }.Should().BeEquivalentTo(new { Exit = 1, Err = NotFound });
    }

    // AC-5
    [Fact]
    public async Task Decide_UnknownId_StillTheNotFoundLine()
    {
        // Act
        var (exit, console) = await DecideAsync(EnvelopeId.New(DateTimeOffset.UtcNow).Value, "accept", TestContext.Current.CancellationToken);

        // Assert
        new { Exit = exit, Err = console.Stderr }.Should().BeEquivalentTo(new { Exit = 1, Err = NotFound });
    }

    private async Task SeedDecisionAsync(EnvelopeId id, EnvelopeId inReplyTo, CancellationToken ct)
    {
        Model decision = Model.CreateDecision(
            new EnvelopeHeader(CliHarness.Acme, id, CliHarness.Central, CliHarness.HomeLaptop, DateTimeOffset.UtcNow.AddMinutes(-4), EnvelopePriority.Normal, inReplyTo),
            new DecisionFields(DecisionKind.Escalate, DecisionBasis.Verified, "nothing to undo"),
            "Escalated.\n"u8.ToArray());
        EnvelopeResult signed = await new EnvelopeSigner(_harness.Store).SignAsync(decision, TestKeys.Acme1, ct);
        await _harness.Bus.SeedRawFileAsync(BusPaths.EnvelopeFile(DecisionFolder, id), EnvelopeWriter.Serialize(signed.Envelope!), "seed decision", ct);
    }

    private Task<(int Exit, VerbConsole Console)> DecideAsync(string replyTo, string kind, CancellationToken ct) =>
        _harness.RunAsync(["decide", "--reply-to", replyTo, "--kind", kind, "--basis", "verified", "--undo", "nothing to undo", "Decided."], _harness.CentralNodeJson, ct: ct);

    private async Task<string> DecideOkAsync(string replyTo, string kind, CancellationToken ct)
    {
        var (exit, console) = await DecideAsync(replyTo, kind, ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1].Trim();
    }

    private async Task<string> SeedReportAsync(CancellationToken ct) =>
        (await _harness.Bus.SeedSignedReportAsync(
            CliHarness.HomeLaptop,
            CliHarness.Central,
            EnvelopeId.New(DateTimeOffset.UtcNow.AddMinutes(-10)),
            TestKeys.Acme1,
            _harness.Store,
            "done\n",
            created: DateTimeOffset.UtcNow.AddMinutes(-5),
            ct: ct)).Id.Value;

    private async Task<string> GrantAsync(CancellationToken ct)
    {
        string[] args =
        [
            "mandate", "grant", "--to", "home-laptop", "--project", Project, "--goal", "Build the shop", "--spec", "_specs/12-shop.md", "--spec-commit", "0123456789abcdef0123456789abcdef01234567",
            "--allowed-tools", "Read,Edit", "--max-jobs", "3", "--expires", "3d",
        ];
        (string central, Dictionary<string, string?> health) = _harness.SupervisedCentral();
        var (exit, console) = await _harness.RunAsync(args, central, extraEnvironment: health, ct: ct);
        exit.Should().Be(0, console.Stderr);
        return console.Stdout.Split(' ', 3)[1].Trim();
    }

    private async Task<(string InReplyTo, MachineName To)> InReplyToOfNewestAsync(CancellationToken ct)
    {
        string listing = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["ls-tree", "-r", "--name-only", "main", "--", DecisionFolder], ct);
        string path = listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal).Last();
        Model decision = await _harness.ParseOnMainAsync(path, ct);
        return (decision.Header.InReplyTo!.Value, decision.Header.To);
    }
}
