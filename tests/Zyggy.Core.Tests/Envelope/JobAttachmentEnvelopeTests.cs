using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Envelope;

/// <summary>
/// Spec 62 slice 8, AC-21: the optional job fields <c>file_name</c> and <c>file_sha256</c> — typed parse of the hand-derived golden
/// <c>job-attach</c>, the factory signing to its exact bytes, a job without them read as today, and the parse-time refusals.
/// </summary>
public sealed class JobAttachmentEnvelopeTests
{
    private const string Sha = "4e94d4c36598084ba6cba3ed2ca74e3f17827800b0bf521534f8cc68d9169f91";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static EnvelopeText Job => EnvelopeText.From(Golden.Md("job"));

    // AC-21: the golden reads back the file's name and hash.
    [Fact]
    public void Parse_GoldenJobAttach_YieldsFileNameAndSha()
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Golden.Md("job-attach"), Acme);

        // Assert
        new { result.Envelope?.Job?.FileName, result.Envelope?.Job?.FileSha256 }
            .Should().BeEquivalentTo(new { FileName = "brief.txt", FileSha256 = Sha }, result.Rejection?.ToString());
    }

    // AC-21: the factory writes both fields, and the signed bytes equal the hand-derived golden.
    [Fact]
    public async Task CreateJob_WithFileNameAndSha_SignsToTheGoldenBytes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var header = new EnvelopeHeader(
            Acme, EnvelopeId.Parse("01M84NJ0AKCGQ6MQJBZXKEW9Q2"), MachineName.Parse("central"), MachineName.Parse("home-laptop"), new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero));
        var fields = new JobFields("shop", FileName: "brief.txt", FileSha256: Sha);
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));

        // Act
        Model created = Model.CreateJob(header, fields, "Read the attached brief and finish with a REPORT section.\n"u8.ToArray());
        EnvelopeResult signed = await signer.SignAsync(created, TestKeys.Acme1, ct);

        // Assert
        EnvelopeWriter.Serialize(signed.Envelope!).Should().Equal(Golden.Md("job-attach"));
    }

    public static TheoryData<string, string?, string?, string> BadFiles => new()
    {
        { "a name with a slash", "docs/brief.txt", Sha, "file_name" },
        { "a name of 201 characters", new string('a', 201), Sha, "file_name" },
        { "an upper-case hash", "brief.txt", Sha.ToUpperInvariant(), "file_sha256" },
        { "a hash of 63 characters", "brief.txt", Sha[..63], "file_sha256" },
        { "a name without a hash", "brief.txt", null, "file_sha256" },
        { "a hash without a name", null, Sha, "file_name" },
    };

    // AC-21: the shapes a job's file fields must have, as a report's (spec 59).
    [Theory]
    [MemberData(nameof(BadFiles))]
    public void Parse_FileFieldsBreakingTheirRule_InvalidFieldNamingIt(string because, string? name, string? sha, string field)
    {
        // Arrange
        EnvelopeText job = Job;
        job = name is null ? job : job.WithKey("file_name", name);
        job = sha is null ? job : job.WithKey("file_sha256", sha);

        // Act
        EnvelopeRejection rejection = Reject(job.ToBytes());

        // Assert
        new { rejection.Reason, rejection.Field }.Should().BeEquivalentTo(new { Reason = EnvelopeRejectionReason.InvalidField, Field = field }, because);
    }

    // AC-21: a fetch or command job runs no model, so a file never travels with one.
    [Theory]
    [InlineData("fetch")]
    [InlineData("command")]
    public void Parse_ModelFreeKindWithFile_InvalidFieldFileName(string kind)
    {
        // Arrange
        EnvelopeText job = kind == "fetch"
            ? Job.WithKey("kind", "fetch").WithKey("fetch_path", "a.txt")
            : Job.WithKey("kind", "command").WithKey("command", "build");

        // Act
        EnvelopeRejection rejection = Reject(job.WithKey("file_name", "brief.txt").WithKey("file_sha256", Sha).ToBytes());

        // Assert
        new { rejection.Reason, rejection.Field }.Should().BeEquivalentTo(new { Reason = EnvelopeRejectionReason.InvalidField, Field = "file_name" });
    }

    // AC-21: the factory refuses what the parser refuses, so no sender can sign such a job.
    [Theory]
    [InlineData("a/b.txt", Sha, "file_name")]
    [InlineData("brief.txt", null, "file_sha256")]
    public void CreateJob_FileFieldBreakingItsRule_ThrowsArgumentExceptionNamingIt(string? name, string? sha, string field)
    {
        // Arrange
        var header = new EnvelopeHeader(Acme, EnvelopeId.Parse("01M84NJ0AKCGQ6MQJBZXKEW9Q2"), MachineName.Parse("central"), MachineName.Parse("home-laptop"), DateTimeOffset.UnixEpoch);

        // Act
        Action act = () => Model.CreateJob(header, new JobFields("shop", FileName: name, FileSha256: sha), "x\n"u8.ToArray());

        // Assert
        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be(field);
    }

    private static EnvelopeRejection Reject(byte[] file)
    {
        EnvelopeResult result = EnvelopeParser.Parse(file, Acme);
        result.IsAccepted.Should().BeFalse();
        return result.Rejection!;
    }
}
