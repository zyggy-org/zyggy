using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Bus;

// AC-13 (unit side): Central grants a mandate as a signed file in mandates/, refuses a field out of its range and any machine but
// Central before anything is signed or written, and revokes by moving the live file.
public sealed class MandateGrantTests : IAsyncLifetime
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Central;

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");


    private static readonly DateTimeOffset T = new(2026, 11, 16, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] AskedForTheBranch = ["ls-remote --exit-code origin refs/heads/feature/12-booking-pool"];

    private readonly TempCheckout _checkout = new(Acme, Central);

    private readonly RecordingProcessRunner _processes = new();

    private readonly IBusProvider _provider = Substitute.For<IBusProvider>();

    private readonly FakeTimeProvider _clock = new(T);

    private readonly RecordingLogger<MandateGranter> _granterLog = new();

    private InMemorySecretStore _store = null!;

    public async ValueTask InitializeAsync()
    {
        _provider.PullAsync(Arg.Any<CancellationToken>()).Returns(new BusSyncResult(true, string.Empty));
        _provider.PushAsync(Arg.Any<CancellationToken>()).Returns(new PushSucceeded());
        _store = await TestKeys.StoreWithBothAsync(CancellationToken.None);
    }

    public ValueTask DisposeAsync()
    {
        _checkout.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task GrantAsync_OnCentral_SignedMandateUnderMandates_FromCentralToTheMachine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        AskDecideResult result = await Granter(Central).GrantAsync(HomeLaptop, Fields(), ct);

        // Assert
        var published = result.Should().BeOfType<AskDecidePublished>().Subject;
        published.Path.Should().Be(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), published.Id));
        EnvelopeResult read = await new EnvelopeSigner(_store).ParseAndVerifyAsync(_checkout.Read(published.Path), Acme, ct);
        read.IsAccepted.Should().BeTrue(read.Rejection?.ToString());
        read.Envelope!.Header.From.Should().Be(Central);
        read.Envelope.Header.To.Should().Be(HomeLaptop);
        read.Envelope.Header.Created.Should().Be(T);
        read.Envelope.Mandate.Should().BeEquivalentTo(Fields());
    }

    [Fact]
    public async Task GrantAsync_OnALaptop_RefusedMachine_NothingWritten()
    {
        // Act
        AskDecideResult result = await Granter(HomeLaptop).GrantAsync(HomeLaptop, Fields(), TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new AskDecideRefused("machine", "only central grants a mandate"));
        _processes.Calls.Should().BeEmpty();
    }

    public static TheoryData<string, string> OutOfRange() => new()
    {
        { "max_jobs", "max_jobs" },
        { "max_jobs_per_hour", "max_jobs_per_hour" },
        { "max_jobs_per_step", "max_jobs_per_step" },
        { "expires", "expires" },
        { "goal", "goal" },
        { "branches", "branches" },
        { "spec_commit", "spec_commit" },
    };

    [Theory]
    [MemberData(nameof(OutOfRange))]
    public async Task GrantAsync_FieldOutOfRange_RefusedNamingIt_NothingWritten(string fault, string field)
    {
        // Arrange
        MandateFields fields = fault switch
        {
            "max_jobs" => Fields() with { MaxJobs = 201 },
            "max_jobs_per_hour" => Fields() with { MaxJobsPerHour = 61 },
            "max_jobs_per_step" => Fields() with { MaxJobsPerStep = 21 },
            "expires" => Fields() with { Expires = T.AddDays(7).AddSeconds(1) },
            "goal" => Fields() with { Goal = new string('g', 201) },
            "branches" => Fields() with { Branches = ["a", "b", "c", "d", "e", "f"] },
            _ => Fields() with { Spec = "_specs/12-booking-pool.md", SpecCommit = "abc" },
        };

        // Act
        AskDecideResult result = await Granter(Central).GrantAsync(HomeLaptop, fields, TestContext.Current.CancellationToken);

        // Assert
        result.Should().BeOfType<AskDecideRefused>().Which.Field.Should().Be(field);
        _processes.Calls.Should().BeEmpty();
        _checkout.FilesUnder(BusPaths.Mandates(Acme)).Should().BeEmpty();
    }

    [Fact]
    public async Task GrantAsync_ExpiresExactlySevenDaysAhead_Granted()
    {
        // Act
        AskDecideResult result = await Granter(Central).GrantAsync(HomeLaptop, Fields() with { Expires = T.AddDays(7) }, TestContext.Current.CancellationToken);

        // Assert
        result.Should().BeOfType<AskDecidePublished>();
    }

    [Fact]
    public async Task RevokeAsync_LiveMandate_MovedToRevoked_OneCommitNamingRevoke()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Model mandate = await DropMandateAsync(ct);

        // Act
        AskDecideResult result = await Granter(Central).RevokeAsync(mandate.Header.Id, ct);

        // Assert
        result.Should().BeOfType<AskDecidePublished>().Which.Path.Should().Be(BusPaths.EnvelopeFile(BusPaths.RevokedMandates(Acme), mandate.Header.Id));
        _processes.CallsOf("commit").Should().ContainSingle().Which.StandardInput.Should().StartWith($"acme revoke {mandate.Header.Id.Value} central→home-laptop");
    }

    [Fact]
    public async Task RevokeAsync_NoLiveMandate_NotFound_NoGitCall()
    {
        // Act
        AskDecideResult result = await Granter(Central).RevokeAsync(EnvelopeId.New(T), TestContext.Current.CancellationToken);

        // Assert
        result.Should().BeOfType<AskDecideNotFound>();
        _processes.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task RevokeAsync_AlreadyRevoked_NotFound_NoGitCall()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Model mandate = await DropMandateAsync(ct, revoked: true);

        // Act
        AskDecideResult result = await Granter(Central).RevokeAsync(mandate.Header.Id, ct);

        // Assert
        result.Should().BeOfType<AskDecideNotFound>();
        _processes.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task RevokeAsync_OnALaptop_RefusedMachine_NoGitCall()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Model mandate = await DropMandateAsync(ct);

        // Act
        AskDecideResult result = await Granter(HomeLaptop).RevokeAsync(mandate.Header.Id, ct);

        // Assert
        result.Should().BeOfType<AskDecideRefused>().Which.Field.Should().Be("machine");
        _processes.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task MandatesAsync_LiveAndRevoked_OneLedgerEach_OldestFirst()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Model revoked = await DropMandateAsync(ct, revoked: true);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Model live = await DropMandateAsync(ct);

        // Act
        IReadOnlyList<MandateLedger> ledgers = await Inventory(Central).MandatesAsync(ct);

        // Assert
        ledgers.Select(l => (l.Id, l.Revoked, l.Mandate is not null)).Should().Equal((revoked.Header.Id, true, true), (live.Header.Id, false, true));
    }

    private static MandateFields Fields() => new(
        "calizr",
        "Build the booking pool",
        ["Read", "Edit", "Write", "Bash(git *)", "Bash(dotnet test *)"], // spec 70 BR-11: covers the templates' own calls, so nothing is missing
        3,
        T.AddDays(3),
        Branches: ["feature/12-booking-pool"]);

    // Spec 70 BR-11 adds its own notes (here: no job needs published); these tests count the branch notes only.
    private static string[] BranchNotes(AskDecideResult result) =>
        [.. ((result as AskDecidePublished)?.Notes ?? []).Where(n => n.Contains(" is not on the origin of ", StringComparison.Ordinal))];

    private async Task<Model> DropMandateAsync(CancellationToken ct, bool revoked = false)
    {
        DateTimeOffset at = _clock.GetUtcNow();
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, EnvelopeId.New(at), Central, HomeLaptop, at), Fields() with { Expires = at.AddDays(3) });
        Model signed = (await new EnvelopeSigner(_store).SignAsync(mandate, TestKeys.Acme1, ct)).Envelope!;
        _checkout.Drop(BusPaths.EnvelopeFile(revoked ? BusPaths.RevokedMandates(Acme) : BusPaths.Mandates(Acme), signed.Header.Id), EnvelopeWriter.Serialize(signed));
        return signed;
    }

    private BusRepository Repository(MachineName me)
    {
        var git = new GitClient(_processes, new GitClientOptions { Identity = new GitIdentity("zyggy (" + me.Value + ")", me.Value + "@zyggy.org") }, _clock);
        return new BusRepository(git, _provider, new BusIdentity(Acme, me), _checkout.Root, new EnvelopeSigner(_store), _clock, () => 0.5, new RecordingLogger<BusRepository>());
    }

    private BusInventory Inventory(MachineName me) =>
        new(Repository(me), _checkout.Root, new EnvelopeSigner(_store), _clock, new RecordingLogger<BusInventory>());

    // Spec 64 AC-5 (was spec 59 AC-6's refusal): a branch the origin of Central's checkout lacks is granted, with one note naming it.
    [Fact]
    public async Task GrantAsync_BranchAbsentOnTheOriginOfALocalCheckout_Published_NoteNamesTheBranch()
    {
        // Arrange
        _processes.On("ls-remote", RecordingProcessRunner.Fail(2, ""));

        // Act
        AskDecideResult result = await Granter(Central, LocalCalizr).GrantAsync(HomeLaptop, Fields(), TestContext.Current.CancellationToken);

        // Assert
        BranchNotes(result).Should()
            .Equal("feature/12-booking-pool is not on the origin of calizr yet: the first build step that pushes creates it from the default branch");
    }

    // Spec 59 AC-6, spec 64 AC-5: the check asks the origin of the local checkout for exactly the branch; present, it publishes without a note.
    [Fact]
    public async Task GrantAsync_LocalCheckout_AsksItsOriginForTheBranch_AndPublishesWhenPresent()
    {
        // Arrange
        _processes.On("ls-remote", RecordingProcessRunner.Ok("abc\trefs/heads/feature/12-booking-pool\n"));

        // Act
        AskDecideResult result = await Granter(Central, LocalCalizr).GrantAsync(HomeLaptop, Fields(), TestContext.Current.CancellationToken);

        // Assert
        new { Notes = BranchNotes(result), Asked = _processes.CallsOf("ls-remote").Select(c => string.Join(' ', c.Arguments)).ToList() }
            .Should().BeEquivalentTo(new { Notes = Array.Empty<string>(), Asked = AskedForTheBranch });
    }

    // Spec 64 AC-5 (Q5): a protected name is refused before anything is signed, with or without a checkout of the project, also when the
    // origin has it; letter case ignored.
    [Theory]
    [InlineData("main", false)]
    [InlineData("Master", false)]
    [InlineData("dev", false)]
    [InlineData("Release/2", false)]
    [InlineData("main", true)]
    public async Task GrantAsync_ProtectedBranch_RefusedMandateBranches_NothingWritten(string branch, bool localCheckout)
    {
        // Arrange
        _processes.On("ls-remote", RecordingProcessRunner.Ok("abc\trefs/heads/" + branch + "\n"));

        // Act
        AskDecideResult result = await Granter(Central, localCheckout ? LocalCalizr : _ => null)
            .GrantAsync(HomeLaptop, Fields() with { Branches = ["feature/ok", branch] }, TestContext.Current.CancellationToken);

        // Assert
        new { Result = result, Commits = _processes.CallsOf("commit").Count() }.Should().BeEquivalentTo(new
        {
            Result = new AskDecideRefused(MandateGranter.ProtectedBranchField, branch + " is a protected branch"),
            Commits = 0,
        });
    }

    // Spec 64 AC-5: the project's default branch, as git in Central's checkout names it, is protected; without a checkout it is not known.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task GrantAsync_TheProjectsDefaultBranch_RefusedOnlyWhenCentralHoldsTheProject(bool localCheckout, bool refused)
    {
        // Arrange
        _processes.On("symbolic-ref", RecordingProcessRunner.Ok("origin/Trunk\n"));
        _processes.On("ls-remote", RecordingProcessRunner.Ok("abc\trefs/heads/trunk\n"));

        // Act
        AskDecideResult result = await Granter(Central, localCheckout ? LocalCalizr : _ => null)
            .GrantAsync(HomeLaptop, Fields() with { Branches = ["trunk"] }, TestContext.Current.CancellationToken);

        // Assert
        (result is AskDecideRefused { Field: MandateGranter.ProtectedBranchField, Detail: "trunk is a protected branch" }).Should().Be(refused, result.ToString());
    }

    // Spec 59 AC-6 (Q5): Central without the project sends; the node's report is the safety net.
    [Fact]
    public async Task GrantAsync_NoLocalCheckout_NoOriginAsked_Published()
    {
        // Arrange
        _processes.On("ls-remote", RecordingProcessRunner.Fail(2, ""));

        // Act
        AskDecideResult result = await Granter(Central, _ => null).GrantAsync(HomeLaptop, Fields(), TestContext.Current.CancellationToken);

        // Assert
        new { Published = result is AskDecidePublished, Asked = _processes.CallsOf("ls-remote").Count() }.Should().BeEquivalentTo(new { Published = true, Asked = 0 });
    }

    // AC-18 (owner correction 2026-11-23): no mandate is refused for mixing work mail and code, on a work machine or elsewhere; the
    // work machine's node runs a mail job with its read rules only.
    [Theory]
    [InlineData("home-laptop", "Bash(zyggy outlook *)")]
    [InlineData("work-laptop", "Bash(zyggy outlook *)")]
    [InlineData("work-laptop", "Bash(zyggy outlook list *)")]
    [InlineData("work-laptop", "Edit")]
    [InlineData("work-laptop", "Bash")]
    [InlineData("work-laptop", "mcp__github")]
    public async Task GrantAsync_MailAndCodeRules_Granted(string to, string tool)
    {
        // Act
        AskDecideResult result = await Granter(Central)
            .GrantAsync(MachineName.Parse(to), Fields() with { AllowedTools = ["Read", tool, "Bash(python *)"] }, TestContext.Current.CancellationToken);

        // Assert
        result.Should().BeOfType<AskDecidePublished>();
    }

    // Spec 67 AC-15: only Central renews; a laptop is refused before anything is read or written.
    [Fact]
    public async Task RenewAsync_OnALaptop_RefusedMachine()
    {
        // Act
        AskDecideResult result = await Granter(HomeLaptop).RenewAsync(EnvelopeId.New(T), T.AddDays(7), TestContext.Current.CancellationToken);

        // Assert
        new { Result = result, Calls = _processes.Calls.Count }.Should().Be(new { Result = (AskDecideResult)new AskDecideRefused("machine", "only central renews a mandate"), Calls = 0 });
    }

    [Fact]
    public async Task RenewAsync_NullId_Throws()
    {
        // Act
        Func<Task> act = () => Granter(Central).RenewAsync(null!, T.AddDays(7), TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("id");
    }

    // Spec 67 AC-15: a mandate file that does not verify is not renewed.
    [Fact]
    public async Task RenewAsync_FileDoesNotVerify_Refused()
    {
        // Arrange
        EnvelopeId id = EnvelopeId.New(T);
        _checkout.Drop(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), id), "not an envelope\n"u8.ToArray());

        // Act
        AskDecideResult result = await Granter(Central).RenewAsync(id, T.AddDays(7), TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new AskDecideRefused("mandate", "the mandate file does not verify"));
    }

    // Spec 67 AC-15: the checkout lock held for the whole wait is a failure at the lock, nothing written.
    [Fact]
    public async Task RenewAsync_LockHeld_FailedAtLock()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.Combine(_checkout.Root, ".git"));
        using IDisposable? other = await BusCheckoutLock.AcquireAsync(_checkout.Root, BusCheckoutLock.WriteLockName, TimeSpan.Zero, _clock, ct);

        // Act
        Task<AskDecideResult> task = Granter(Central).RenewAsync(EnvelopeId.New(T), T.AddDays(7), ct);
        for (int i = 0; i < 200 && !task.IsCompleted; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(5, ct);
        }

        // Assert
        (await task).Should().BeOfType<AskDecideFailed>().Which.Stage.Should().Be("lock");
    }

    // Spec 67 AC-15: a successor that cannot be signed stops the renewal: nothing is written.
    [Fact]
    public async Task RenewAsync_SigningKeyMissing_NotPublished_NothingWritten()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var granted = (AskDecidePublished)await Granter(Central).GrantAsync(HomeLaptop, Fields(), ct);
        int before = _processes.CallsOf("commit").Count();

        // Act
        AskDecideResult result = await Granter(Central, signWith: KeyId.Parse("acme/9")).RenewAsync(granted.Id, T.AddDays(2), ct);

        // Assert
        new { Published = result is AskDecidePublished, Commits = _processes.CallsOf("commit").Count() }.Should().BeEquivalentTo(new { Published = false, Commits = before });
    }

    // Spec 67 AC-15: a published renewal is logged once, naming the old mandate and its successor.
    [Fact]
    public async Task RenewAsync_Published_LogsTheRenewal()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var granted = (AskDecidePublished)await Granter(Central).GrantAsync(HomeLaptop, Fields(), ct);
        _clock.Advance(TimeSpan.FromSeconds(10));

        // Act
        var renewed = (AskDecidePublished)await Granter(Central).RenewAsync(granted.Id, T.AddDays(2), ct);

        // Assert
        _granterLog.Entries.Select(e => e.Message).Should().Contain("renewed mandate " + granted.Id.Value + " as " + renewed.Id.Value);
    }

    private string? LocalCalizr(string project) => project == "calizr" ? Path.Combine(_checkout.Root, "calizr") : null;

    private MandateGranter Granter(MachineName me, Func<string, string?>? localProject = null, KeyId? signWith = null)
    {
        BusRepository bus = Repository(me);
        var signer = new EnvelopeSigner(_store);
        var git = new GitClient(_processes, new GitClientOptions { Identity = new GitIdentity("zyggy (" + me.Value + ")", me.Value + "@zyggy.org") }, _clock);
        return new MandateGranter(
            bus,
            new BusInventory(bus, _checkout.Root, signer, _clock, new RecordingLogger<BusInventory>()),
            signer,
            signWith ?? TestKeys.Acme1,
            _clock,
            _granterLog,
            localProject is null ? null : new OriginBranchCheck(git, (name, _) => localProject(name)));
    }
}
