using System.Text;

using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Envelope;

// Spec 67 AC-15 (BR-14): the optional mandate field renews — the id of the mandate this one renews.
public sealed class MandateRenewsTests
{
    private const string Name = "mandate-renews";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly EnvelopeId Old = EnvelopeId.Parse("01M7F1M0FFFFFFFFFFFFFFFFFF");

    private static readonly MandateFields Fields = new(
        "calizr",
        "Build the booking pool as the approved spec says",
        ["Read", "Edit", "Bash(dotnet test *)"],
        12,
        new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero),
        "_specs/12-booking-pool.md",
        "9f2c1ab0c3d4e5f60718293a4b5c6d7e8f901234",
        ["feature/12-booking-pool"])
    {
        Renews = Old,
    };

    private static EnvelopeHeader Header => new(
        Acme,
        EnvelopeId.Parse("01M7KP3G00GGGGGGGGGGGGGGGG"),
        MachineName.Central,
        MachineName.Parse("home-laptop"),
        new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero),
        EnvelopePriority.Normal);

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
    public void Parse_Golden_Renews()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Golden.Md(Name), Acme);

        // Assert
        result.Envelope!.Mandate.Should().BeEquivalentTo(Fields);
    }

    [Fact]
    public async Task CreateMandate_GoldenFields_SignsToTheGoldenBytes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));

        // Act
        EnvelopeResult signed = await signer.SignAsync(Model.CreateMandate(Header, Fields), TestKeys.Acme1, ct);

        // Assert
        Encoding.UTF8.GetString(EnvelopeWriter.Serialize(signed.Envelope!)).Should().Be(Encoding.UTF8.GetString(Golden.Md(Name)));
    }

    // A mandate without the field, as every mandate before this spec, renews none, and writing one adds no key.
    [Fact]
    public void Parse_MandateWithoutTheField_RenewsNone()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Golden.Md("mandate"), Acme);

        // Assert
        result.Envelope!.Mandate!.Renews.Should().BeNull();
    }

    [Fact]
    public void Parse_RenewsAList_InvalidField()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("renews", "[01M7F1M0FFFFFFFFFFFFFFFFFF]").ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "renews"));
    }

    [Theory]
    [InlineData("not-a-ulid")]
    [InlineData("01M7KP3G00GGGGGGGGGGGGGGGG")]
    public void Parse_RenewsNotAnotherMandatesId_InvalidField(string value)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("renews", value).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "renews"));
    }
}
