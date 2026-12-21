using System.Text;

using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Envelope;

// Spec 70 AC-13 (BR-6): the optional decision field by — node, run or session; the signed form is fixed.
public sealed class DecisionByTests
{
    private const string Name = "decision-by";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly DecisionFields Fields = new(
        DecisionKind.Accept,
        DecisionBasis.Verified,
        "zyggy decide --reply-to this id --kind correct",
        EnvelopeId.Parse("01M9T710FFFFFFFFFFFFFFFFFF"),
        "shop",
        "slice 2")
    {
        By = DecisionAuthor.Run,
    };

    private static EnvelopeHeader Header => new(
        Acme,
        EnvelopeId.Parse("01MA7H00EEEEEEEEEEEEEEEEEE"),
        MachineName.Central,
        MachineName.Parse("home-laptop"),
        new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero),
        InReplyTo: EnvelopeId.Parse("01MA7G00DDDDDDDDDDDDDDDDDD"));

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
    public void Parse_Golden_ByRun()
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
        Model created = Model.CreateDecision(Header, Fields, Encoding.UTF8.GetBytes("The verify's own run shows every criterion met.\n"));

        // Act
        EnvelopeResult signed = await signer.SignAsync(created, TestKeys.Acme1, ct);

        // Assert
        Encoding.UTF8.GetString(EnvelopeWriter.Serialize(signed.Envelope!)).Should().Be(Encoding.UTF8.GetString(Golden.Md(Name)));
    }

    [Theory]
    [InlineData("node", DecisionAuthor.Node)]
    [InlineData("run", DecisionAuthor.Run)]
    [InlineData("session", DecisionAuthor.Session)]
    public void Parse_EachWriter_Read(string wire, DecisionAuthor expected)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("by", wire).ToBytes(), Acme);

        // Assert
        result.Envelope!.Decision!.By.Should().Be(expected);
    }

    [Fact]
    public void Parse_DecisionWithoutTheField_NoWriter()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithoutKey("by").ToBytes(), Acme);

        // Assert
        result.Envelope!.Decision!.By.Should().BeNull();
    }

    [Fact]
    public void CreateDecision_WithoutWriter_WritesNoKey()
    {
        // Act
        Model created = Model.CreateDecision(Header, Fields with { By = null }, Encoding.UTF8.GetBytes("x\n"));

        // Assert
        Encoding.UTF8.GetString(EnvelopeSigner.Canonicalize(created)).Should().NotContain("by:");
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("Run")]
    public void Parse_UnknownWriter_InvalidField(string wire)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("by", wire).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "by"));
    }

    [Theory]
    [InlineData(DecisionAuthor.Node, "node")]
    [InlineData(DecisionAuthor.Run, "run")]
    [InlineData(DecisionAuthor.Session, "session")]
    public void ToWire_EveryMember_ItsString(DecisionAuthor member, string wire)
    {
        // Act
        string actual = EnvelopeWire.ToWire(member);

        // Assert
        actual.Should().Be(wire);
    }
}
