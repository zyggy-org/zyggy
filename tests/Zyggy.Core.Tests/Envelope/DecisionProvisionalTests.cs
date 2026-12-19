using System.Text;

using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Envelope;

// Spec 67 AC-12 (BR-12): the optional decision field provisional — true, only on an answer, correct or next under a mandate.
public sealed class DecisionProvisionalTests
{
    private const string Name = "decision-provisional";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly DecisionFields Fields = new(
        DecisionKind.Answer,
        DecisionBasis.Reported,
        "zyggy decide --reply-to this id --kind correct, the pool keeps one table per day",
        EnvelopeId.Parse("01M9T710FFFFFFFFFFFFFFFFFF"),
        "shop",
        "slice 2")
    {
        Provisional = true,
    };

    private static EnvelopeHeader Header => new(
        Acme,
        EnvelopeId.Parse("01M9T7S0EEEEEEEEEEEEEEEEEE"),
        MachineName.Central,
        MachineName.Parse("home-laptop"),
        new DateTimeOffset(2026, 12, 14, 11, 6, 0, TimeSpan.Zero),
        InReplyTo: EnvelopeId.Parse("01M9T7Q0DDDDDDDDDDDDDDDDDD"));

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
    public void Parse_Golden_Provisional()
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
        Model created = Model.CreateDecision(Header, Fields, Encoding.UTF8.GetBytes("Took the recommended option: one table per tenant. Work goes on; it stands unless the owner reverts it.\n"));

        // Act
        EnvelopeResult signed = await signer.SignAsync(created, TestKeys.Acme1, ct);

        // Assert
        Encoding.UTF8.GetString(EnvelopeWriter.Serialize(signed.Envelope!)).Should().Be(Encoding.UTF8.GetString(Golden.Md(Name)));
    }

    // A decision without the field, as every older Central writes it, is not provisional, and writing one adds no key.
    [Fact]
    public void Parse_DecisionWithoutTheField_NotProvisional()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithoutKey("provisional").ToBytes(), Acme);

        // Assert
        result.Envelope!.Decision!.Provisional.Should().BeFalse();
    }

    [Theory]
    [InlineData("kind", "accept")]
    [InlineData("kind", "escalate")]
    [InlineData("kind", "resume")]
    public void Parse_ProvisionalOnAnotherKind_InvalidField(string key, string value)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue(key, value).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "provisional"));
    }

    [Theory]
    [InlineData("correct")]
    [InlineData("next")]
    public void Parse_ProvisionalCorrectOrNext_Accepted(string kind)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("kind", kind).ToBytes(), Acme);

        // Assert
        result.Envelope!.Decision!.Provisional.Should().BeTrue();
    }

    [Fact]
    public void Parse_ProvisionalWithoutMandate_InvalidField()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithoutKey("mandate").ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "provisional"));
    }

    [Fact]
    public void Parse_ProvisionalNotABoolean_InvalidField()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("provisional", "maybe").ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "provisional"));
    }

    [Fact]
    public void Parse_ProvisionalFalse_NotProvisional()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("provisional", "false").WithValue("kind", "accept").ToBytes(), Acme);

        // Assert
        result.Envelope!.Decision!.Provisional.Should().BeFalse();
    }
}
