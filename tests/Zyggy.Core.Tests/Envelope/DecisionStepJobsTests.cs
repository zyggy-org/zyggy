using System.Text;

using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Envelope;

// Spec 70 AC-10 (BR-10): the optional decision field step_jobs — 1 to 4, on a next under a mandate for a step; the signed form is fixed.
public sealed class DecisionStepJobsTests
{
    private const string Name = "decision-step-jobs";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly EnvelopeId MandateId = EnvelopeId.Parse("01M9T710FFFFFFFFFFFFFFFFFF");

    private static readonly DecisionFields Fields = new(
        DecisionKind.Next,
        DecisionBasis.Reported,
        "zyggy mandate revoke 01M9T710FFFFFFFFFFFFFFFFFF",
        MandateId,
        "shop",
        "slice 2")
    {
        By = DecisionAuthor.Session,
        StepJobs = 2,
    };

    private static EnvelopeHeader Header => new(
        Acme,
        EnvelopeId.Parse("01MA9H00EEEEEEEEEEEEEEEEEE"),
        MachineName.Central,
        MachineName.Parse("home-laptop"),
        new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero),
        InReplyTo: MandateId);

    [Fact]
    public async Task Golden_CanonicalBytesAndSignatureEqualTheFiles_AndVerify()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));
        Model envelope = EnvelopeParser.Parse(Golden.Md(Name), Acme).Envelope!;

        // Act
        byte[] canonical = EnvelopeSigner.Canonicalize(envelope);
        EnvelopeResult signed = await signer.SignAsync(envelope, TestKeys.Acme1, ct);
        EnvelopeResult verified = await signer.ParseAndVerifyAsync(Golden.Md(Name), Acme, ct);

        // Assert
        (Encoding.UTF8.GetString(canonical), signed.Envelope!.Signature, verified.IsAccepted)
            .Should().Be((Encoding.UTF8.GetString(Golden.Canonical(Name)), "hmac-sha256:" + Golden.Sig(Name), true));
    }

    [Fact]
    public void Parse_Golden_StepJobsRead()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Golden.Md(Name), Acme);

        // Assert
        result.Envelope!.Decision.Should().BeEquivalentTo(Fields);
    }

    [Fact]
    public async Task CreateDecision_GoldenFields_SignsToTheGoldenBytes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));
        Model created = Model.CreateDecision(Header, Fields, Encoding.UTF8.GetBytes("The owner gave step 'slice 2' 2 more job(s).\n"));

        // Act
        EnvelopeResult signed = await signer.SignAsync(created, TestKeys.Acme1, ct);

        // Assert
        Encoding.UTF8.GetString(EnvelopeWriter.Serialize(signed.Envelope!)).Should().Be(Encoding.UTF8.GetString(Golden.Md(Name)));
    }

    [Fact]
    public void Parse_WithoutTheField_NoExtraJobs()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithoutKey("step_jobs").ToBytes(), Acme);

        // Assert
        result.Envelope!.Decision!.StepJobs.Should().BeNull();
    }

    [Fact]
    public void CreateDecision_WithoutStepJobs_WritesNoKey()
    {
        // Act
        Model created = Model.CreateDecision(Header, Fields with { StepJobs = null }, Encoding.UTF8.GetBytes("x\n"));

        // Assert
        Encoding.UTF8.GetString(EnvelopeSigner.Canonicalize(created)).Should().NotContain("step_jobs:");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("5")]
    [InlineData("two")]
    public void Parse_OutOfRange_InvalidField(string wire)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("step_jobs", wire).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "step_jobs"));
    }

    [Fact]
    public void Parse_StepJobsOnAnAccept_DetailSaysWhereItBelongs()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("kind", "accept").ToBytes(), Acme);

        // Assert
        result.Rejection?.Detail.Should().Contain("is 1 to 4, on a next under a mandate that names a step");
    }

    [Theory]
    [InlineData("kind", "accept")]
    [InlineData("mandate", null)]
    [InlineData("step", null)]
    public void Parse_NotANextForAStepOfAMandate_InvalidField(string key, string? value)
    {
        // Arrange
        EnvelopeText text = EnvelopeText.From(Golden.Md(Name));
        text = value is null ? text.WithoutKey(key) : text.WithValue(key, value);

        // Act
        EnvelopeResult result = EnvelopeParser.Parse(text.ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "step_jobs"));
    }
}
