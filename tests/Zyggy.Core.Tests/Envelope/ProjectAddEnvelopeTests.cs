using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Envelope;

/// <summary>
/// Spec 62 slice 10, AC-22: the job kind <c>project_add</c> with <c>clone_url</c> and the optional <c>dev_root</c> — typed parse of the
/// hand-derived goldens <c>job-project-add</c> and <c>job-project-add-root</c>, the factory signing to their exact bytes, and the
/// parse-time refusals: a forbidden field is <c>schema_unsupported</c> (AC-19), a field out of its kind or shape <c>invalid_field</c>.
/// </summary>
public sealed class ProjectAddEnvelopeTests
{
    private const string Url = "https://git.example.test/alice/shop.git";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static EnvelopeText ProjectAdd => EnvelopeText.From(Golden.Md("job-project-add"));

    private static EnvelopeText Job => EnvelopeText.From(Golden.Md("job"));

    // AC-22: both goldens read back the kind, the URL and the root; the routing fields stay those of any job.
    [Theory]
    [InlineData("job-project-add", null)]
    [InlineData("job-project-add-root", "/home/alice/src")]
    public void Parse_GoldenProjectAdd_YieldsKindUrlAndRoot(string golden, string? devRoot)
    {
        // Act
        EnvelopeResult result = EnvelopeParser.Parse(Golden.Md(golden), Acme);

        // Assert
        new { result.Envelope?.Job?.Project, result.Envelope?.Job?.Kind, result.Envelope?.Job?.CloneUrl, result.Envelope?.Job?.DevRoot, To = result.Envelope?.Header.To.Value }
            .Should().BeEquivalentTo(new { Project = "shop", Kind = JobKind.ProjectAdd, CloneUrl = Url, DevRoot = devRoot, To = "home-laptop" }, result.Rejection?.ToString());
    }

    // AC-22: the factory writes kind, clone_url and dev_root, and the signed bytes equal the hand-derived goldens.
    [Theory]
    [InlineData("job-project-add", null)]
    [InlineData("job-project-add-root", "/home/alice/src")]
    public async Task CreateJob_ProjectAdd_SignsToTheGoldenBytes(string golden, string? devRoot)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var header = new EnvelopeHeader(
            Acme, EnvelopeId.Parse("01M84NJ0AKCGQ6MQJBZXKEW9Q2"), MachineName.Parse("central"), MachineName.Parse("home-laptop"), new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero));
        var fields = new JobFields("shop", Kind: JobKind.ProjectAdd, CloneUrl: Url, DevRoot: devRoot);
        var signer = new EnvelopeSigner(await TestKeys.StoreWithBothAsync(ct));

        // Act
        Model created = Model.CreateJob(header, fields, "Add the project shop.\n"u8.ToArray());
        EnvelopeResult signed = await signer.SignAsync(created, TestKeys.Acme1, ct);

        // Assert
        EnvelopeWriter.Serialize(signed.Envelope!).Should().Equal(Golden.Md(golden));
    }

    // AC-19, AC-22: a field that makes no sense for a clone is refused when the job is read, schema_unsupported, naming the field.
    [Theory]
    [InlineData("worktree", "true")]
    [InlineData("agent", "planner")]
    [InlineData("allowed_tools", "[Read]")]
    [InlineData("branch", "feature/x")]
    [InlineData("base", "dev")]
    [InlineData("continue", "01M84NJ0AKCGQ6MQJBZXKEW9Q2")]
    [InlineData("file_name", "brief.txt")]
    [InlineData("file_sha256", "4e94d4c36598084ba6cba3ed2ca74e3f17827800b0bf521534f8cc68d9169f91")]
    public void Parse_ProjectAddWithForbiddenField_SchemaUnsupportedNamingIt(string field, string value)
    {
        // Act (worktree, absent, reads false; so every field is added to the golden without it)
        EnvelopeRejection rejection = Reject(ProjectAdd.WithoutKey("worktree").WithKey(field, value).ToBytes());

        // Assert
        new { rejection.Reason, rejection.Field }.Should().BeEquivalentTo(new { Reason = EnvelopeRejectionReason.SchemaUnsupported, Field = field });
    }

    public static TheoryData<string, string, string?, EnvelopeRejectionReason> BadFields => new()
    {
        { "a project_add without clone_url", "clone_url", null, EnvelopeRejectionReason.MissingField },
        { "a URL with a space", "clone_url", "'https://git.example.test/alice/my repo.git'", EnvelopeRejectionReason.InvalidField },
        { "a URL read as a git option", "clone_url", "-uhttps://git.example.test/alice/shop.git", EnvelopeRejectionReason.InvalidField },
        { "a URL with a .. segment", "clone_url", "https://git.example.test/alice/../bob/shop.git", EnvelopeRejectionReason.InvalidField },
        { "a project given as a path", "project", "/home/alice/src/shop", EnvelopeRejectionReason.InvalidField },
        { "a project that is not a registry name", "project", "Shop", EnvelopeRejectionReason.InvalidField },
    };

    // AC-22: the shapes clone_url and project must have on a project_add job.
    [Theory]
    [MemberData(nameof(BadFields))]
    public void Parse_ProjectAddFieldBreakingItsRule_RefusedNamingIt(string because, string field, string? value, EnvelopeRejectionReason reason)
    {
        // Arrange
        EnvelopeText job = value is null ? ProjectAdd.WithoutKey(field) : ProjectAdd.WithValue(field, value);

        // Act
        EnvelopeRejection rejection = Reject(job.ToBytes());

        // Assert
        new { rejection.Reason, rejection.Field }.Should().BeEquivalentTo(new { Reason = reason, Field = field }, because);
    }

    // AC-22: clone_url and dev_root belong to project_add alone.
    [Theory]
    [InlineData("clone_url", Url)]
    [InlineData("dev_root", "/home/alice/src")]
    public void Parse_ModelJobWithProjectAddField_InvalidFieldNamingIt(string field, string value)
    {
        // Act
        EnvelopeRejection rejection = Reject(Job.WithKey(field, value).ToBytes());

        // Assert
        new { rejection.Reason, rejection.Field }.Should().BeEquivalentTo(new { Reason = EnvelopeRejectionReason.InvalidField, Field = field });
    }

    private static EnvelopeRejection Reject(byte[] file)
    {
        EnvelopeResult result = EnvelopeParser.Parse(file, Acme);
        result.IsAccepted.Should().BeFalse();
        return result.Rejection!;
    }
}
