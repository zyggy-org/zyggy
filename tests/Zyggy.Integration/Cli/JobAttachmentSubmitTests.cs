using System.Security.Cryptography;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 62 slice 8, AC-15: <c>zyggy submit --attach &lt;file&gt;</c> from <c>central</c>'s <c>node.json</c> over the sender clone, on the bare
/// repository: the job and <c>jobs/&lt;id&gt;.att</c> land in one commit with the signed <c>file_name</c> and <c>file_sha256</c>; a target
/// without the <c>attach</c> capability, a file above <c>jobs.attachMaxBytes</c> and <c>--attach</c> with <c>--fetch</c>, <c>--command</c> or
/// <c>--session</c> are refused with exit 2 and nothing written.
/// </summary>
public sealed class JobAttachmentSubmitTests : IAsyncLifetime
{
    private const string Body = "Read the attached brief and finish with a REPORT section.\n";

    private static readonly byte[] Brief = "Notes for the cart feature.\nTotals in EUR.\n"u8.ToArray();

    private CliHarness _harness = null!;

    private string _file = null!;

    public async ValueTask InitializeAsync()
    {
        _harness = await CliHarness.CreateAsync(CancellationToken.None);
        string folder = _harness.Scratch.File("outbox");
        Directory.CreateDirectory(folder);
        _file = Path.Combine(folder, "brief.txt");
        await File.WriteAllBytesAsync(_file, Brief);
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-15: the job and its file in one commit; the job's signed front matter names and hashes the file.
    [Fact]
    public async Task SubmitAttach_TargetAdvertisesAttach_JobAndFileInOneCommitSignedNameAndHash()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync([RegistryDocument.AttachCapability], ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", "shop", "--attach", _file, Body], _harness.CentralNodeJson, ct: ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        var id = EnvelopeId.Parse(console.Stdout.Split(' ')[1]);
        string jobPath = BusPaths.EnvelopeFile(BusPaths.Jobs(CliHarness.Acme, CliHarness.HomeLaptop), id);
        string attachmentPath = BusPaths.AttachmentFile(new BusFile(jobPath, id));
        Model job = await _harness.ParseOnMainAsync(jobPath, ct);
        string committed = await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["show", "--name-only", "--format=%s", "main"], ct);
        new
        {
            job.Job!.FileName,
            job.Job.FileSha256,
            Attached = await _harness.Bus.ShowBytesAsync(attachmentPath, ct),
            Commit = committed.Split('\n', StringSplitOptions.RemoveEmptyEntries),
        }.Should().BeEquivalentTo(new
        {
            FileName = "brief.txt",
            FileSha256 = Convert.ToHexStringLower(SHA256.HashData(Brief)),
            Attached = Brief,
            Commit = new[] { $"acme job {id.Value} central→home-laptop", jobPath, attachmentPath },
        });
    }

    // AC-15: an older node would run the job without the file; a target whose registry does not advertise attach is refused.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SubmitAttach_TargetWithoutAttachCapability_ExitTwoNothingWritten(bool registryPresent)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        if (registryPresent)
        {
            await SeedRegistryAsync([RegistryDocument.CommandCapability, RegistryDocument.FetchCapability, RegistryDocument.ModelCapability], ct);
        }

        int before = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", "shop", "--attach", _file, Body], _harness.CentralNodeJson, ct: ct);

        // Assert
        new { Exit = exit, Commits = await _harness.CommitCountOnMainAsync(ct), console.Stderr, console.Stdout }.Should().BeEquivalentTo(new
        {
            Exit = 2,
            Commits = before,
            Stderr = "zyggy: refused: --attach: machine home-laptop does not advertise the attach capability in its registry file\n",
            Stdout = string.Empty,
        });
    }

    // AC-15: the sender's own jobs.attachMaxBytes is checked before anything is written.
    [Fact]
    public async Task SubmitAttach_FileAboveSendersCap_ExitTwoNothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync([RegistryDocument.AttachCapability], ct);
        string capped = _harness.WriteNodeJson(CliHarness.Central, _harness.Bus.SenderDir, "central-capped", extraTopLevelJson: "\"jobs\": { \"attachMaxBytes\": 10 }");
        int before = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", "shop", "--attach", _file, Body], capped, ct: ct);

        // Assert
        new { Exit = exit, Commits = await _harness.CommitCountOnMainAsync(ct), console.Stderr }.Should().BeEquivalentTo(new
        {
            Exit = 2,
            Commits = before,
            Stderr = $"zyggy: --attach: brief.txt is {Brief.Length} bytes, above jobs.attachMaxBytes (10)\n",
        });
    }

    // AC-15: a file that is not there is refused before anything is written.
    [Fact]
    public async Task SubmitAttach_FileMissing_ExitTwoNothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync([RegistryDocument.AttachCapability], ct);
        string missing = Path.Combine(Path.GetDirectoryName(_file)!, "missing.txt");
        int before = await _harness.CommitCountOnMainAsync(ct);

        // Act
        var (exit, console) = await _harness.RunAsync(["submit", "--to", "home-laptop", "--project", "shop", "--attach", missing, Body], _harness.CentralNodeJson, ct: ct);

        // Assert
        new { Exit = exit, Commits = await _harness.CommitCountOnMainAsync(ct), console.Stderr }
            .Should().BeEquivalentTo(new { Exit = 2, Commits = before, Stderr = $"zyggy: --attach: {missing}: no such file\n" });
    }

    // AC-15: a file travels with a model job only: never with a fetch, a command or a session delivery.
    [Theory]
    [InlineData("--fetch")]
    [InlineData("--command")]
    [InlineData("--session")]
    [InlineData("--session without --mandate")]
    public async Task SubmitAttach_WithModelFreeKindOrSession_ExitTwoNothingWritten(string option)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedRegistryAsync([RegistryDocument.AttachCapability, RegistryDocument.CommandCapability, RegistryDocument.FetchCapability], ct);
        int before = await _harness.CommitCountOnMainAsync(ct);
        string[] args = option switch
        {
            "--fetch" => ["submit", "--to", "home-laptop", "--project", "shop", "--fetch", "docs/plan.md", "--attach", _file],
            "--command" => ["submit", "--to", "home-laptop", "--project", "shop", "--command", "run-tests", "--attach", _file],
            "--session without --mandate" => ["submit", "--to", "home-laptop", "--project", "shop", "--session", "--attach", _file, Body],
            _ => ["submit", "--to", "home-laptop", "--mandate", "01M84NJ0AKCGQ6MQJBZXKEW9Q0", "--kind", "build", "--step", "one", "--session", "--attach", _file],
        };

        // Act
        var (exit, console) = await _harness.RunAsync(args, _harness.CentralNodeJson, ct: ct);

        // Assert
        new { Exit = exit, Commits = await _harness.CommitCountOnMainAsync(ct), console.Stderr }.Should().BeEquivalentTo(new
        {
            Exit = 2,
            Commits = before,
            Stderr = "zyggy: submit: --attach is for a model job: not with --fetch, --command, --mandate or --session\n",
        });
    }

    private Task SeedRegistryAsync(IReadOnlyList<string> capabilities, CancellationToken ct)
    {
        MachineName machine = CliHarness.HomeLaptop;
        var document = new RegistryDocument(CliHarness.Acme, machine, RegistryOsExtensions.Current(), null, null, null, []) { Capabilities = capabilities };
        return _harness.Bus.SeedRawFileAsync(BusPaths.Registry(CliHarness.Acme, machine), document.Serialize(), "acme registry " + machine.Value, ct);
    }
}
