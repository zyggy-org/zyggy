using System.Text;

using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Envelope;

// Spec 70 AC-12 (BR-11, D8): the optional mandate list missing_needs — the work's calls the ceiling did not cover at the grant.
public sealed class MandateMissingNeedsTests
{
    private const string Name = "mandate-missing-needs";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MandateFields Fields = new(
        "shop",
        "Build the booking pool as the approved spec says",
        ["Read", "Write", "Bash(git *)"],
        12,
        new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero),
        "_specs/12-booking-pool.md",
        "9f2c1ab0c3d4e5f60718293a4b5c6d7e8f901234",
        ["feature/12-booking-pool"])
    {
        MissingNeeds = ["build: Edit", "build: Bash: dotnet test x", "correct: Edit"],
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
    public void Parse_Golden_MissingNeeds()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Golden.Md(Name), Acme);

        // Assert
        result.Envelope!.Mandate.Should().BeEquivalentTo(Fields, o => o.WithStrictOrdering());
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

    // A mandate without the field, as every mandate before this spec, reads with no missing needs, and writing it adds no key.
    [Fact]
    public void Parse_MandateWithoutTheField_NoneAndNoKeyWritten()
    {
        // Act
        MandateFields read = EnvelopeParser.Parse(Golden.Md("mandate"), Acme).Envelope!.Mandate!;
        string written = Encoding.UTF8.GetString(EnvelopeSigner.Canonicalize(Model.CreateMandate(Header, read)));

        // Assert
        (read.MissingNeeds.Count, written.Contains("missing_needs", StringComparison.Ordinal)).Should().Be((0, false));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("a scalar")]
    [InlineData("['']")]
    public void Parse_MissingNeedsBroken_InvalidField(string value)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("missing_needs", value).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "missing_needs"));
    }

    [Fact]
    public void Parse_FortyOneEntries_InvalidField()
    {
        // Arrange
        string value = "[" + string.Join(", ", Enumerable.Range(1, 41).Select(i => "e" + i)) + "]";

        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("missing_needs", value).ToBytes(), Acme);

        // Assert
        result.Rejection?.Field.Should().Be("missing_needs");
    }
}
