using System.Text;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Memory;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Bus;

// Spec 70 AC-10 (BR-10), Core side of zyggy mandate extend: a signed next decision with step_jobs in reply to the mandate, by the
// session; Central only; each refusal with its text, nothing written. The mandate allows 2 jobs per step; step s1 has two reports.
public sealed class MandateExtendVerbTests : IAsyncLifetime
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Central;

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly DateTimeOffset T = new(2026, 11, 16, 10, 0, 0, TimeSpan.Zero);

    private static readonly EnvelopeId MandateId = EnvelopeId.New(T.AddHours(-1));

    private readonly TempCheckout _checkout = new(Acme, Central);

    private readonly RecordingProcessRunner _processes = new();

    private readonly IBusProvider _provider = Substitute.For<IBusProvider>();

    private readonly FakeTimeProvider _clock = new(T);

    private readonly RecordingLogger<MandateGranter> _log = new();

    private InMemorySecretStore _store = null!;

    private int _sequence;

    public async ValueTask InitializeAsync()
    {
        _provider.PullAsync(Arg.Any<CancellationToken>()).Returns(new BusSyncResult(true, string.Empty));
        _provider.PushAsync(Arg.Any<CancellationToken>()).Returns(new PushSucceeded());
        _store = await TestKeys.StoreWithBothAsync(CancellationToken.None);
        var fields = new MandateFields("calizr", "Build the booking pool", ["Read"], 20, T.AddDays(3), MaxJobsPerStep: 2);
        _checkout.Drop(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), MandateId), await SignedAsync(Model.CreateMandate(new EnvelopeHeader(Acme, MandateId, Central, HomeLaptop, T.AddHours(-1)), fields), CancellationToken.None));
        await DropReportAsync("s1", ReportStatus.Done, CancellationToken.None);
        await DropReportAsync("s1", ReportStatus.Done, CancellationToken.None);
    }

    public ValueTask DisposeAsync()
    {
        _checkout.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ExtendAsync_StuckStep_SignedNextWithStepJobs_ByTheSession_CapNowFour()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        (AskDecideResult result, int cap) = await Granter(Central).ExtendAsync(MandateId, "s1", 2, Writer(), ct);

        // Assert
        var published = result.Should().BeOfType<AskDecidePublished>().Subject;
        EnvelopeResult read = await new EnvelopeSigner(_store).ParseAndVerifyAsync(_checkout.Read(published.Path), Acme, ct);
        new
        {
            Cap = cap,
            read.IsAccepted,
            read.Envelope!.Header.InReplyTo,
            read.Envelope.Header.To,
            Decision = read.Envelope.Decision,
            read.Envelope.BodyText,
            Log = _log.Entries.Select(e => e.Message).ToArray(),
        }.Should().BeEquivalentTo(new
        {
            Cap = 4,
            IsAccepted = true,
            InReplyTo = (EnvelopeId?)MandateId,
            To = HomeLaptop,
            Decision = new DecisionFields(DecisionKind.Next, DecisionBasis.Reported, "zyggy mandate revoke " + MandateId.Value, MandateId, "calizr", "s1")
            {
                By = DecisionAuthor.Session,
                StepJobs = 2,
            },
            BodyText = "The owner gave step 's1' 2 more job(s).\n",
            Log = new[] { "extended step s1 of mandate " + MandateId.Value + " by 2 job(s)" },
        });
    }

    [Fact]
    public async Task ExtendAsync_SecondExtension_CapCountsTheFirst()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await Granter(Central).ExtendAsync(MandateId, "s1", 3, Writer(), ct);

        // Act
        (_, int cap) = await Granter(Central).ExtendAsync(MandateId, "s1", 1, Writer(), ct);

        // Assert
        cap.Should().Be(6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task ExtendAsync_JobsOutsideOneToFour_Refused_NothingWritten(int jobs)
    {
        // Act
        (AskDecideResult result, int cap) = await Granter(Central).ExtendAsync(MandateId, "s1", jobs, Writer(), TestContext.Current.CancellationToken);

        // Assert
        new { Result = result, Cap = cap, Commits = _processes.CallsOf("commit").Count() }
            .Should().BeEquivalentTo(new { Result = (AskDecideResult)new AskDecideRefused("jobs", "mandate extend: --jobs is 1 to 4"), Cap = 0, Commits = 0 });
    }

    [Fact]
    public async Task ExtendAsync_OnALaptop_RefusedMachine_NothingRead()
    {
        // Act
        (AskDecideResult result, _) = await Granter(HomeLaptop).ExtendAsync(MandateId, "s1", 2, Writer(), TestContext.Current.CancellationToken);

        // Assert
        new { Result = result, Calls = _processes.Calls.Count }
            .Should().BeEquivalentTo(new { Result = (AskDecideResult)new AskDecideRefused("machine", "only central extends a step"), Calls = 0 });
    }

    [Fact]
    public async Task ExtendAsync_StepWithoutAJob_Refused()
    {
        // Act
        (AskDecideResult result, _) = await Granter(Central).ExtendAsync(MandateId, "s9", 2, Writer(), TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new AskDecideRefused("step", "mandate extend: step 's9' has no job under the mandate"));
    }

    [Fact]
    public async Task ExtendAsync_SumAboveEight_RefusedNamingTheExtraJobs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await Granter(Central).ExtendAsync(MandateId, "s1", 4, Writer(), ct);
        await Granter(Central).ExtendAsync(MandateId, "s1", 3, Writer(), ct);

        // Act
        (AskDecideResult result, _) = await Granter(Central).ExtendAsync(MandateId, "s1", 2, Writer(), ct);

        // Assert
        result.Should().Be(new AskDecideRefused("step", "mandate extend: step 's1' already has 7 extra jobs: grant a new mandate"));
    }

    // Exactly 8 extra in total is allowed.
    [Fact]
    public async Task ExtendAsync_SumExactlyEight_Published()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await Granter(Central).ExtendAsync(MandateId, "s1", 4, Writer(), ct);

        // Act
        (AskDecideResult result, int cap) = await Granter(Central).ExtendAsync(MandateId, "s1", 4, Writer(), ct);

        // Assert
        (result is AskDecidePublished, cap).Should().Be((true, 10));
    }

    [Theory]
    [InlineData("expired", "mandate extend: the mandate is expired")]
    [InlineData("paused", "mandate extend: the mandate is paused")]
    public async Task ExtendAsync_MandateNotActive_Refused(string state, string detail)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        if (state == "expired")
        {
            _clock.Advance(TimeSpan.FromDays(4));
        }
        else
        {
            await DropReportAsync("s2", ReportStatus.Failed, ct);
            await DropReportAsync("s2", ReportStatus.Failed, ct);
            await DropReportAsync("s2", ReportStatus.Failed, ct);
        }

        // Act
        (AskDecideResult result, _) = await Granter(Central).ExtendAsync(MandateId, "s1", 2, Writer(), ct);

        // Assert
        result.Should().Be(new AskDecideRefused("mandate", detail));
    }

    [Fact]
    public async Task ExtendAsync_NoSuchMandate_NotFound()
    {
        // Arrange
        EnvelopeId other = EnvelopeId.New(T.AddMinutes(-5));

        // Act
        (AskDecideResult result, _) = await Granter(Central).ExtendAsync(other, "s1", 2, Writer(), TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new AskDecideNotFound("no live mandate " + other.Value));
    }

    [Fact]
    public async Task ExtendAsync_FileDoesNotVerify_Refused()
    {
        // Arrange
        EnvelopeId broken = EnvelopeId.New(T.AddMinutes(-5));
        _checkout.Drop(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), broken), "not an envelope\n"u8.ToArray());

        // Act
        (AskDecideResult result, _) = await Granter(Central).ExtendAsync(broken, "s1", 2, Writer(), TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new AskDecideRefused("mandate", "the mandate file does not verify"));
    }

    [Fact]
    public async Task ExtendAsync_LockHeld_FailedAtLock()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.Combine(_checkout.Root, ".git"));
        using IDisposable? other = await BusCheckoutLock.AcquireAsync(_checkout.Root, BusCheckoutLock.WriteLockName, TimeSpan.Zero, _clock, ct);

        // Act
        Task<(AskDecideResult Result, int Cap)> task = Granter(Central).ExtendAsync(MandateId, "s1", 2, Writer(), ct);
        for (int i = 0; i < 200 && !task.IsCompleted; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(5, ct);
        }

        // Assert
        (await task).Result.Should().BeOfType<AskDecideFailed>().Which.Stage.Should().Be("lock");
    }

    [Fact]
    public async Task ExtendAsync_NullStep_Throws()
    {
        // Act
        Func<Task> act = () => Granter(Central).ExtendAsync(MandateId, null!, 2, Writer(), TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("step");
    }

    private BusRepository Repository(MachineName me)
    {
        var git = new GitClient(_processes, new GitClientOptions { Identity = new GitIdentity("zyggy (" + me.Value + ")", me.Value + "@zyggy.org") }, _clock);
        return new BusRepository(git, _provider, new BusIdentity(Acme, me), _checkout.Root, new EnvelopeSigner(_store), _clock, () => 0.5, new RecordingLogger<BusRepository>());
    }

    private MandateGranter Granter(MachineName me)
    {
        BusRepository bus = Repository(me);
        var signer = new EnvelopeSigner(_store);
        return new MandateGranter(bus, new BusInventory(bus, _checkout.Root, signer, _clock, new RecordingLogger<BusInventory>()), signer, TestKeys.Acme1, _clock, _log);
    }

    private DecisionWriter Writer()
    {
        SecretPatterns patterns = SecretPatterns.Load(Path.Combine(Golden.Directory, "secret-patterns", "secret-patterns.txt")).Patterns!;
        return new DecisionWriter(Repository(Central), new EnvelopeSigner(_store), TestKeys.Acme1, patterns, _clock, new RecordingLogger<DecisionWriter>());
    }

    private async Task DropReportAsync(string step, ReportStatus status, CancellationToken ct)
    {
        DateTimeOffset created = T.AddMinutes(-50 + ++_sequence);
        EnvelopeId id = EnvelopeId.New(created);
        Model report = Model.CreateReport(
            new EnvelopeHeader(Acme, id, HomeLaptop, Central, created, EnvelopePriority.Normal, EnvelopeId.New(created.AddMinutes(-2))),
            new ReportFields(status, status == ReportStatus.Done ? null : "claude_error", NumTurns: 7, Model: "claude-test", Mandate: MandateId, Step: step, JobType: "build"),
            Encoding.UTF8.GetBytes("## REPORT\nsummary: ok\n"));
        _checkout.Drop(BusPaths.EnvelopeFile(BusPaths.Reports(Acme, HomeLaptop), id), await SignedAsync(report, ct));
    }

    private async Task<byte[]> SignedAsync(Model envelope, CancellationToken ct)
    {
        EnvelopeResult signed = await new EnvelopeSigner(_store).SignAsync(envelope, TestKeys.Acme1, ct);
        return EnvelopeWriter.Serialize(signed.Envelope!);
    }
}
