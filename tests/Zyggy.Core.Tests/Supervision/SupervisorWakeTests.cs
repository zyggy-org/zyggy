using System.Text;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using Zyggy.Core.Bus;
using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Memory;
using Zyggy.Core.Models;
using Zyggy.Core.Policy;
using Zyggy.Core.Processes;
using Zyggy.Core.Registry;
using Zyggy.Core.Secrets;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;
using Zyggy.Core.Tests.Infrastructure;
using Zyggy.Core.Tests.Registry;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Tests.Supervision;

// Spec 18 slice 10: the pure parts of Central's wake — the text of the decisions the node writes itself (AC-24) and the hourly cap
// on supervisor runs (AC-21). Spec 63 AC-3: the wake itself over many passes, on files in Central's bus checkout, with a substituted
// model runner and a fake clock.
public sealed class SupervisorWakeTests : IAsyncLifetime
{
    private static readonly TenantId Acme = TenantId.Parse("acme");

    private static readonly MachineName Central = MachineName.Central;

    private static readonly MachineName HomeLaptop = MachineName.Parse("home-laptop");

    private static readonly MachineName WorkLaptop = MachineName.Parse("work-laptop");

    private static readonly DateTimeOffset Granted = new(2026, 11, 10, 8, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Now = Granted.AddHours(2);

    private static readonly EnvelopeId MandateId = EnvelopeId.New(Granted);

    private const string Desk = "desk";

    private const int Passes = 6;

    private readonly TempCheckout _checkout = new(Acme, Central);

    private readonly FakeTimeProvider _clock = new(Now);

    private readonly IModelRunner _model = Substitute.For<IModelRunner>();

    private readonly IProcessRunner _processes = Substitute.For<IProcessRunner>();

    private readonly RecordingLogger<SupervisorWake> _log = new();

    private readonly string _nodeDir = Path.Combine(Path.GetTempPath(), "zyggy-unit", Guid.NewGuid().ToString("N"));

    private InMemorySecretStore _store = null!;

    private int _sequence;

    public async ValueTask InitializeAsync()
    {
        _store = await TestKeys.StoreWithBothAsync(CancellationToken.None);
        Directory.CreateDirectory(Path.Combine(_nodeDir, "project"));

        // The run's guard: a file that is there and whose self-test refuses an empty call, so a ready pass really starts a run.
        File.WriteAllText(Hook, string.Empty);
        _processes.RunAsync(Arg.Any<ProcessSpec>(), Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(2, string.Empty, string.Empty, false, false, false, TimeSpan.Zero));
        _model.RunAsync(Arg.Any<ModelRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ModelRunResult(ModelRunOutcome.Succeeded, null, null, "done", null, 0.01m, 1, TimeSpan.Zero, null, null, null, 0, 0));
    }

    public ValueTask DisposeAsync()
    {
        _checkout.Dispose();
        if (Directory.Exists(_nodeDir))
        {
            Directory.Delete(_nodeDir, recursive: true);
        }

        return ValueTask.CompletedTask;
    }

    private string Hook => Path.Combine(_nodeDir, "zyggy-hook");

    private string ProjectDir => Path.Combine(_nodeDir, "project");

    // Spec 63 AC-3: in the wake, ready -> not ready -> ready, each held over several passes, logs one line per flip and none per pass.
    [Fact]
    public async Task Wake_ReadinessFlipsOverManyPasses_OneLinePerFlip()
    {
        // Arrange: the project found, then lost by the scan, then found again
        var ct = TestContext.Current.CancellationToken;
        var registry = new RegistrySnapshot();
        SupervisorWake wake = Wake(Desk, registry);
        RegistryDocument found = RegistryDocumentTests.Central() with { Projects = [new RegistryProject(Desk, ProjectDir.Replace('\\', '/'), "main", [], [], null)] };
        RegistryDocument lost = RegistryDocumentTests.Central();

        // Act
        foreach (RegistryDocument scan in new[] { found, lost, found })
        {
            registry.Replace(scan);
            await PassesAsync(wake, ct);
        }

        // Assert
        SupervisorLines().Should().Equal(
            "supervisor: ready in desk",
            "supervisor: no run starts, supervision.project desk is not a project of this machine",
            "supervisor: ready in desk");
    }

    // Spec 63 AC-3: the owner's stop marker is cause 4: today's stop wording once, and its waiting event named once, over many passes.
    [Fact]
    public async Task Wake_StoppedByTheOwner_TodaysStopLineAndTheWaitingEventNamedOnce_NoRun()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await DropMandateAsync(ct);
        EnvelopeId report = await DropReportAsync(HomeLaptop, ct);
        SupervisionSwitch.Stop(_nodeDir, Now);
        SupervisorWake wake = Wake(Desk, Found());

        // Act
        await PassesAsync(wake, ct);

        // Assert
        new { Lines = SupervisorLines(), Runs = _model.ReceivedCalls().Count() }.Should().BeEquivalentTo(new
        {
            Lines = new[]
            {
                "supervisor: stopped by the owner; no run starts until zyggy supervise start",
                $"supervisor: report {report.Value} waits, no run starts: stopped by the owner",
            },
            Runs = 0,
        });
    }

