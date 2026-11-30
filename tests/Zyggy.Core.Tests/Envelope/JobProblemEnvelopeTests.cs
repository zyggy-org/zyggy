using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Envelope;

/// <summary>
/// Spec 48 slice 3 (AC-12): the job kind <c>problem</c> — the hand-derived golden <c>job-problem</c> read back and signed to by the
/// factory, only with <c>worktree: true</c>, and with the model job's own fields allowed.
/// </summary>
public sealed class JobProblemEnvelopeTests
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static EnvelopeText Problem => EnvelopeText.From(Golden.Md("job-problem"));

    // AC-12: the factory writes kind problem, and the signed bytes equal the hand-derived golden.
    [Fact]
    public async Task CreateJob_KindProblem_SignsToTheGoldenBytes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var header = new EnvelopeHeader(
            Acme, EnvelopeId.Parse("01M8PF0000QJMS6AKNS351RKK9"), MachineName.Parse("central"), MachineName.Parse("home-laptop"), new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero));
        var fields = new JobFields(
            "shop",
            Agent: "shop-debugger",
            Worktree: true,
            AllowedTools: ["Read", "Grep", "Glob", "Edit", "Write", "Bash(zyggy recall *)"],
            TimeoutMinutes: 60,
            Description: "Checkout total wrong after coupon",
            Kind: JobKind.Problem,
            MaxTurns: 40);
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));

        // Act
        Model created = Model.CreateJob(header, fields, "The checkout total is wrong after a coupon is applied.\nSteps: add two items, apply SAVE10, the total drops by 20.\n"u8.ToArray());
        EnvelopeResult signed = await signer.SignAsync(created, TestKeys.Acme1, ct);

        // Assert
        EnvelopeWriter.Serialize(signed.Envelope!).Should().Equal(Golden.Md("job-problem"));
    }

    // AC-12: a problem job runs in a worktree only; without it the kind is refused.
    [Theory]
    [InlineData("false")]
    [InlineData(null)]
    public void Parse_ProblemWithoutWorktree_InvalidFieldKind(string? worktree)
    {
        // Arrange
        EnvelopeText job = worktree is null ? Problem.WithoutKey("worktree") : Problem.WithValue("worktree", worktree);

        // Act
        EnvelopeResult result = EnvelopeParser.Parse(job.ToBytes(), Acme);

        // Assert
        new { result.Rejection?.Reason, result.Rejection?.Field }
            .Should().BeEquivalentTo(new { Reason = (EnvelopeRejectionReason?)EnvelopeRejectionReason.InvalidField, Field = "kind" });
    }

    // AC-12: problem is a member of the closed kind list, and the refusal of an unknown kind names it.
    [Fact]
    public void Parse_UnknownKind_InvalidFieldKindNamingProblem()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Problem.WithValue("kind", "bogus").ToBytes(), Acme);

        // Assert
        new { result.Rejection?.Reason, result.Rejection?.Field, NamesProblem = result.Rejection?.Detail.EndsWith("must be model, fetch, command or problem", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Reason = (EnvelopeRejectionReason?)EnvelopeRejectionReason.InvalidField, Field = "kind", NamesProblem = true }, result.Rejection?.Detail);
    }

    // Behavior §2: model and continue are allowed on a problem job as on a model job (max_turns is in the golden).
    [Fact]
    public void Parse_ProblemWithModelAndContinue_Accepted()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Problem.WithKey("model", "claude-opus-5-5").WithKey("continue", "01M84NJ0AKCGQ6MQJBZXKEW9Q0").ToBytes(), Acme);

        // Assert
        result.Envelope?.Job.Should().BeEquivalentTo(new { Kind = JobKind.Problem, MaxTurns = 40, Model = "claude-opus-5-5" }, o => o.ExcludingMissingMembers(), result.Rejection?.ToString());
    }
}
