using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.DependencyInjection;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Integration.Cli;

/// <summary>
/// Spec 62 slice 9, AC-17 at Central: <c>zyggy sweep</c> in process on Central's checkout of a bare repository moves a stale claim's
/// <c>jobs/claimed/&lt;id&gt;.att</c> with the claim — back to <c>jobs/</c> on a re-queue, to <c>jobs/rejected/</c> when the claim does not
/// verify — and removes it with a claim that used its attempts.
/// </summary>
public sealed class JobAttachmentSweepTests : IAsyncLifetime
{
    private const string FileName = "brief.txt";

    /// <summary>How far ahead the verb's clock runs: a claim committed just now is past its 2-minute timeout + 15 min.</summary>
    private static readonly TimeSpan Ahead = TimeSpan.FromHours(1);

    private static readonly byte[] Brief = "Notes for the cart feature.\nTotals in EUR.\n"u8.ToArray();

    private CliHarness _harness = null!;

    public async ValueTask InitializeAsync() => _harness = await CliHarness.CreateAsync(CancellationToken.None);

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    // AC-17: the re-queue moves the file back to jobs/ beside the re-queued job, in the re-queue's commit.
    [Fact]
    public async Task Sweep_StaleClaimWithAttachment_RequeueMovesFileToJobs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Model job = await SeedClaimWithFileAsync(attempt: 1, mutate: null, ct);

        // Act
        var (exit, console) = await SweepAsync(ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        string queued = Attachment(BusPaths.Jobs(CliHarness.Acme, CliHarness.HomeLaptop), job.Header.Id);
        new
        {
            Queued = await _harness.Bus.ExistsOnMainAsync(queued, ct) ? await _harness.Bus.ShowBytesAsync(queued, ct) : null,
            Claimed = await _harness.Bus.ExistsOnMainAsync(Attachment(BusPaths.Claimed(CliHarness.Acme, CliHarness.HomeLaptop), job.Header.Id), ct),
            InCommit = await LastCommitTouchesAsync(queued, ct),
        }.Should().BeEquivalentTo(new { Queued = Brief, Claimed = false, InCommit = true });
    }

    // AC-17: a claim that used its attempts leaves with its file; nothing of the job is left.
    [Fact]
    public async Task Sweep_ExhaustedClaimWithAttachment_FileRemovedWithClaim()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Model job = await SeedClaimWithFileAsync(attempt: 3, mutate: null, ct);

        // Act
        var (exit, console) = await SweepAsync(ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        new
        {
            Claimed = await _harness.Bus.ExistsOnMainAsync(Attachment(BusPaths.Claimed(CliHarness.Acme, CliHarness.HomeLaptop), job.Header.Id), ct),
            Queued = await _harness.Bus.ExistsOnMainAsync(Attachment(BusPaths.Jobs(CliHarness.Acme, CliHarness.HomeLaptop), job.Header.Id), ct),
        }.Should().BeEquivalentTo(new { Claimed = false, Queued = false });
    }

    // AC-17: a claim that does not verify moves to jobs/rejected/ with its file — with Central's report, and without one when its sender
    // cannot be read.
    [Theory]
    [InlineData("Read the brief.", "Read the till.")]
    [InlineData("from: central\n", "")]
    public async Task Sweep_UnverifiedClaimWithAttachment_FileMovesToRejected(string original, string tampered)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Model job = await SeedClaimWithFileAsync(attempt: 1, mutate: b => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(b).Replace(original, tampered, StringComparison.Ordinal)), ct);

        // Act
        var (exit, console) = await SweepAsync(ct);

        // Assert
        exit.Should().Be(0, console.Stderr);
        string rejected = Attachment(BusPaths.Rejected(CliHarness.Acme, CliHarness.HomeLaptop), job.Header.Id);
        new
        {
            Rejected = await _harness.Bus.ExistsOnMainAsync(rejected, ct) ? await _harness.Bus.ShowBytesAsync(rejected, ct) : null,
            Claimed = await _harness.Bus.ExistsOnMainAsync(Attachment(BusPaths.Claimed(CliHarness.Acme, CliHarness.HomeLaptop), job.Header.Id), ct),
        }.Should().BeEquivalentTo(new { Rejected = Brief, Claimed = false });
    }

    private static string Attachment(string folder, EnvelopeId id) => BusPaths.AttachmentFile(new BusFile(BusPaths.EnvelopeFile(folder, id), id));

    private async Task<bool> LastCommitTouchesAsync(string path, CancellationToken ct) =>
        (await _harness.Bus.RunGitAsync(_harness.Bus.BareDir, ["show", "--name-only", "--format=", "main"], ct))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Contains(path);

    // A job central → home-laptop with its file, sitting in home-laptop's jobs/claimed/ at the given attempt, committed now.
    private async Task<Model> SeedClaimWithFileAsync(int attempt, Func<byte[], byte[]>? mutate, CancellationToken ct)
    {
        Model job = await TestEnvelopes.SignedJobAsync(
            CliHarness.Central,
            CliHarness.HomeLaptop,
            _harness.Store,
            TestKeys.Acme1,
            "Read the brief.\n",
            ct,
            fields: new JobFields("shop", TimeoutMinutes: 2, AllowedTools: ["Read"], Attempt: attempt, FileName: FileName, FileSha256: Convert.ToHexStringLower(SHA256.HashData(Brief))));
        string claimed = BusPaths.EnvelopeFile(BusPaths.Claimed(CliHarness.Acme, CliHarness.HomeLaptop), job.Header.Id);
        await _harness.Bus.SeedRawFileAsync(Attachment(BusPaths.Claimed(CliHarness.Acme, CliHarness.HomeLaptop), job.Header.Id), Brief, "acme attach " + job.Header.Id.Value, ct);
        byte[] bytes = EnvelopeWriter.Serialize(job);
        await _harness.Bus.SeedRawFileAsync(claimed, mutate is null ? bytes : mutate(bytes), "acme claim " + job.Header.Id.Value + " home-laptop", ct);
        return job;
    }

    private Task<(int Exit, VerbConsole Console)> SweepAsync(CancellationToken ct) =>
        _harness.RunAsync(["sweep"], _harness.CentralNodeJson, more: s => s.AddSingleton<TimeProvider>(new OffsetClock(Ahead)), ct: ct);

    /// <summary>The system clock moved ahead by a fixed amount; timers stay real.</summary>
    private sealed class OffsetClock(TimeSpan offset) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + offset;
    }
}
