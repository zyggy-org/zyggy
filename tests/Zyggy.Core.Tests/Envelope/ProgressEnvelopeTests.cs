using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Envelope;

/// <summary>
/// Spec 65 slice 1, AC-22 (BR-1): the <c>progress</c> envelope — the hand-derived goldens without optional fields and with <c>tool</c> and
/// <c>tool_since</c> parse to their fields, canonicalise and sign to their files, the factory signs the same fields to the golden bytes,
/// and every field rule refuses its dangerous variant naming the field.
/// </summary>
public sealed class ProgressEnvelopeTests
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly EnvelopeId JobId = EnvelopeId.Parse("01J8Y3N7Q2X9Z4A5B6C7D8E9F0");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static EnvelopeText Progress => EnvelopeText.From(Golden.Md("progress"));

    private static EnvelopeText WithTool => EnvelopeText.From(Golden.Md("progress-tool"));

    public static TheoryData<string, string, DateTimeOffset, ProgressFields> Created => new()
    {
        { "progress", "01M9A00000PPPPPPPPPPPPPPPP", At(10, 15, 0), new ProgressFields(3, At(10, 3, 0), 12, 60, 7, 60, At(10, 14, 30), 0) },
        {
            "progress-tool", "01M9A00000TTTTTTTTTTTTTTTT", At(10, 40, 0),
            new ProgressFields(9, At(10, 3, 0), 37, 60, 12, 60, At(10, 15, 10), 2, Tool: "Bash", ToolSince: At(10, 15, 10))
        },
    };

    // AC-22: the golden with a tool in flight reads back to every BR-1 field, from the running machine to Central, replying to the job.
    [Fact]
    public void Parse_ProgressToolGolden_TypedFields()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Golden.Md("progress-tool"), Acme);

        // Assert
        result.IsAccepted.Should().BeTrue(result.Rejection?.ToString());
        Model progress = result.Envelope!;
        new { progress.Type, progress.Header.From, progress.Header.To, progress.Header.InReplyTo, progress.Progress, progress.BodyText }.Should().BeEquivalentTo(new
        {
            Type = EnvelopeType.Progress,
            From = HomeLaptop,
            To = MachineName.Central,
            InReplyTo = JobId,
            Progress = new ProgressFields(9, At(10, 3, 0), 37, 60, 12, 60, At(10, 15, 10), 2, 0, "Bash", At(10, 15, 10)),
            BodyText = string.Empty,
        });
    }

    // AC-22: canonical bytes and signature are the hand-derived files (computed with HMAC-SHA256 outside the code), and each file verifies.
    [Theory]
    [InlineData("progress")]
    [InlineData("progress-tool")]
    [InlineData("progress-lines")]
    [InlineData("progress-facts")]
    public async Task ProgressGolden_CanonicalBytesAndSignatureEqualTheFiles_AndVerify(string name)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));
        Model envelope = EnvelopeParser.Parse(Golden.Md(name), Acme).Envelope!;

        // Act
        byte[] canonical = EnvelopeSigner.Canonicalize(envelope);
        EnvelopeResult signed = await signer.SignAsync(envelope, TestKeys.Acme1, ct);
        EnvelopeResult verified = await signer.ParseAndVerifyAsync(Golden.Md(name), Acme, ct);

        // Assert
        new { Canonical = canonical, signed.Envelope!.Signature, verified.IsAccepted }.Should().BeEquivalentTo(
            new { Canonical = Golden.Canonical(name), Signature = "hmac-sha256:" + Golden.Sig(name), IsAccepted = true });
    }

    // AC-22 / BR-1: the factory writes the optional fields only when they have a value, and signs to the golden's exact bytes.
    [Theory]
    [MemberData(nameof(Created))]
    public async Task CreateProgress_SameFields_SignsToTheGoldenBytes(string name, string id, DateTimeOffset created, ProgressFields fields)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));

        // Act
        EnvelopeResult signed = await signer.SignAsync(Model.CreateProgress(Header(id, created), fields), TestKeys.Acme1, ct);

        // Assert
        EnvelopeWriter.Serialize(signed.Envelope!).Should().Equal(Golden.Md(name));
    }

    // AC-22 (slice 3): the record with the job's lines reads back to decided_total, lines_withheld and its body, data only.
    [Fact]
    public void Parse_ProgressLinesGolden_DecidedTotalWithheldAndBody()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Golden.Md("progress-lines"), Acme);

        // Assert
        result.IsAccepted.Should().BeTrue(result.Rejection?.ToString());
        new { result.Envelope!.Progress, result.Envelope.BodyText }.Should().BeEquivalentTo(new
        {
            Progress = new ProgressFields(4, At(10, 3, 0), 15, 60, 9, 60, At(10, 17, 45), 0, 1, LinesWithheld: 2),
            BodyText = LinesBody,
        });
    }

    // AC-22 (slice 3): the factory signs the same fields and body to the golden's exact bytes.
    [Fact]
    public async Task CreateProgress_LinesGoldenFields_SignsToTheGoldenBytes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));
        var fields = new ProgressFields(4, At(10, 3, 0), 15, 60, 9, 60, At(10, 17, 45), 0, 1, LinesWithheld: 2);

        // Act
        EnvelopeResult signed = await signer.SignAsync(
            Model.CreateProgress(Header("01M9A00000SSSSSSSSSSSSSSSS", At(10, 18, 0)), fields, System.Text.Encoding.UTF8.GetBytes(LinesBody)), TestKeys.Acme1, ct);

        // Assert
        EnvelopeWriter.Serialize(signed.Envelope!).Should().Equal(Golden.Md("progress-lines"));
    }

    // Spec 67 AC-4 (BR-4): the record with what changed reads back to commits, files_touched and the two test numbers.
    [Fact]
    public void Parse_ProgressFactsGolden_CommitsFilesAndTests()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Golden.Md("progress-facts"), Acme);

        // Assert
        result.IsAccepted.Should().BeTrue(result.Rejection?.ToString());
        result.Envelope!.Progress.Should().BeEquivalentTo(FactsFields);
    }

    // Spec 67 AC-4 (BR-4): the factory writes the four new facts only with a value and signs to the golden's exact bytes.
    [Fact]
    public async Task CreateProgress_FactsGoldenFields_SignsToTheGoldenBytes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));

        // Act
        EnvelopeResult signed = await signer.SignAsync(
            Model.CreateProgress(
                new EnvelopeHeader(Acme, EnvelopeId.Parse("01M9A00000FFFFFFFFFFFFFFFF"), HomeLaptop, MachineName.Central, new DateTimeOffset(2026, 12, 12, 10, 20, 0, TimeSpan.Zero), InReplyTo: JobId),
                FactsFields,
                System.Text.Encoding.UTF8.GetBytes("step 10:18Z running the unit tests\n")),
            TestKeys.Acme1,
            ct);

        // Assert
        EnvelopeWriter.Serialize(signed.Envelope!).Should().Equal(Golden.Md("progress-facts"));
    }

    // Spec 67 BR-4: the new counts are 0 or more, and the two test numbers come together.
    [Theory]
    [InlineData("commits", "-1", "commits")]
    [InlineData("files_touched", "-1", "files_touched")]
    [InlineData("tests_passed", "x", "tests_passed")]
    public void Parse_ProgressFactBreaksItsRule_InvalidFieldNamed(string key, string value, string field)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md("progress-facts")).WithValue(key, value).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, field));
    }

    // Spec 67 BR-4: one test number alone is refused, naming the other.
    [Theory]
    [InlineData("tests_passed", "tests_failed")]
    [InlineData("tests_failed", "tests_passed")]
    public void Parse_ProgressOneTestNumberAlone_Refused(string key, string missing)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md("progress-facts")).WithoutKey(missing).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, key));
    }

    private static readonly ProgressFields FactsFields =
        new(5, new DateTimeOffset(2026, 12, 12, 10, 3, 0, TimeSpan.Zero), 17, 60, 11, 60, new DateTimeOffset(2026, 12, 12, 10, 19, 30, TimeSpan.Zero), 0, 1)
        {
            Commits = 3,
            FilesTouched = 5,
            TestsPassed = 41,
            TestsFailed = 2,
        };

    private const string LinesBody =
        "step 10:12Z slice 2: writing the scaffold script tests\n"
        + "decided 10:14Z which folder -> tests/unit, because the spec names it\n"
        + "step 10:17Z suite red on 3 tests, fixing\n";

    // BR-1: each rule of the form refuses its dangerous variant, naming the field.
    [Theory]
    [InlineData("to", "home-laptop", "to")]
    [InlineData("seq", "0", "seq")]
    [InlineData("turns", "-1", "turns")]
    [InlineData("max_turns", "0", "max_turns")]
    [InlineData("limit_minutes", "0", "limit_minutes")]
    [InlineData("elapsed_minutes", "-1", "elapsed_minutes")]
    [InlineData("blocked", "-1", "blocked")]
    [InlineData("decided_total", "-1", "decided_total")]
    [InlineData("last_activity", "yesterday", "last_activity")]
    [InlineData("tool", "Bash rm", "tool")]
    public void Parse_ProgressFieldBreaksItsRule_InvalidFieldNamed(string key, string value, string field)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(WithTool.WithValue(key, value).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, field));
    }

    // BR-1: the mandatory fields are named when missing; in_reply_to is the job and always present.
    [Theory]
    [InlineData("in_reply_to")]
    [InlineData("seq")]
    [InlineData("started")]
    [InlineData("elapsed_minutes")]
    [InlineData("limit_minutes")]
    [InlineData("turns")]
    [InlineData("max_turns")]
    [InlineData("last_activity")]
    [InlineData("blocked")]
    [InlineData("decided_total")]
    public void Parse_ProgressWithoutMandatoryField_MissingFieldNamed(string key)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Progress.WithoutKey(key).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.MissingField, key));
    }

    // BR-1: tool and tool_since come together, both or neither.
    [Theory]
    [InlineData("tool", "Bash")]
    [InlineData("tool_since", "2026-12-07T10:15:10Z")]
    public void Parse_ProgressToolOrSinceAlone_Refused(string key, string value)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Progress.WithKey(key, value).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, key));
    }

    // BR-1: a 64-character tool name with its tool_since is accepted; 65 characters is refused.
    [Theory]
    [InlineData(64, true)]
    [InlineData(65, false)]
    public void Parse_ProgressToolNameLength_AcceptedUpTo64(int length, bool accepted)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(WithTool.WithValue("tool", new string('x', length - 1) + "1").ToBytes(), Acme);

        // Assert
        result.IsAccepted.Should().Be(accepted);
    }

    // BR-4: the body is at most 25 lines of at most 260 characters.
    [Theory]
    [InlineData(25, 260, true)]
    [InlineData(26, 10, false)]
    [InlineData(1, 261, false)]
    public void Parse_ProgressBodySize_AcceptedWithinTheBound(int lines, int width, bool accepted)
    {
        // Arrange
        string body = string.Concat(Enumerable.Repeat(new string('w', width) + "\n", lines));

        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Progress.WithBody(System.Text.Encoding.UTF8.GetBytes(body)).ToBytes(), Acme);

        // Assert
        result.IsAccepted.Should().Be(accepted);
    }

    private static EnvelopeHeader Header(string id, DateTimeOffset created) =>
        new(Acme, EnvelopeId.Parse(id), HomeLaptop, MachineName.Central, created, InReplyTo: JobId);

    private static DateTimeOffset At(int hour, int minute, int second) => new(2026, 12, 7, hour, minute, second, TimeSpan.Zero);
}
