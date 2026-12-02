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
/// Spec 62 slice 10, AC-22 on the sender: a <c>project_add</c> request names the project the URL's last segment (or <c>--name</c>)
/// folds to, the submitter signs it with <c>kind</c>, <c>clone_url</c> and <c>dev_root</c> and writes it to a machine that advertises
/// <c>project_add</c>, and refuses one that does not, with nothing written.
/// </summary>
public sealed class ProjectAddSubmitterTests : IAsyncLifetime
{
    private const string Url = "https://git.example.test/alice/Shop_App.git";

    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Parse("central");

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly DateTimeOffset T = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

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

    // AC-22: the name the new project will have — --name, else the URL's last path segment without .git — folded by the registry rule.
    [Theory]
    [InlineData(Url, null, "shop-app")]
    [InlineData("git@git.example.test:alice/billing", null, "billing")]
    [InlineData("https://git.example.test/alice/billing.git/", null, "billing")]
    [InlineData(Url, "My Shop", "my-shop")]
    public void TryCreateProjectAdd_NameFromUrlOrOption_FoldedByRegistryRule(string url, string? name, string expected)
    {
        // Act
        JobRequestError? error = JobRequest.TryCreateProjectAdd("home-laptop", url, null, name, out JobRequest? request);

        // Assert
        new { error, request?.Project.Value, request?.Kind, request?.CloneUrl }
            .Should().BeEquivalentTo(new { error = (JobRequestError?)null, Value = expected, Kind = JobKind.ProjectAdd, CloneUrl = url });
    }

    // AC-22: a URL the parser would refuse, one that leaves no usable name, or a root that is not one line, is refused before anything
    // is signed.
    [Theory]
    [InlineData("-uhttps://git.example.test/alice/x.git", null, "clone_url")]
    [InlineData("https://git.example.test/alice/my repo.git", null, "clone_url")]
    [InlineData("https://git.example.test/alice/../bob/x.git", null, "clone_url")]
    [InlineData("https://git.example.test/alice/.git", null, "name")]
    [InlineData(Url, "!!!", "name")]
    [InlineData(Url, null, "dev_root", "")]
    [InlineData(Url, null, "dev_root", "/home/alice/src\n/etc")]
    public void TryCreateProjectAdd_UrlOrNameUnusable_RefusedNamingTheField(string url, string? name, string field, string? devRoot = null)
    {
        // Act
        JobRequestError? error = JobRequest.TryCreateProjectAdd("home-laptop", url, devRoot, name, out JobRequest? request);

        // Assert
        new { Field = error?.Field, request }.Should().BeEquivalentTo(new { Field = field, request = (JobRequest?)null });
    }

    // AC-22: to a machine that advertises project_add, the job is signed with kind, clone_url and dev_root and reads back as sent.
    [Fact]
    public async Task SubmitAsync_ProjectAddToMachineAdvertisingIt_SignedWithKindUrlAndRoot()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        WriteRegistry(["project-add"]); // the wire name of the capability (§4 registry file: a label), spelled out so the constant is pinned
        JobRequest.TryCreateProjectAdd("home-laptop", Url, "/home/alice/src", null, out JobRequest? request).Should().BeNull();

        // Act
        var submitted = (await Submitter().SubmitAsync(request!, ct)).Should().BeOfType<Submitted>().Subject;

        // Assert
        string jobPath = BusPaths.Resolve(_checkout.Root, BusPaths.EnvelopeFile(BusPaths.Jobs(Acme, HomeLaptop), submitted.Id));
        EnvelopeResult job = await new EnvelopeSigner(_store).ParseAndVerifyAsync(await File.ReadAllBytesAsync(jobPath, ct), Acme, ct);
        new { job.Envelope!.Job!.Project, job.Envelope.Job.Kind, job.Envelope.Job.CloneUrl, job.Envelope.Job.DevRoot }
            .Should().BeEquivalentTo(new { Project = "shop-app", Kind = JobKind.ProjectAdd, CloneUrl = Url, DevRoot = "/home/alice/src" });
    }

    // AC-22: an older node would run project_add as a model job; nothing reaches the bus for a target without the capability.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SubmitAsync_ProjectAddToMachineWithoutCapability_RefusedNothingWritten(bool registryPresent)
    {
        // Arrange
        if (registryPresent)
        {
            WriteRegistry([RegistryDocument.AttachCapability, RegistryDocument.CommandCapability, RegistryDocument.FetchCapability]);
        }

        JobRequest.TryCreateProjectAdd("home-laptop", Url, null, null, out JobRequest? request).Should().BeNull();

        // Act
        SubmitResult result = await Submitter().SubmitAsync(request!, TestContext.Current.CancellationToken);

        // Assert
        new { Refused = result.Should().BeOfType<SubmitRefused>().Subject, Files = _checkout.FilesUnder(BusPaths.Jobs(Acme, HomeLaptop)).Count, Calls = _processes.Calls.Count }
            .Should().BeEquivalentTo(new
            {
                Refused = new SubmitRefused("kind", "kind project_add: machine home-laptop does not advertise the project-add capability in its registry file"),
                Files = 0,
                Calls = 0,
            });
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
}
