using System.Security.Cryptography;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Registry;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Core.Tests.Registry;

namespace Zyggy.Core.Tests.Bus;

/// <summary>
/// Spec 62 slice 8, AC-15: the submitter writes <c>jobs/&lt;id&gt;.att</c> with the job in one commit, the job signed with the file's
/// <c>file_name</c> and <c>file_sha256</c>; it refuses a machine without the <c>attach</c> capability (nothing written), and the request
/// refuses a file above the sender's cap, a bad name, and a fetch, command or session job.
/// </summary>
public sealed class JobAttachmentSubmitterTests : IAsyncLifetime
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Parse("central");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly DateTimeOffset T = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

    private static readonly byte[] Brief = "Notes for the cart feature.\n"u8.ToArray();

    private readonly TempCheckout _checkout = new(Acme, Central);

    private readonly RecordingProcessRunner _processes = new();

    private readonly IBusProvider _provider = Substitute.For<IBusProvider>();

    private readonly FakeTimeProvider _clock = new(T);

    private InMemorySecretStore _store = null!;

    public async ValueTask InitializeAsync()
    {
        _store = await TestKeys.StoreWithBothAsync(CancellationToken.None);
        _provider.PullAsync(Arg.Any<CancellationToken>()).Returns(new BusSyncResult(true, string.Empty));
        _provider.PushAsync(Arg.Any<CancellationToken>()).Returns(new PushSucceeded());
    }

    public ValueTask DisposeAsync()
    {
        _checkout.Dispose();
        return ValueTask.CompletedTask;
    }

    // AC-15: the job and its .att in one add and one commit; the signed job names the file and carries its SHA-256.
    [Fact]
    public async Task SubmitAsync_AttachToMachineAdvertisingAttach_JobAndFileInOneCommitSignedNameAndHash()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        WriteRegistry(["attach"]); // the wire name of the capability (§4 registry file), spelled out so the constant is pinned

        // Act
        var submitted = (Submitted)await Submitter().SubmitAsync(AttachRequest(), ct);

        // Assert
        string jobPath = BusPaths.EnvelopeFile(BusPaths.Jobs(Acme, HomeLaptop), submitted.Id);
        string attachmentPath = BusPaths.AttachmentFile(new BusFile(jobPath, submitted.Id));
        EnvelopeResult job = await new EnvelopeSigner(_store).ParseAndVerifyAsync(await File.ReadAllBytesAsync(BusPaths.Resolve(_checkout.Root, jobPath), ct), Acme, ct);
        new
        {
            job.Envelope!.Job!.FileName,
            job.Envelope.Job.FileSha256,
            Attached = await File.ReadAllBytesAsync(BusPaths.Resolve(_checkout.Root, attachmentPath), ct),
            Added = _processes.CallsOf("add").Single().Arguments.Where(a => a.StartsWith("tenants/", StringComparison.Ordinal)).ToArray(),
            Commits = _processes.CallsOf("commit").Count(),
        }.Should().BeEquivalentTo(new
        {
            FileName = "brief.txt",
            FileSha256 = Convert.ToHexStringLower(SHA256.HashData(Brief)),
            Attached = Brief,
            Added = new[] { jobPath, attachmentPath },
            Commits = 1,
        });
    }

    // AC-15: an older node would run the job without its file; nothing reaches the bus for a target without the attach capability.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SubmitAsync_AttachToMachineWithoutAttachCapability_RefusedAttachNothingWritten(bool registryPresent)
    {
        // Arrange
        if (registryPresent)
        {
            WriteRegistry([RegistryDocument.CommandCapability, RegistryDocument.FetchCapability, RegistryDocument.ModelCapability]);
        }

        // Act
        SubmitResult result = await Submitter().SubmitAsync(AttachRequest(), TestContext.Current.CancellationToken);

        // Assert
        new { Refused = result.Should().BeOfType<SubmitRefused>().Subject, Files = _checkout.FilesUnder(BusPaths.Jobs(Acme, HomeLaptop)).Count, Calls = _processes.Calls.Count }
            .Should().BeEquivalentTo(new
            {
                Refused = new SubmitRefused("attach", "--attach: machine home-laptop does not advertise the attach capability in its registry file"),
                Files = 0,
                Calls = 0,
            });
    }

    // AC-15: the sender's cap, checked before anything is signed or written; a file of exactly the cap passes.
    [Theory]
    [InlineData(28, null)]
    [InlineData(27, "brief.txt is 28 bytes, above jobs.attachMaxBytes (27)")]
    public void TryWithAttachment_SizeAgainstCap_AcceptedUpToTheCap(int maxBytes, string? refusal)
    {
        // Act
        JobRequestError? error = ModelRequest().TryWithAttachment("brief.txt", Brief, maxBytes, out JobRequest? withFile);

        // Assert
        new { Error = error?.Detail, File = withFile?.Attachment?.Name }
            .Should().BeEquivalentTo(new { Error = refusal, File = refusal is null ? "brief.txt" : null });
    }

    [Fact]
    public void AttachmentTooLarge_NamesFileSizeAndCap()
    {
        // Act
        JobRequestError error = JobRequest.AttachmentTooLarge("brief.txt", 2_000_000, 1_048_576);

        // Assert
        error.Should().Be(new JobRequestError("--attach", "brief.txt is 2000000 bytes, above jobs.attachMaxBytes (1048576)"));
    }

    // AC-15: a file travels with a model job the node runs, never with a fetch, a command or a session delivery.
    [Theory]
    [InlineData("fetch")]
    [InlineData("command")]
    [InlineData("session")]
    public void TryWithAttachment_ModelFreeKindOrSession_RefusedAttach(string kind)
    {
        // Arrange
        JobRequest request = kind switch
        {
            "fetch" => ModelRequest() with { Kind = JobKind.Fetch, FetchPath = "docs/plan.md" },
            "command" => ModelRequest() with { Kind = JobKind.Command, Command = "run-tests" },
            _ => ModelRequest() with { Deliver = JobDelivery.Session },
        };

        // Act
        JobRequestError? error = request.TryWithAttachment("brief.txt", Brief, 1_048_576, out JobRequest? withFile);

        // Assert
        new { error, withFile }.Should().BeEquivalentTo(new
        {
            error = new JobRequestError("--attach", "a file travels with a model job only: not with a fetch, a command or a session delivery"),
            withFile = (JobRequest?)null,
        });
    }

    // AC-15: file_name is one path segment, as the parser reads it.
    [Theory]
    [InlineData("docs/brief.txt")]
    [InlineData("..")]
    [InlineData("")]
    public void TryWithAttachment_NameNotOneSegment_RefusedFileName(string name)
    {
        // Act
        JobRequestError? error = ModelRequest().TryWithAttachment(name, Brief, 1_048_576, out _);

        // Assert
        (error?.Field).Should().Be("file_name");
    }

    private void WriteRegistry(IReadOnlyList<string> capabilities)
    {
        var document = RegistryDocumentTests.Central() with { Tenant = Acme, Machine = HomeLaptop, Capabilities = capabilities };
        string path = BusPaths.Resolve(_checkout.Root, BusPaths.Registry(Acme, HomeLaptop));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, document.Serialize());
    }

    private JobSubmitter Submitter()
    {
        var git = new GitClient(_processes, new GitClientOptions { Identity = new GitIdentity("zyggy (central)", "central@zyggy.org") }, _clock);
        var signer = new EnvelopeSigner(_store);
        var bus = new BusRepository(git, _provider, new BusIdentity(Acme, Central), _checkout.Root, signer, _clock, () => 0, new RecordingLogger<BusRepository>());
        return new JobSubmitter(bus, signer, TestKeys.Acme1, _clock, new RecordingLogger<JobSubmitter>());
    }

    private static JobRequest ModelRequest()
    {
        JobRequest.TryCreate("home-laptop", "shop", null, null, null, null, "Read the attached brief.\n", out JobRequest? request).Should().BeNull();
        return request!;
    }

    private static JobRequest AttachRequest() => ModelRequest() with { Attachment = new JobAttachment("brief.txt", Brief) };
}
