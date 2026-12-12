using System.Text;

using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Envelope;

// Spec 67 AC-6 (BR-6): the optional report field work_status — done, only beside a status that is not done — and its wording.
public sealed class ReportWorkStatusTests
{
    private const string Name = "report-work-status";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly ReportFields Fields = new(
        ReportStatus.Failed,
        "git_error",
        Finished: new DateTimeOffset(2026, 12, 12, 10, 44, 30, TimeSpan.Zero),
        WorkStatus: ReportStatus.Done);

    private static EnvelopeHeader Header => new(
        Acme,
        EnvelopeId.Parse("01M9N2H0HHHHHHHHHHHHHHHHHH"),
        MachineName.Parse("home-laptop"),
        MachineName.Central,
        new DateTimeOffset(2026, 12, 12, 10, 45, 0, TimeSpan.Zero),
        InReplyTo: EnvelopeId.Parse("01M9N1Z0GGGGGGGGGGGGGGGGGG"));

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
    public void Parse_Golden_WorkStatusDone()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Golden.Md(Name), Acme);

        // Assert
        result.Envelope!.Report.Should().BeEquivalentTo(Fields);
    }

    [Fact]
    public async Task CreateReport_GoldenFields_SignsToTheGoldenBytes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));
        Model created = Model.CreateReport(Header, Fields, Encoding.UTF8.GetBytes(Body));

        // Act
        EnvelopeResult signed = await signer.SignAsync(created, TestKeys.Acme1, ct);

        // Assert
        Encoding.UTF8.GetString(EnvelopeWriter.Serialize(signed.Envelope!)).Should().Be(Encoding.UTF8.GetString(Golden.Md(Name)));
    }

    // A report without the field, as every older node writes it, has none.
    [Fact]
    public void Parse_ReportWithoutTheField_NoWorkStatus()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithoutKey("work_status").ToBytes(), Acme);

        // Assert
        result.Envelope!.Report!.WorkStatus.Should().BeNull();
    }

    [Theory]
    [InlineData("work_status", "failed")]
    [InlineData("work_status", "yes")]
    public void Parse_WorkStatusNotDone_InvalidField(string key, string value)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue(key, value).ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "work_status"));
    }

    [Fact]
    public void Parse_WorkStatusBesideStatusDone_InvalidField()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(EnvelopeText.From(Golden.Md(Name)).WithValue("status", "done").WithoutKey("reason").ToBytes(), Acme);

        // Assert
        (result.Rejection?.Reason, result.Rejection?.Field).Should().Be((EnvelopeRejectionReason.InvalidField, "work_status"));
    }

    [Theory]
    [InlineData(ReportStatus.Done, null, ReportStatus.Done)]
    [InlineData(ReportStatus.Failed, "git_error", ReportStatus.Failed)]
    public void CreateReport_WorkStatusBreaksItsRule_Throws(ReportStatus status, string? reason, ReportStatus work)
    {
        // Act
        Action act = () => Model.CreateReport(Header, new ReportFields(status, reason, WorkStatus: work), ReadOnlyMemory<byte>.Empty);

        // Assert
        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("work_status");
    }

    // BR-6: the wording names the first line that says what failed, never the model's own text before it.
    [Theory]
    [InlineData("summary: fine\ngit_error: commit (fatal: lock)\nworktree kept at x\n", "work done, housekeeping failed: git_error: commit (fatal: lock)")]
    [InlineData("summary: fine\nbranch zyggy/a pushed at 1\nbranch feature/x not changed: push refused\n", "work done, housekeeping failed: branch feature/x not changed: push refused")]
    [InlineData("summary: fine\r\nbranch zyggy/a kept locally, not pushed: push\r\n", "work done, housekeeping failed: branch zyggy/a kept locally, not pushed: push")]
    [InlineData("summary: fine\n", "work done, housekeeping failed: git_error")]
    public void For_WorkDoneReport_WordsWithTheFirstFailureLine(string body, string expected)
    {
        // Act
        string? words = WorkStatusWording.For(Fields, body);

        // Assert
        words.Should().Be(expected);
    }

    [Fact]
    public void For_LongGitLine_CutTo200Characters()
    {
        // Act
        string? words = WorkStatusWording.For(Fields, "git_error: " + new string('x', 300) + "\n");

        // Assert
        words.Should().Be("work done, housekeeping failed: git_error: " + new string('x', 189));
    }

    [Theory]
    [InlineData(ReportStatus.Failed, null)]
    [InlineData(ReportStatus.Timeout, null)]
    public void For_NoWorkStatus_Null(ReportStatus status, ReportStatus? work)
    {
        // Act
        string? words = WorkStatusWording.For(new ReportFields(status, "git_error", WorkStatus: work), "git_error: commit (x)\n");

        // Assert
        words.Should().BeNull();
    }

    [Fact]
    public void For_NullBody_FallsBackToTheReason()
    {
        // Act
        string? words = WorkStatusWording.For(Fields, null);

        // Assert
        words.Should().Be("work done, housekeeping failed: git_error");
    }

    private const string Body = "## REPORT\nsummary: The slice is built.\ngit_error: commit (fatal: Unable to create 'index.lock': File exists.)\nworktree kept at /home/alice/zyggy/worktrees/01M9N1Z0GGGGGGGGGGGGGGGGGG\n";
}