    // Spec 63 AC-3: over many passes while supervision.project is not set, which event gets its one waits line, a data row per case.
    [Theory]
    [InlineData("active report", true)]
    [InlineData("question", true)]
    [InlineData("decided report", false)]
    [InlineData("report without a mandate", false)]
    [InlineData("work machine question without outboundPaths", false)]
    public async Task Wake_ProjectNotSet_WaitsLineOncePerEventThatWouldStartARun(string kind, bool named)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await DropMandateAsync(ct);
        EnvelopeId id = kind switch
        {
            "question" => await DropQuestionAsync(HomeLaptop, ct),
            "work machine question without outboundPaths" => await DropQuestionAsync(WorkLaptop, ct),
            "report without a mandate" => await DropReportAsync(HomeLaptop, ct, mandate: false),
            _ => await DropReportAsync(HomeLaptop, ct),
        };
        if (kind == "decided report")
        {
            await DropDecisionAsync(id, ct);
        }

        SupervisorWake wake = Wake(null, Found(), workMachines: [WorkLaptop]);

        // Act
        await PassesAsync(wake, ct);

        // Assert
        string what = kind.Contains("question", StringComparison.Ordinal) ? "question" : "report";
        new { Waits = SupervisorLines().Count(l => l.Contains(" waits, ", StringComparison.Ordinal)), Named = SupervisorLines().Contains($"supervisor: {what} {id.Value} waits, no run starts: supervision.project is not set"), Runs = _model.ReceivedCalls().Count() }
            .Should().BeEquivalentTo(new { Waits = named ? 1 : 0, Named = named, Runs = 0 }, string.Join('\n', SupervisorLines()));
    }

    // Spec 63 AC-3: ready with the hourly cap reached, the event waits for the cap, with today's cap line once and no waits line.
    [Fact]
    public async Task Wake_ReadyHourlyCapReached_TodaysCapLineOnce_NoWaitsLine()
    {
        // Arrange: a cap of one run; the first pass starts it, and it ends without a decision
        var ct = TestContext.Current.CancellationToken;
        await DropMandateAsync(ct);
        await DropReportAsync(HomeLaptop, ct);
        SupervisorWake wake = Wake(Desk, Found(), runsPerHour: 1);
        await wake.RunAsync(ct);
        await WaitUntilAsync(() => _log.Messages.Any(m => m.Contains(" ended: ", StringComparison.Ordinal)), ct);

        // Act
        await PassesAsync(wake, ct);

        // Assert
        new
        {
            Cap = SupervisorLines().Count(l => l == "supervisor: hourly cap of 1 run(s) reached; the next event waits"),
            Waits = SupervisorLines().Count(l => l.Contains(" waits, no run starts", StringComparison.Ordinal)),
            Runs = _model.ReceivedCalls().Count(),
        }.Should().BeEquivalentTo(new { Cap = 1, Waits = 0, Runs = 1 }, string.Join('\n', _log.Messages));
    }

    // AC-24
    [Fact]
    public void Stop_DecisionsUnderTheMandate_ListsAcceptedStepsCountsPerKindAndWhatWaits()
    {
        // Arrange
        EnvelopeId verify1 = Id();
        EnvelopeId verify2 = Id();
        EnvelopeId question = Id();
        EnvelopeId report = Id();
        DecisionRecord[] decisions =
        [
            Decision(verify1, DecisionKind.Accept, "slice 1", [verify1.Value]),
            Decision(report, DecisionKind.Correct, "slice 2"),
            Decision(verify2, DecisionKind.Accept, "slice 2", [verify2.Value, "0123abc"]),
            Decision(question, DecisionKind.Escalate),
        ];

        // Act
        string text = SupervisorSummary.Stop(MandateState.Exhausted, Ledger(maxJobs: 3, reports: 3), decisions);

        // Assert
        text.Should().Be(
            "mandate exhausted: 3 of 3 jobs used\n"
            + $"accepted: slice 1 ({verify1.Value}); slice 2 ({verify2.Value}, 0123abc)\n"
            + "decisions: accept 2, correct 1, escalate 1\n"
            + $"waiting for the owner: {question.Value}");
    }

    // AC-24
    [Fact]
    public void Stop_NothingDecided_SaysSo()
    {
        // Act
        string text = SupervisorSummary.Stop(MandateState.Expired, Ledger(maxJobs: 5, reports: 0), []);

        // Assert
        text.Should().Be("mandate expired: 0 of 5 jobs used\naccepted: none\ndecisions: none\nwaiting for the owner: nothing");
    }

    // AC-24: an event whose newest decision is no longer the escalate does not wait.
    [Fact]
    public void Stop_EscalateFollowedByAnAnswerOnTheSameEvent_NothingWaits()
    {
        // Arrange
        EnvelopeId question = Id();
        DecisionRecord[] decisions = [Decision(question, DecisionKind.Escalate), Decision(question, DecisionKind.Answer)];

        // Act
        string text = SupervisorSummary.Stop(MandateState.Revoked, Ledger(maxJobs: 5, reports: 1), decisions);

        // Assert
        text.Should().EndWith("decisions: answer 1, escalate 1\nwaiting for the owner: nothing");
    }

    // AC-24: decisions of another mandate are not part of this mandate's summary.
    [Fact]
    public void Stop_DecisionOfAnotherMandate_LeftOut()
    {
        // Arrange
        DecisionRecord other = Decision(Id(), DecisionKind.Accept, "slice 9") with { Fields = new DecisionFields(DecisionKind.Accept, DecisionBasis.Verified, "nothing to undo", Id()) };

        // Act
        string text = SupervisorSummary.Stop(MandateState.Expired, Ledger(maxJobs: 5, reports: 0), [other]);

        // Assert
        text.Should().Contain("accepted: none\ndecisions: none");
    }

    // AC-24: the summary fits a decision body.
    [Fact]
    public void Stop_MoreAcceptedStepsThanFit_CutWithAndNMore()
    {
        // Arrange
        DecisionRecord[] decisions = [.. Enumerable.Range(1, 60).Select(n =>
        {
            EnvelopeId verify = Id();
            return Decision(verify, DecisionKind.Accept, "slice " + n, [verify.Value]);
        })];

        // Act
        string text = SupervisorSummary.Stop(MandateState.Exhausted, Ledger(maxJobs: 60, reports: 60), decisions);

        // Assert
        new { Fits = text.Length <= 1200, Cut = text.Split('\n')[1].EndsWith(" more", StringComparison.Ordinal), Counted = text.Contains("decisions: accept 60\n", StringComparison.Ordinal) }
            .Should().BeEquivalentTo(new { Fits = true, Cut = true, Counted = true }, text);
    }

    // AC-24
    [Fact]
    public void Paused_NamesTheThreeReportsAndTheResumeCommand()
    {
        // Arrange
        MandateLedger ledger = Ledger(maxJobs: 10, reports: 3, status: ReportStatus.Failed);

        // Act
        string text = SupervisorSummary.Paused(ledger);

        // Assert
        text.Should().Be(
            "mandate paused: its three newest reports are not done ("
            + string.Join(", ", ledger.Reports.Select(r => r.Id.Value + " failed claude_error"))
            + "); resume with: zyggy mandate resume " + MandateId.Value);
    }

    // AC-21
    [Fact]
    public void Budget_CapReached_NextStartRefused()
    {
        // Arrange
        var budget = new SupervisorRunBudget(2);
        budget.TryStart(Granted);
        budget.TryStart(Granted.AddMinutes(1));

        // Act
        bool third = budget.TryStart(Granted.AddMinutes(59));

        // Assert
        third.Should().BeFalse();
    }

    // AC-21: a run that started 60 minutes ago no longer counts.
    [Theory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    public void Budget_FirstRunLeavesTheHour_NextStartPassesAtSixtyMinutes(int minutes, bool allowed)
    {
        // Arrange
        var budget = new SupervisorRunBudget(1);
        budget.TryStart(Granted);

        // Act
        bool next = budget.TryStart(Granted.AddMinutes(minutes));

        // Assert
        next.Should().Be(allowed);
    }

    // AC-21: a refused start is not counted against the cap.
    [Fact]
    public void Budget_RefusedStart_NotCounted()
    {
        // Arrange
        var budget = new SupervisorRunBudget(1);
        budget.TryStart(Granted);
        budget.TryStart(Granted.AddMinutes(30));

        // Act
        bool next = budget.TryStart(Granted.AddMinutes(60));

        // Assert
        next.Should().BeTrue();
    }

    // Spec 63 AC-3: one line per change of readiness, none per pass: ready -> not ready -> ready, each held over several passes.
    [Fact]
    public void Watch_ReadinessFlipsOverManyPasses_ChangedOncePerFlip()
    {
        // Arrange
        var watch = new SupervisorReadinessWatch();
        SupervisionReadiness ready = SupervisionReadiness.Check(true, "desk", ["desk"], false, null);
        SupervisionReadiness notSet = SupervisionReadiness.Check(true, null, ["desk"], false, null);
        SupervisionReadiness[] passes = [ready, ready, notSet, notSet, notSet, ready, ready];

        // Act
        bool[] changed = [.. passes.Select(watch.Changed)];

        // Assert
        changed.Should().Equal(true, false, true, false, false, true, false);
    }

    // Spec 63 AC-3: another project name is another readiness; another list of names found for the same cause is not.
    [Fact]
    public void Watch_ProjectRenamedVersusNamesFoundChanged_OnlyTheRenameIsAChange()
    {
        // Arrange
        var watch = new SupervisorReadinessWatch();
        SupervisionReadiness[] passes =
        [
            SupervisionReadiness.Check(true, "shop", ["desk"], false, null),
            SupervisionReadiness.Check(true, "shop", ["desk", "web"], false, null),
            SupervisionReadiness.Check(true, "shoop", ["desk", "web"], false, null),
        ];

        // Act
        bool[] changed = [.. passes.Select(watch.Changed)];

        // Assert
        changed.Should().Equal(true, false, true);
    }

    // Spec 63 AC-3: which event gets a waits line while the supervisor cannot run, a data row per case.
    [Theory]
    [InlineData("report-active", false, 0, "", false, true)]
    [InlineData("question", false, 0, "", false, true)]
    [InlineData("report-active", true, 0, "", false, false)]
    [InlineData("report-active", false, 2, "", false, false)]
    [InlineData("report-active", false, 1, "", false, true)]
    [InlineData("report-paused", false, 0, "", false, false)]
    [InlineData("report-none", false, 0, "", false, false)]
    [InlineData("question", false, 0, "work", false, false)]
    [InlineData("question", false, 0, "work", true, true)]
    [InlineData("report-active", false, 0, "ready", false, false)]
    public void Watch_Waiting_NamesOnlyEventsThatWouldStartARun(string kind, bool handled, int attempts, string flags, bool outbound, bool named)
    {
        // Arrange
        var watch = new SupervisorReadinessWatch();
        SupervisorEvent supervisorEvent = Event(kind, handled);
        SupervisionReadiness readiness = flags == "ready"
            ? SupervisionReadiness.Check(true, "desk", ["desk"], false, null)
            : SupervisionReadiness.Check(true, null, [], false, null);

        // Act
        IReadOnlyList<SupervisorEvent> waiting = watch.Waiting(readiness, [supervisorEvent], _ => attempts, _ => flags == "work", outbound);

        // Assert
        waiting.Should().HaveCount(named ? 1 : 0);
    }

    // Spec 63 AC-3: an event named once is not named again while it waits, whatever passes and flips come between.
    [Fact]
    public void Watch_EventStillWaiting_NamedOnce()
    {
        // Arrange
        var watch = new SupervisorReadinessWatch();
        SupervisorEvent waiting = Event("report-active", false);
        SupervisionReadiness notSet = SupervisionReadiness.Check(true, null, [], false, null);
        SupervisionReadiness ready = SupervisionReadiness.Check(true, "desk", ["desk"], false, null);
        watch.Waiting(notSet, [waiting], _ => 0, _ => false, false);
        watch.Waiting(ready, [waiting], _ => 0, _ => false, false);

        // Act
        IReadOnlyList<SupervisorEvent> again = watch.Waiting(notSet, [waiting], _ => 0, _ => false, false);

        // Assert
        again.Should().BeEmpty();
    }

    // Spec 63 AC-3: an id is forgotten once its event is decided, so the memory is bounded by the open events.
    [Fact]
    public void Watch_EventDecided_Forgotten()
    {
        // Arrange
        var watch = new SupervisorReadinessWatch();
        SupervisorEvent open = Event("report-active", false);
        SupervisionReadiness notSet = SupervisionReadiness.Check(true, null, [], false, null);
        watch.Waiting(notSet, [open], _ => 0, _ => false, false);
        watch.Waiting(notSet, [open with { Handled = true }], _ => 0, _ => false, false);

        // Act: were the id still remembered, the event would not be named
        IReadOnlyList<SupervisorEvent> named = watch.Waiting(notSet, [open], _ => 0, _ => false, false);

        // Assert
        named.Should().ContainSingle().Which.Should().Be(open);
    }

    private SupervisorEvent Event(string kind, bool handled) => kind switch
    {
        "question" => new SupervisorEvent(Id(), SupervisorEventKind.Question, HomeLaptop, null, null, handled),
        "report-paused" => new SupervisorEvent(Id(), SupervisorEventKind.Report, HomeLaptop, MandateId, MandateState.Paused, handled),
        "report-none" => new SupervisorEvent(Id(), SupervisorEventKind.Report, HomeLaptop, null, null, handled),
        _ => new SupervisorEvent(Id(), SupervisorEventKind.Report, HomeLaptop, MandateId, MandateState.Active, handled),
    };

    private EnvelopeId Id() => EnvelopeId.New(Granted.AddMinutes(++_sequence));

    private DecisionRecord Decision(EnvelopeId inReplyTo, DecisionKind kind, string? step = null, IReadOnlyList<string>? evidence = null)
    {
        EnvelopeId id = Id();
        return new DecisionRecord(
            id,
            HomeLaptop,
            id.Timestamp,
            inReplyTo,
            new DecisionFields(kind, DecisionBasis.Verified, "nothing to undo", MandateId, "shop", step, evidence),
            "text",
            false);
    }

    // Spec 59 AC-7: the paused summary names the three model runs, not a failure before the model started that sits between them.
    [Fact]
    public void PauseReports_PreModelFailureAmongThreeModelFailures_NamesOnlyTheModelRuns()
    {
        // Arrange: oldest first: a model failure, a base failure (no model, no turns), two model failures
        MandateLedger ledger = Ledger(10, 0);
        MandateReportEntry[] entries = [Entry(true), Entry(false), Entry(true), Entry(true)];
        ledger = ledger with { Reports = entries };

        // Act
        IReadOnlyList<MandateReportEntry> reports = SupervisorSummary.PauseReports(ledger);

        // Assert
        reports.Should().Equal(entries[0], entries[2], entries[3]);
    }

    private MandateReportEntry Entry(bool modelStarted)
    {
        EnvelopeId job = Id();
        EnvelopeId report = Id();
        return new MandateReportEntry(report, job, report.Timestamp, ReportStatus.Failed, modelStarted ? "claude_error" : "git_error", "slice 1", false, modelStarted);
    }

    private MandateLedger Ledger(int maxJobs, int reports, ReportStatus status = ReportStatus.Done)
    {
        var fields = new MandateFields("shop", "Build the shop", ["Read"], maxJobs, Granted.AddDays(3));
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, MandateId, MachineName.Central, HomeLaptop, Granted), fields);
        MandateReportEntry[] entries = [.. Enumerable.Range(0, reports).Select(_ =>
        {
            EnvelopeId job = Id();
            EnvelopeId report = Id();
            return new MandateReportEntry(report, job, report.Timestamp, status, status == ReportStatus.Done ? null : "claude_error", "slice 1", false, true);
        })];
        return new MandateLedger(MandateId, mandate, true, false, [], entries, null);
    }

    /// <summary>Central's wake on the checkout, with the model runner and the hook's self-test substituted.</summary>
    private SupervisorWake Wake(string? project, RegistrySnapshot registry, int runsPerHour = 20, IReadOnlyList<MachineName>? workMachines = null)
    {
        var signer = new EnvelopeSigner(_store);
        var git = new GitClient(new RecordingProcessRunner(), new GitClientOptions { Identity = new GitIdentity("zyggy (central)", "central@zyggy.org") }, _clock);
        var bus = new BusRepository(git, Substitute.For<IBusProvider>(), new BusIdentity(Acme, Central), _checkout.Root, signer, _clock, () => 0, new RecordingLogger<BusRepository>());
        SecretPatterns patterns = SecretPatterns.Load(Path.Combine(Golden.Directory, "secret-patterns", "secret-patterns.txt")).Patterns!;
        IPolicySource policy = Substitute.For<IPolicySource>();
        policy.GetAsync(Arg.Any<CancellationToken>()).Returns(NodePolicy.Default);
        return new SupervisorWake(
            new BusInventory(bus, _checkout.Root, signer, _clock, new RecordingLogger<BusInventory>()),
            new DecisionWriter(bus, signer, TestKeys.Acme1, patterns, _clock, new RecordingLogger<DecisionWriter>()),
            _model,
            policy,
            _processes,
            registry,
            new BusIdentity(Acme, Central),
            new SupervisorWakeOptions(project, runsPerHour, workMachines ?? [], [], _checkout.Root, _nodeDir, Hook, new Dictionary<string, string>(StringComparer.Ordinal), null),
            _clock,
            _log);
    }

    /// <summary>The node's scan with the project <c>desk</c> found.</summary>
    private RegistrySnapshot Found() =>
        RegistrySnapshotTests.With(new RegistryProject(Desk, ProjectDir.Replace('\\', '/'), "main", [], [], null));

    /// <summary>Several pickup passes, a minute apart on the fake clock.</summary>
    private async Task PassesAsync(SupervisorWake wake, CancellationToken ct)
    {
        foreach (int _ in Enumerable.Range(0, Passes))
        {
            await wake.RunAsync(ct);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }
    }

    /// <summary>The wake's own lines (<c>supervisor: …</c>), in order; a run's start and end lines are not among them.</summary>
    private string[] SupervisorLines() => [.. _log.Messages.Where(m => m.StartsWith("supervisor: ", StringComparison.Ordinal))];

    // The run ends in the background; its own pass follows. A read that meets a concurrent write is asked again.
    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken ct)
    {
        for (int i = 0; i < 500; i++)
        {
            try
            {
                if (condition())
                {
                    return;
                }
            }
            catch (InvalidOperationException)
            {
                // the log was written while it was read
            }

            await Task.Delay(10, ct);
        }
    }

    private async Task DropMandateAsync(CancellationToken ct)
    {
        var fields = new MandateFields("shop", "Build the shop", ["Read"], 10, Granted.AddDays(3));
        Model mandate = Model.CreateMandate(new EnvelopeHeader(Acme, MandateId, Central, HomeLaptop, Granted), fields);
        _checkout.Drop(BusPaths.EnvelopeFile(BusPaths.Mandates(Acme), MandateId), await SignedAsync(mandate, ct));
    }

    /// <summary>A signed done report of <paramref name="from"/> to Central, under the mandate unless <paramref name="mandate"/> is false.</summary>
    private async Task<EnvelopeId> DropReportAsync(MachineName from, CancellationToken ct, bool mandate = true)
    {
        EnvelopeId id = Id();
        Model report = Model.CreateReport(
            new EnvelopeHeader(Acme, id, from, Central, id.Timestamp, EnvelopePriority.Normal, Id()),
            mandate ? new ReportFields(ReportStatus.Done, null, NumTurns: 3, Model: "claude-test", Mandate: MandateId, Step: "slice 1") : new ReportFields(ReportStatus.Done, null),
            "## REPORT\nsummary: ok\n"u8.ToArray());
        _checkout.Drop(BusPaths.EnvelopeFile(BusPaths.Reports(Acme, from), id), await SignedAsync(report, ct));
        return id;
    }

    private async Task<EnvelopeId> DropQuestionAsync(MachineName from, CancellationToken ct)
    {
        EnvelopeId id = Id();
        Model question = Model.CreateQuestion(
            new EnvelopeHeader(Acme, id, from, Central, id.Timestamp),
            new QuestionFields("shop", "use the role", ["use the role"], Session: "a1b2c3d4"),
            Encoding.UTF8.GetBytes("Role central or machine central?\n"));
        _checkout.Drop(BusPaths.EnvelopeFile(BusPaths.Questions(Acme, from), id), await SignedAsync(question, ct));
        return id;
    }

    private async Task DropDecisionAsync(EnvelopeId inReplyTo, CancellationToken ct)
    {
        EnvelopeId id = Id();
        Model decision = Model.CreateDecision(
            new EnvelopeHeader(Acme, id, Central, HomeLaptop, id.Timestamp, EnvelopePriority.Normal, inReplyTo),
            new DecisionFields(DecisionKind.Answer, DecisionBasis.Reported, "nothing to undo"),
            "Decided.\n"u8.ToArray());
        _checkout.Drop(BusPaths.EnvelopeFile(BusPaths.Decisions(Acme, Central), id), await SignedAsync(decision, ct));
    }

    private async Task<byte[]> SignedAsync(Model envelope, CancellationToken ct)
    {
        EnvelopeResult signed = await new EnvelopeSigner(_store).SignAsync(envelope, TestKeys.Acme1, ct);
        return EnvelopeWriter.Serialize(signed.Envelope!);
    }
}
