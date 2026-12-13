using System.Collections.Concurrent;
using System.Text;

using Microsoft.Extensions.Logging;

using Zyggy.Core.Envelope;
using Zyggy.Core.Jobs;
using Zyggy.Core.Registry;
using Zyggy.Core.Runs;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Bus;

/// <summary>
/// The receiver's loop (founding spec §5 poll loop), hosted by the probe verb now and by the Node service later: start-up
/// check, one pull, then per tick — wait until the poller says so, ring the doorbell, pull only when the branch moved, and
/// for every inbox file verify → claim → handler → report, or reject. One request in flight at a time; one log line per
/// state change and nothing on a silent tick (§11); every entry scoped with <c>tenant</c>, <c>machine</c> and <c>phase</c>.
/// With a <see cref="JobGate"/> (the Node, spec 07) a verified job is admitted or deferred <em>before</em> the claim, and an admitted
/// job's run and report continue as a tracked task so the loop keeps polling; without one (the probe verbs) every job is admitted
/// and awaited inline, exactly as in deliverable 04.
/// </summary>
public sealed partial class BusListener : IDisposable
{
    private readonly IBusProvider _provider;
    private readonly BusRepository _bus;
    private readonly PollOptions _options;
    private readonly KeyId _signWith;
    private readonly TimeProvider _clock;
    private readonly Random _jitter;
    private readonly JobHandler _handler;
    private readonly ILogger<BusListener> _log;
    private readonly JobGate? _gate;
    private readonly BusPickup? _pickup;
    private readonly BusSweep? _sweep;
    private readonly TimeSpan _sweepInterval;
    private DateTimeOffset? _nextSweepUtc;
    private bool _sweepAnnounced;
    /// <summary>Spec 61: how often a finished run's report is signed in all before it is given up.</summary>
    private const int MaxSignTries = 10;

    private readonly ConcurrentDictionary<string, Task> _runs = new(StringComparer.Ordinal);
    /// <summary>Spec 61: the <see cref="JobFingerprint"/> of each live run's job, by job id.</summary>
    private readonly ConcurrentDictionary<string, string> _liveFingerprints = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, UnsignedResult> _unsigned = new(StringComparer.Ordinal);
    /// <summary>Spec 61 slice 5: the accepted withdrawal of each live run this node was told to stop, by job id.</summary>
    private readonly ConcurrentDictionary<string, SeenWithdrawal> _withdrawing = new(StringComparer.Ordinal);
    /// <summary>Spec 61 slice 5: the withdrawal files already named in a Warning by this process (one line per file per process).</summary>
    private readonly HashSet<string> _warnedWithdrawals = new(StringComparer.Ordinal);
    private readonly List<AcceptedJob> _deferredClaims = [];
    /// <summary>Deliverable 65 (BR-5): the jobs whose progress publish is failing, so the Warning is written once per failure streak.</summary>
    private readonly ConcurrentDictionary<string, byte> _progressFailing = new(StringComparer.Ordinal);
    private bool _pullErrorLogged;
    private IDisposable? _listenLock;

    /// <summary>
    /// The sentence behind a <see cref="BusStartupResult.KeyMissing"/> or <see cref="BusStartupResult.StoreUnavailable"/> start-up (spec 09 AC-6),
    /// or behind <see cref="BusStartupResult.ListenerRunning"/> when the listener has an owner record (spec 61 §4); null otherwise.
    /// </summary>
    public string? StartupDetail { get; private set; }
    private DateTimeOffset? _lastPollUtc;
    private DateTimeOffset? _lastPullUtc;
    private DateTimeOffset? _lastReportUtc;
    private string? _busHeadSha;
    private int _jobsClaimedByMe;
    private PollMode _mode = PollMode.Active;
    private DateTimeOffset? _nextSafetyFetchUtc;
    private bool _safetyFetchFailedLogged;

    /// <summary>Creates the listener.</summary>
    /// <param name="provider">The bus host seam.</param>
    /// <param name="bus">The repository layer for this node.</param>
    /// <param name="options">The poller's intervals.</param>
    /// <param name="signWith">The key this node signs reports with.</param>
    /// <param name="clock">The clock; the only time source.</param>
    /// <param name="jitter">The random source for the poll jitter.</param>
    /// <param name="handler">What to do with a verified, claimed job.</param>
    /// <param name="log">The logger.</param>
    /// <param name="gate">Consulted before every claim (spec 07); <see langword="null"/> admits every job and awaits its run inline.</param>
    /// <param name="pickup">Central's pickup (spec 13), run after the job pass of every successful pull; <see langword="null"/> on every other machine.</param>
    /// <param name="sweep">Central's sweep (spec 17), run after the start-up pickup and then every <paramref name="sweepInterval"/>, each right after a pull, job pass and pickup; <see langword="null"/> on every other machine.</param>
    /// <param name="sweepInterval">The time between two sweep passes (<c>sweep.intervalMinutes</c>); 60 minutes when <see langword="null"/>. Ignored without <paramref name="sweep"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="sweepInterval"/> is not positive.</exception>
    public BusListener(
        IBusProvider provider,
        BusRepository bus,
        PollOptions options,
        KeyId signWith,
        TimeProvider clock,
        Random jitter,
        JobHandler handler,
        ILogger<BusListener> log,
        JobGate? gate = null,
        BusPickup? pickup = null,
        BusSweep? sweep = null,
        TimeSpan? sweepInterval = null)
    {
        _sweepInterval = sweepInterval ?? TimeSpan.FromMinutes(60);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_sweepInterval, TimeSpan.Zero, nameof(sweepInterval));
        _sweep = sweep;
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _signWith = signWith ?? throw new ArgumentNullException(nameof(signWith));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _jitter = jitter ?? throw new ArgumentNullException(nameof(jitter));
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _gate = gate;
        _pickup = pickup;
        State = PollState.Initial(clock.GetUtcNow());
        Status = new ListenerStatus(State, null, null, null, null, 0, 0, PollMode.Active);
    }

    /// <summary>Gets the node's mandate check (deliverable 18); the production composition always sets it, a bare test listener may not.</summary>
    internal MandateIntake? Mandates { get; init; }

    /// <summary>Gets the node folder's kept results (spec 61); <see langword="null"/> when the composition has no node folder.</summary>
    internal KeptReports? Kept { get; init; }

    /// <summary>Gets the node folder's ids reported <c>done</c> in the last 14 days (spec 61); <see langword="null"/> when the composition has no node folder.</summary>
    internal ReportedDone? Done { get; init; }

    /// <summary>Gets the node folder's ids with a run started and not yet reported on the remote (spec 61); <see langword="null"/> when the composition has no node folder.</summary>
    internal RunningJobs? Running { get; init; }

    /// <summary>Gets the signal that stops a withdrawn job's live run (spec 61 slice 5); <see langword="null"/> when the handler is not the job runner.</summary>
    internal RunWithdrawals? Withdrawals { get; init; }

    /// <summary>
    /// Gets the live runs' facts whose progress records this node publishes (deliverable 65); <see langword="null"/> when the handler is not the
    /// job runner.
    /// </summary>
    internal RunProgress? Progress { get; init; }

    /// <summary>Gets the owner record beside the listen lock (spec 61 §4); <see langword="null"/> when the composition writes none.</summary>
    internal ListenerOwner? Owner { get; init; }

    /// <summary>Gets the clean-up of leftover worktrees (spec 61 §5); <see langword="null"/> when the handler is not the job runner or there is no node folder.</summary>
    internal Jobs.LeftoverWorktrees? Leftovers { get; init; }

    /// <summary>Gets Central's supervisor wake (deliverable 18), run after every pickup pass; <see langword="null"/> on every other machine.</summary>
    internal Supervision.SupervisorWake? Wake { get; init; }

    /// <summary>Gets the poller's state: health for the Node service and the probe's status line.</summary>
    public PollState State { get; private set; }

    /// <summary>Gets the health snapshot (spec 07): replaced as a whole on every change, safe to read from another thread.</summary>
    public ListenerStatus Status { get; private set; }

    /// <summary>
    /// The §5 start-up rule, then one pull and one pass over what is already waiting. A dirty tree is stashed; a wrong branch,
    /// a missing repository or tenant directory, a rebase in progress or a missing signing key is returned without pulling.
    /// </summary>
    /// <remarks>The owner-facing sentence for <see cref="BusStartupResult.KeyMissing"/> and <see cref="BusStartupResult.StoreUnavailable"/> is in <see cref="StartupDetail"/>.</remarks>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>What the start-up check found.</returns>
    public async Task<BusStartupResult> StartAsync(CancellationToken ct)
    {
        BusStartupResult result = await _bus.EnsureCleanAsync(ct).ConfigureAwait(false);
        if (result is not (BusStartupResult.Clean or BusStartupResult.Stashed))
        {
            return result;
        }

        SigningKeyCheck key = await _bus.CheckSigningKeyAsync(_signWith, ct).ConfigureAwait(false);
        if (key.State != SigningKeyState.Usable)
        {
            StartupDetail = key.Detail;
            return key.State == SigningKeyState.StoreUnavailable ? BusStartupResult.StoreUnavailable : BusStartupResult.KeyMissing;
        }

        if (_listenLock is null)
        {
            _listenLock = await _bus.TryAcquireListenLockAsync(ct).ConfigureAwait(false);
            if (_listenLock is null)
            {
                // Spec 61 §4: name the holder, and leave a record of the refused start for zyggy status.
                if (Owner is not null)
                {
                    StartupDetail = ListenerOwner.RefusalDetail(Owner.NoteRefused());
                }

                return BusStartupResult.ListenerRunning;
            }

            Owner?.Record();
        }

        if (_sweep is not null && !_sweepAnnounced)
        {
            _sweepAnnounced = true;
            using IDisposable? scope = Scope("sweep");
            LogSweepEvery(_sweepInterval.TotalMinutes);
        }

        BusSyncResult pull = await _bus.PullAsync(ct).ConfigureAwait(false);
        if (!pull.Succeeded)
        {
            using IDisposable? scope = Scope("pull");
            LogPullFailed(pull.Detail);
        }
        else
        {
            await NotePulledAsync(ct).ConfigureAwait(false);
            await PruneProgressAsync(ct).ConfigureAwait(false);
        }

        await ProcessOnceAsync(ct).ConfigureAwait(false);
        if (pull.Succeeded)
        {
            // Spec 61 §3: a node that crashed republishes at start-up without the runs it lost.
            await RefreshRunningAsync(wokeUp: false, ct).ConfigureAwait(false);
            await PickupAsync(ct).ConfigureAwait(false);
            await SweepAsync(ct).ConfigureAwait(false);
        }

        if (_sweep is not null)
        {
            _nextSweepUtc = _clock.GetUtcNow() + _sweepInterval;
        }

        State = PollState.Initial(_clock.GetUtcNow());
        _nextSafetyFetchUtc = State.NextDueUtc + _options.SafetyFetchInterval;
        Publish();
        return result;
    }

    /// <summary>
    /// Resumes this node's own claims after the start-up pull (spec 07, A7-5): every <c>jobs/claimed/*.md</c> of this machine is
    /// re-verified; a verifying one goes through the gate and, when admitted, through the handler and the report with <em>no second
    /// claim commit</em>; a deferred one waits inside its claim and is re-examined at the start of every later pass; one that does
    /// not verify is left for the sweep with one warning. Silent when there is nothing to resume.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How many claims were resumed (admitted or deferred).</returns>
    public async Task<int> ResumeClaimedAsync(CancellationToken ct)
    {
        // Spec 61 §5: at start-up, the leftover worktrees of jobs that have no claim and no run are cleaned, kept or listed.
        await CleanLeftoversAsync(null, ct).ConfigureAwait(false);
        IReadOnlyList<BusFile> files = await _bus.ListClaimedAsync(ct).ConfigureAwait(false);
        HashSet<string> waiting;
        lock (_deferredClaims)
        {
            waiting = [.. _deferredClaims.Select(c => c.File.Id.Value)];
        }

        files = [.. files.Where(f => !_runs.ContainsKey(f.Id.Value) && !waiting.Contains(f.Id.Value))];

        // Spec 61: a claim whose result is kept (or waits to be signed) is answered by that report, never run again — unless the file is
        // not the job that result belongs to: then it is refused.
        var resumable = new List<BusFile>();
        foreach (BusFile file in files)
        {
            if (!HasResult(file.Id))
            {
                resumable.Add(file);
            }
            else if (await _bus.VerifyClaimedAsync(file, ct).ConfigureAwait(false) is AcceptedJob withResult && OtherJobUnderId(withResult))
            {
                await RefuseOtherJobAsync(withResult, ct).ConfigureAwait(false);
            }
        }

        files = resumable;
        if (files.Count == 0)
        {
            return 0;
        }

        using (Scope("claim"))
        {
            LogResuming(files.Count);
        }

        int resumed = 0;
        foreach (BusFile file in files)
        {
            JobIntake intake = await _bus.VerifyClaimedAsync(file, ct).ConfigureAwait(false);
            if (intake is not AcceptedJob accepted)
            {
                using (Scope("claim"))
                {
                    LogClaimedNotVerifying(file.Id.Value);
                }

                continue;
            }

            if (OtherJobUnderId(accepted))
            {
                await RefuseOtherJobAsync(accepted, ct).ConfigureAwait(false);
                continue;
            }

            if (DoneMark(accepted.File.Id) is { } done)
            {
                await RemoveDuplicateAsync(accepted, done.At, ct).ConfigureAwait(false);
                continue;
            }

            resumed++;
            if (!await AdmitAndTrackClaimedAsync(accepted, ct).ConfigureAwait(false))
            {
                lock (_deferredClaims)
                {
                    _deferredClaims.Add(accepted);
                }
            }
        }

        // Spec 61 §3: the resumed runs are live again; Central's sweep waits for them.
        await RefreshRunningAsync(wokeUp: false, ct).ConfigureAwait(false);
        Publish();
        return resumed;
    }

    /// <summary>Waits until every tracked run has ended (the host calls it after cancelling, plan 07 A13); their faults were logged where they happened.</summary>
    /// <param name="ct">Cancellation token for the wait itself.</param>
    /// <returns>A task that completes when no run is pending.</returns>
    public async Task DrainAsync(CancellationToken ct)
    {
        // Deliverable 18: a supervisor run in flight is stopped and waited for like a job run.
        if (Wake is not null)
        {
            await Wake.StopAsync().WaitAsync(ct).ConfigureAwait(false);
        }

        Task[] pending = [.. _runs.Values];
        if (pending.Length == 0)
        {
            return;
        }

        await Task.WhenAll(pending).ContinueWith(_ => { }, ct, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).WaitAsync(ct).ConfigureAwait(false);

        // A run is complete before its untracking continuation (Track) has run on the completing thread; untrack the
        // drained runs here too so Status never counts a run DrainAsync has already waited for.
        foreach (KeyValuePair<string, Task> run in _runs)
        {
            if (run.Value.IsCompleted)
            {
                _runs.TryRemove(run.Key, out _);
            }
        }

        Publish();
    }

    /// <summary>Releases the one-listener-per-checkout lock (patch 0.8.1).</summary>
    public void Dispose()
    {
        if (_listenLock is not null)
        {
            // Spec 61 §4: a clean stop removes its own owner record, while it still holds the lock.
            Owner?.Release();
        }

        _listenLock?.Dispose();
        _listenLock = null;
    }

    /// <summary>
    /// One pass over the inbox: every file is verified before anything else; an accepted job is claimed, handed to the
    /// handler only when the claim is pushed or deferred, and answered with a signed report; a refused file is rejected.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How many inbox files were handled (claimed or rejected).</returns>
    public async Task<int> ProcessOnceAsync(CancellationToken ct)
    {
        await SignUnsignedAsync(ct).ConfigureAwait(false);
        await WriteKeptReportsAsync(ct).ConfigureAwait(false);
        await HandleWithdrawalsAsync(ct).ConfigureAwait(false);
        await RetryDeferredClaimsAsync(ct).ConfigureAwait(false);
        int handled = 0;
        int deferredBefore = await _bus.UnpushedCommitCountAsync(ct).ConfigureAwait(false);
        foreach (BusFile file in await _bus.ListNewJobsAsync(ct).ConfigureAwait(false))
        {
            bool hasResult = HasResult(file.Id);
            JobIntake intake = await _bus.VerifyIntakeAsync(file, ct).ConfigureAwait(false);
            if (intake is AcceptedJob again && await AnsweredWithoutRunAsync(again, hasResult, ct).ConfigureAwait(false))
            {
                deferredBefore = await _bus.UnpushedCommitCountAsync(ct).ConfigureAwait(false);
                continue;
            }

            if (hasResult)
            {
                // Spec 61: a job whose result is kept (or waits to be signed) is answered by that report, never run again.
                continue;
            }

            if (intake is AcceptedJob verified && Mandates is not null)
            {
                // Deliverable 18: a job under a mandate is matched against this node's checkout before the gate, the claim or the model.
                if (await Mandates.CheckAsync(verified, ct).ConfigureAwait(false) is not { } checkedIntake)
                {
                    continue;
                }

                intake = checkedIntake;
            }

            switch (intake)
            {
                case RejectedJob rejected:
                    using (Scope("reject"))
                    {
                        if (rejected.Reason == EnvelopeRejectionReason.MandateInvalid)
                        {
                            LogMandateRefused(file.Id.Value, rejected.Mandate?.Value ?? "-", rejected.Detail);
                        }

                        WriteOutcome outcome = await _bus.RejectAsync(rejected, _signWith, ct).ConfigureAwait(false);
                        deferredBefore = await NoteDeferredAsync(outcome, deferredBefore, ct).ConfigureAwait(false);
                        if (outcome is not WriteFailed)
                        {
                            handled++;
                        }
                    }

                    break;
                case AcceptedJob { Job.Job.Deliver: JobDelivery.Session }:
                    // Deliverable 18: a session task waits for a live session's turn end (`zyggy work --turn-end`); the node service never runs it.
                    break;
                case AcceptedJob accepted:
                    if (await AdmitClaimAndTrackAsync(accepted, ct).ConfigureAwait(false))
                    {
                        handled++;
                    }

                    deferredBefore = await _bus.UnpushedCommitCountAsync(ct).ConfigureAwait(false);
                    break;
                default:
                    break;
            }
        }

        await PublishProgressAsync(ct).ConfigureAwait(false);
        Publish();
        return handled;
    }

    /// <summary>
    /// Deliverable 65 (BR-3, BR-5): writes the progress record of every live run that is due, each replacing the job's previous one. A record
    /// that could not be written stays due and is tried again at the next pass. A record committed but not pushed counts as written: its
    /// commit goes with the next write, so a refused push makes no new commit before the record is due again (BR-4), and the streak is
    /// logged once. Nothing here touches a run, its report or its worktree.
    /// </summary>
    private async Task PublishProgressAsync(CancellationToken ct)
    {
        if (Progress is null)
        {
            return;
        }

        // Spec 67 BR-4: the due check awaits the worktree runs' git counts, which take no lock.
        foreach (DueRecord due in await Progress.DueAsync(ct).ConfigureAwait(false))
        {
            string? failedAt;
            bool written = false;
            try
            {
                // the due list was taken before the write lock: a run that ended meanwhile gets no record (its report removes the last one)
                EnvelopeId job = due.Job;
                WriteOutcome outcome = await _bus.PublishProgressAsync(job, due.Fields, due.Body, Progress.Live(), _signWith, ct, () => Progress.Live().Contains(job)).ConfigureAwait(false);
                written = outcome is Pushed or Deferred;
                failedAt = outcome switch
                {
                    Pushed => null,
                    WriteFailed { Stage: "ended" } => null,
                    Deferred => "push",
                    WriteFailed failed => failed.Stage,
                    _ => "write",
                };
            }
            catch (BusBusyException)
            {
                failedAt = "lock";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                failedAt = "io";
            }

            if (written)
            {
                Progress.Published(due.Job, due.Fields, due.Body);
            }

            if (failedAt is null)
            {
                _progressFailing.TryRemove(due.Job.Value, out _);
            }
            else if (_progressFailing.TryAdd(due.Job.Value, 0))
            {
                // one Warning per failure streak (BR-5); an unwritten record stays due and the next pass tries again
                using IDisposable? scope = Scope("progress");
                LogProgressPublishFailed(due.Job.Value, failedAt);
            }
        }
    }

    /// <summary>
    /// Deliverable 65 (BR-2): at start, this node's own <c>progress/</c> files of jobs it does not run and files older than 24 hours leave the
    /// bus; a failure here changes nothing (the write logs it) and the next publish prunes again.
    /// </summary>
    private async Task PruneProgressAsync(CancellationToken ct)
    {
        if (Progress is null)
        {
            return;
        }

        try
        {
            await _bus.PruneProgressAsync(Progress.Live(), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or BusBusyException)
        {
            // the next publish prunes again
        }
    }

    /// <summary>
    /// The loop with a fixed mode (the probe verbs: always <see cref="PollMode.Active"/>); see <see cref="RunAsync(PollModeSelector, CancellationToken)"/>.
    /// </summary>
    /// <param name="mode">The host's poll mode.</param>
    /// <param name="ct">Cancellation token; cancellation ends the loop normally.</param>
    /// <returns>A task that completes when the loop ends.</returns>
    public Task RunAsync(PollMode mode, CancellationToken ct) => RunAsync(_ => mode, ct);

    /// <summary>
    /// The loop (§5): wait until the poller's next due instant or the next safety fetch, whichever is first; a due safety fetch
    /// compares <c>origin/&lt;branch&gt;</c> with <c>HEAD</c> and, when the branch moved behind the doorbell, warns, forgets the ETag,
    /// pulls and processes; a due tick re-evaluates the mode (one <c>poll mode</c> line per change; <c>Idle → Active</c> processes the
    /// inbox without a pull), rings the doorbell, applies the outcome, and pulls and processes when the branch moved — once per tick.
    /// Ends when <paramref name="ct"/> is cancelled.
    /// </summary>
    /// <param name="mode">The host's poll mode per instant (the Node: its work hours).</param>
    /// <param name="ct">Cancellation token; cancellation ends the loop normally.</param>
    /// <returns>A task that completes when the loop ends.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="mode"/> is null.</exception>
    public async Task RunAsync(PollModeSelector mode, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mode);
        _nextSafetyFetchUtc ??= _clock.GetUtcNow() + _options.SafetyFetchInterval;
        if (_sweep is not null)
        {
            _nextSweepUtc ??= _clock.GetUtcNow() + _sweepInterval;
        }

        try
        {
            while (!ct.IsCancellationRequested)
            {
                DateTimeOffset due = State.NextDueUtc < _nextSafetyFetchUtc.Value ? State.NextDueUtc : _nextSafetyFetchUtc.Value;
                if (_nextSweepUtc is { } sweepDue && sweepDue < due)
                {
                    due = sweepDue;
                }

                TimeSpan wait = due - _clock.GetUtcNow();
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, _clock, ct).ConfigureAwait(false);
                }

                DateTimeOffset now = _clock.GetUtcNow();
                bool pulledThisTick = false;

                // Spec 61 §3: a tick that starts more than the sleep gap after its due instant is a noted wake-up (the clock jumped while the
                // loop waited or worked; the node's passes are short, its runs tracked behind the gate); handled after the safety fetch and
                // the sweep, so a pull this tick already made is not repeated.
                bool wokeUp = now - due > AwakeClock.SleepGap;
                if (now >= _nextSafetyFetchUtc.Value)
                {
                    pulledThisTick = await SafetyFetchAsync(ct).ConfigureAwait(false);
                    _nextSafetyFetchUtc = now + _options.SafetyFetchInterval;
                }

                // Spec 17: on Central, every sweep interval a pass right after a pickup pass — after this tick's pull when there was one,
                // else after a pull of its own. A failed pull skips the pass (logged once per streak); the next interval tries again.
                if (_nextSweepUtc is { } nextSweep && now >= nextSweep)
                {
                    _nextSweepUtc = now + _sweepInterval;
                    if (pulledThisTick)
                    {
                        await SweepAsync(ct).ConfigureAwait(false);
                    }
                    else if (await PullAndNoteAsync(ct).ConfigureAwait(false))
                    {
                        pulledThisTick = true;
                        await ProcessOnceAsync(ct).ConfigureAwait(false);
                        await PickupAsync(ct).ConfigureAwait(false);
                        await SweepAsync(ct).ConfigureAwait(false);
                    }
                }

                // Spec 61 §3: at a noted wake-up the node pulls at once (unless this tick already did) and refreshes its registry's running
                // list and last_seen, so Central sees the live runs again before its next sweep.
                if (wokeUp)
                {
                    if (!pulledThisTick && await PullAndNoteAsync(ct).ConfigureAwait(false))
                    {
                        pulledThisTick = true;
                        await ProcessOnceAsync(ct).ConfigureAwait(false);
                        await PickupAsync(ct).ConfigureAwait(false);
                    }

                    if (pulledThisTick)
                    {
                        await RefreshRunningAsync(wokeUp: true, ct).ConfigureAwait(false);
                    }
                }

                if (now < State.NextDueUtc)
                {
                    continue;
                }

                PollMode currentMode = mode(now);
                if (currentMode != _mode)
                {
                    bool opened = _mode == PollMode.Idle && currentMode == PollMode.Active;
                    _mode = currentMode;
                    using (Scope("poll"))
                    {
                        string modeText = currentMode.ToString();
                        LogPollMode(modeText);
                    }

                    if (opened && !pulledThisTick)
                    {
                        await ProcessOnceAsync(ct).ConfigureAwait(false);
                    }
                }

                HeadProbe outcome = await _provider.ProbeHeadAsync(State.ETag, ct).ConfigureAwait(false);
                _lastPollUtc = _clock.GetUtcNow();
                PollTransition transition = State.Apply(outcome, currentMode, _lastPollUtc.Value, (_jitter.NextDouble() * 2) - 1, _options);
                State = transition.State;
                Publish();
                if (transition.PhaseChanged is { } phase)
                {
                    using IDisposable? scope = Scope("poll");
                    string detail = outcome is Unreachable unreachable ? unreachable.Detail : string.Empty;
                    if (phase == PollPhase.Polling)
                    {
                        LogPhasePolling();
                    }
                    else
                    {
                        LogPhaseBackoff(phase, State.BackoffUntilUtc, detail);
                    }

                    _pullErrorLogged = false;
                }

                // Deliverable 65: every due tick publishes the live runs' records that are due, also when the branch did not move.
                await PublishProgressAsync(ct).ConfigureAwait(false);
                if (!transition.Pull || pulledThisTick)
                {
                    continue;
                }

                if (await PullAndNoteAsync(ct).ConfigureAwait(false))
                {
                    await ProcessOnceAsync(ct).ConfigureAwait(false);
                    await PickupAsync(ct).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // the host asked us to stop
        }
    }

    /// <summary>§5 item 2 as amended by A13-7: on Central, the pickup after the job pass of a successful pull; a no-op elsewhere.</summary>
    /// <remarks>Deliverable 18: Central's supervisor wake follows every pickup pass; it starts its run in the background and never throws but on cancellation.</remarks>
    private async Task PickupAsync(CancellationToken ct)
    {
        if (_pickup is not null)
        {
            await _pickup.RunAsync(ct).ConfigureAwait(false);
        }

        if (Wake is not null)
        {
            await Wake.RunAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>Spec 17: on Central, one sweep pass (it logs its own actions and failures and never throws but on cancellation); a no-op elsewhere.</summary>
    private Task SweepAsync(CancellationToken ct) => _sweep is null ? Task.CompletedTask : _sweep.RunAsync(ct);

    /// <summary>The §5 item 6 safety fetch: Moved ⇒ one warning, the ETag forgotten, a pull and a pass; Failed ⇒ one warning per streak; Unchanged ⇒ silence. True when a pull happened.</summary>
    private async Task<bool> SafetyFetchAsync(CancellationToken ct)
    {
        SafetyFetchResult result = await _bus.SafetyFetchAsync(ct).ConfigureAwait(false);
        switch (result.Outcome)
        {
            case SafetyFetchOutcome.Moved:
                _safetyFetchFailedLogged = false;
                using (Scope("pull"))
                {
                    LogSafetyFetchMoved();
                }

                State = State with { ETag = null };
                if (await PullAndNoteAsync(ct).ConfigureAwait(false))
                {
                    await ProcessOnceAsync(ct).ConfigureAwait(false);
                    await PickupAsync(ct).ConfigureAwait(false);
                    return true;
                }

                return false;
            case SafetyFetchOutcome.Failed:
                if (!_safetyFetchFailedLogged)
                {
                    _safetyFetchFailedLogged = true;
                    using (Scope("pull"))
                    {
                        LogSafetyFetchFailed(result.Detail);
                    }
                }

                return false;
            default:
                _safetyFetchFailedLogged = false;

                // Plan 14 Step 8: another writer on this checkout (the node's registry publish, a CLI verb) pulls before it commits, so the
                // remote and the local head can agree while the listener never saw the commits that pull brought in. A head that moved
                // since the listener's last pass gets one pass now, without a pull.
                // The warning is the same as for a moved remote, and only when jobs actually arrived that way — never for the listener's own commits.
                if (await _bus.HeadShaAsync(ct).ConfigureAwait(false) is { } head && !string.Equals(head, _busHeadSha, StringComparison.Ordinal))
                {
                    _busHeadSha = head;
                    Publish();
                    if ((await _bus.ListNewJobsAsync(ct).ConfigureAwait(false)).Count > 0)
                    {
                        using (Scope("pull"))
                        {
                            LogSafetyFetchMoved();
                        }
                    }

                    await ProcessOnceAsync(ct).ConfigureAwait(false);
                    await PickupAsync(ct).ConfigureAwait(false);
                    return true;
                }

                return false;
        }
    }

    /// <summary>One pull with the once-per-streak error line; true when it succeeded.</summary>
    private async Task<bool> PullAndNoteAsync(CancellationToken ct)
    {
        using (Scope("pull"))
        {
            BusSyncResult pull = await _bus.PullAsync(ct).ConfigureAwait(false);
            if (!pull.Succeeded)
            {
                if (!_pullErrorLogged)
                {
                    _pullErrorLogged = true;
                    LogPullFailed(pull.Detail);
                }

                return false;
            }

            _pullErrorLogged = false;
            await NotePulledAsync(ct).ConfigureAwait(false);
            return true;
        }
    }

    /// <summary>Spec 61: true when a result of <paramref name="job"/> is kept in the node folder or waits to be signed.</summary>
    private bool HasResult(EnvelopeId job)
    {
        bool kept = false;
        KeptStore(() => kept = Kept?.Has(job) == true, job);
        return kept || _unsigned.ContainsKey(job.Value);
    }

    /// <summary>
    /// Spec 61: when this node reported <paramref name="job"/> <c>done</c> within 14 days, that record; a node folder that cannot be read
    /// counts as never, and an invalid record (unreadable, without fingerprint, dated in the future) is removed with one Warning and never counts.
    /// </summary>
    private JobMark? DoneMark(EnvelopeId job)
    {
        JobMark? mark = null;
        string? invalid = null;
        KeptStore(() => mark = Done?.Find(job, _clock.GetUtcNow(), out invalid), job);
        if (invalid is not null)
        {
            using IDisposable? scope = Scope("claim");
            LogMarkInvalid(Done!.Name, job.Value, invalid);
        }

        return mark;
    }

    /// <summary>Spec 61: the fingerprint of the job whose run this node started under <paramref name="job"/>: the live run's, else the node folder's record.</summary>
    private string? RunFingerprint(EnvelopeId job)
    {
        if (_liveFingerprints.TryGetValue(job.Value, out string? live))
        {
            return live;
        }

        string? recorded = null;
        string? invalid = null;
        KeptStore(() => recorded = Running?.Find(job, _clock.GetUtcNow(), out invalid)?.Fingerprint, job);
        if (invalid is not null)
        {
            using IDisposable? scope = Scope("claim");
            LogMarkInvalid(Running!.Name, job.Value, invalid);
        }

        return recorded;
    }

    /// <summary>
    /// Spec 61: true when <paramref name="accepted"/> carries the id of a job this node runs, ran or reported <c>done</c>, but is not that job
    /// (its <see cref="JobFingerprint"/> differs; Central's re-queue keeps it).
    /// </summary>
    private bool OtherJobUnderId(AcceptedJob accepted)
    {
        string fingerprint = JobFingerprint.Of(accepted.Job);
        string? run = RunFingerprint(accepted.File.Id);
        if (run is not null)
        {
            return !string.Equals(run, fingerprint, StringComparison.Ordinal);
        }

        return DoneMark(accepted.File.Id) is { } done && !string.Equals(done.Fingerprint, fingerprint, StringComparison.Ordinal);
    }

    /// <summary>
    /// Spec 61: refuses a different envelope under the id of a job this node runs, ran or reported <c>done</c>: moved to <c>jobs/rejected/</c>
    /// with a signed <c>rejected</c> report, reason <c>invalid_field</c> (field <c>id</c>), one Warning (the repository's rejection line).
    /// </summary>
    private async Task RefuseOtherJobAsync(AcceptedJob accepted, CancellationToken ct)
    {
        string id = accepted.File.Id.Value;
        var refused = new RejectedJob(accepted.File, EnvelopeRejectionReason.InvalidField, "id", "envelope differs from the job this id belongs to", accepted.Job.Header.From)
        {
            Mandate = accepted.Job.Job?.Mandate,
            Step = accepted.Job.Job?.Step,
            JobType = accepted.Job.Job?.JobType,
            Note = "job " + id + ": envelope differs from the job this id belongs to",
        };
        using (Scope("reject"))
        {
            if (await _bus.RejectAsync(refused, _signWith, ct).ConfigureAwait(false) is WriteFailed failed)
            {
                LogWriteFailed("reject", id, failed.Stage, failed.Detail);
            }
        }
    }

    /// <summary>
    /// Spec 61 "Never a second run", at intake: a file that carries the id of a job this node runs, ran or reported <c>done</c> but is not
    /// that job is refused; one that is the live run's job is claimed without starting anything (the live run's report answers it); one
    /// that is the job this node reported <c>done</c> within 14 days is removed as a duplicate. True when the file was dealt with that way and
    /// must not go through the gate. <paramref name="hasResult"/>: the id has a kept result, which answers the same job without a write here.
    /// </summary>
    private async Task<bool> AnsweredWithoutRunAsync(AcceptedJob accepted, bool hasResult, CancellationToken ct)
    {
        string id = accepted.File.Id.Value;
        if (OtherJobUnderId(accepted))
        {
            await RefuseOtherJobAsync(accepted, ct).ConfigureAwait(false);
            return true;
        }

        if (hasResult)
        {
            return false;
        }

        if (_runs.ContainsKey(id))
        {
            using (Scope("claim"))
            {
                WriteOutcome claim = await _bus.ClaimAsync(accepted, LiveRuns(), ct).ConfigureAwait(false);
                if (claim is WriteFailed failed)
                {
                    LogWriteFailed("claim", id, failed.Stage, failed.Detail);
                }
                else
                {
                    LogReclaimed(id, claim is Deferred ? "deferred" : "pushed");
                }
            }

            return true;
        }

        if (DoneMark(accepted.File.Id) is { } done)
        {
            await RemoveDuplicateAsync(accepted, done.At, ct).ConfigureAwait(false);
            return true;
        }

        return false;
    }

    /// <summary>Spec 61: removes the file of a job this node reported <c>done</c> at <paramref name="doneAt"/>, with one Warning; no run, no second report.</summary>
    private async Task RemoveDuplicateAsync(AcceptedJob accepted, DateTimeOffset doneAt, CancellationToken ct)
    {
        using (Scope("claim"))
        {
            WriteOutcome removed = await _bus.RemoveDuplicateAsync(accepted, ct).ConfigureAwait(false);
            if (removed is WriteFailed failed)
            {
                LogWriteFailed("duplicate removal", accepted.File.Id.Value, failed.Stage, failed.Detail);
            }
            else
            {
                KeptStore(() => Running?.Forget(accepted.File.Id), accepted.File.Id);
                LogDuplicate(accepted.File.Id.Value, doneAt);
            }
        }
    }

    /// <summary>Spec 61: one Warning per invalid record a node-folder store removed while noting an id.</summary>
    private void LogInvalidMarks(JobMarks? store, IReadOnlyList<(string Name, string Why)>? invalid)
    {
        if (store is null || invalid is null)
        {
            return;
        }

        foreach ((string name, string why) in invalid)
        {
            LogMarkInvalid(store.Name, name, why);
        }
    }

    /// <summary>Gate → claim (inline) → run and report (tracked when there is a gate, awaited when there is none). False when nothing was claimed.</summary>
    private async Task<bool> AdmitClaimAndTrackAsync(AcceptedJob accepted, CancellationToken ct)
    {
        IDisposable lease;
        if (_gate is null)
        {
            lease = NoopLease.Instance;
        }
        else
        {
            AdmissionDecision decision = await _gate(accepted.Job, ct).ConfigureAwait(false);
            if (decision is not Admitted admitted)
            {
                return false;
            }

            lease = admitted.Lease;
        }

        int deferredBefore = await _bus.UnpushedCommitCountAsync(ct).ConfigureAwait(false);
        WriteOutcome claim;
        using (Scope("claim"))
        {
            claim = await _bus.ClaimAsync(accepted, LiveRuns(plus: accepted.File.Id), ct).ConfigureAwait(false);
            if (claim is WriteFailed failed)
            {
                LogWriteFailed("claim", accepted.File.Id.Value, failed.Stage, failed.Detail);
                lease.Dispose();
                return false;
            }

            LogClaimed(accepted.File.Id.Value, accepted.Job.Header.From.Value, claim is Deferred ? "deferred" : "pushed");
            deferredBefore = await NoteDeferredAsync(claim, deferredBefore, ct).ConfigureAwait(false);
        }

        Task run = Track(accepted, () => RunAndReportAsync(accepted, lease, deferredBefore, ct));
        if (_gate is null)
        {
            await run.ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>A resumed claim: gate → handler → report, the claim step skipped. False when the gate deferred it.</summary>
    private async Task<bool> AdmitAndTrackClaimedAsync(AcceptedJob accepted, CancellationToken ct)
    {
        IDisposable lease;
        if (_gate is null)
        {
            lease = NoopLease.Instance;
        }
        else
        {
            AdmissionDecision decision = await _gate(accepted.Job, ct).ConfigureAwait(false);
            if (decision is not Admitted admitted)
            {
                return false;
            }

            lease = admitted.Lease;
        }

        int deferredBefore = await _bus.UnpushedCommitCountAsync(ct).ConfigureAwait(false);
        Task run = Track(accepted, () => RunAndReportAsync(accepted, lease, deferredBefore, ct));
        if (_gate is null)
        {
            await run.ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Re-examines the resumed claims the gate deferred; an admitted one leaves the list and runs.</summary>
    private async Task RetryDeferredClaimsAsync(CancellationToken ct)
    {
        AcceptedJob[] waiting;
        lock (_deferredClaims)
        {
            waiting = [.. _deferredClaims];
        }

        foreach (AcceptedJob accepted in waiting)
        {
            if (await AdmitAndTrackClaimedAsync(accepted, ct).ConfigureAwait(false))
            {
                lock (_deferredClaims)
                {
                    _deferredClaims.Remove(accepted);
                }
            }
        }
    }

    /// <summary>Registers a run so <see cref="Status"/> counts it and <see cref="DrainAsync"/> waits for it; removed when it ends.</summary>
    /// <remarks>Spec 61: the job's fingerprint is held for the live run and recorded in the node folder before the run starts.</remarks>
    private Task Track(AcceptedJob accepted, Func<Task> start)
    {
        string id = accepted.File.Id.Value;
        string fingerprint = JobFingerprint.Of(accepted.Job);
        _liveFingerprints[id] = fingerprint;
        KeptStore(() => LogInvalidMarks(Running, Running?.Note(accepted.File.Id, _clock.GetUtcNow(), fingerprint)), id);
        Task run = start();
        _runs[id] = run;
        _ = run.ContinueWith(
            t =>
            {
                _ = t.Exception; // observed: the run logged its own failure
                _runs.TryRemove(id, out _);
                _liveFingerprints.TryRemove(id, out _);
                _withdrawing.TryRemove(id, out _);
                Withdrawals?.Close(accepted.File.Id);
                Publish();
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        Publish();
        return run;
    }

    /// <summary>The handler call and the report for one claimed job; cancellation ends it without a report (the claim stays); the lease is always released.</summary>
    private async Task RunAndReportAsync(AcceptedJob accepted, IDisposable lease, int deferredBefore, CancellationToken ct)
    {
        try
        {
            await AnswerAsync(accepted, deferredBefore, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // the host asked us to stop: no report, the claim stays for the next start (spec 07)
        }
        finally
        {
            lease.Dispose();
        }
    }

    private async Task AnswerAsync(AcceptedJob accepted, int deferredBefore, CancellationToken ct)
    {
        JobReply reply;
        try
        {
            reply = await _handler(accepted.Job, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            using IDisposable? scope = Scope("report");
            LogHandlerFailed(accepted.File.Id.Value, ex.GetType().Name);
            return;
        }

        // Spec 61 slice 5: a run the runner stopped for a withdrawal reports "withdrawn by …" first, and its commit removes the withdrawal.
        string? withdrawalPath = null;
        if (string.Equals(reply.Reason, RunFailureReasonWire.ToWire(RunFailureReason.Withdrawn), StringComparison.Ordinal)
            && _withdrawing.TryGetValue(accepted.File.Id.Value, out SeenWithdrawal? seen))
        {
            withdrawalPath = seen.Path;
            reply = reply with { Body = Encoding.UTF8.GetBytes(WithdrawnLines(seen.Withdrawal) + Encoding.UTF8.GetString(reply.Body.Span)) };
        }

        using (Scope("report"))
        {
            var fields = new ReportFields(
                reply.Status,
                reply.Reason,
                reply.Started,
                reply.Finished,
                (int)Math.Max(0, Math.Round((reply.Finished - reply.Started).TotalSeconds)),
                reply.CostUsd,
                reply.InputTokens,
                reply.OutputTokens,
                reply.NumTurns,
                reply.Model,
                reply.FilesChanged,
                reply.DiffRef,
                accepted.Job.Job?.Mandate,
                accepted.Job.Job?.Step,
                reply.Attachment?.Name,
                reply.Attachment is { } file ? Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(file.Bytes.Span)) : null,
                reply.MaxTurns,
                reply.CacheWriteTokens,
                reply.CacheReadTokens,
                accepted.Job.Job?.JobType,
                reply.WorkStatus);
            await SignAndWriteAsync(new UnsignedResult(accepted, fields, reply, 0) { Withdrawal = withdrawalPath }, deferredBefore, ct).ConfigureAwait(false);
        }

        // Spec 61 §5: after each run, the leftover worktrees of finished jobs (this run's own folder is Finish's, and left alone here).
        await CleanLeftoversAsync(accepted.File.Id.Value, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Spec 61 §5: cleans the leftover worktrees whose id has no claim of this machine, no live run and no deferred claim
    /// (<paramref name="current"/> is the run that just ended); never fails the caller.
    /// </summary>
    private async Task CleanLeftoversAsync(string? current, CancellationToken ct)
    {
        if (Leftovers is null)
        {
            return;
        }

        try
        {
            HashSet<string> claimed = [.. (await _bus.ListClaimedAsync(ct).ConfigureAwait(false)).Select(f => f.Id.Value)];
            HashSet<string> deferred;
            lock (_deferredClaims)
            {
                deferred = [.. _deferredClaims.Select(c => c.File.Id.Value)];
            }

            await Leftovers.CleanAsync(id => id == current || _runs.ContainsKey(id) || claimed.Contains(id) || deferred.Contains(id), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // a leftover folder stays as it is; the next clean-up looks again
        }
    }

    /// <summary>
    /// Spec 61: signs a finished run's report, keeps it in the node folder and writes it to the bus. A signing failure holds the result in
    /// memory and signs it again at each later pass, at most <see cref="MaxSignTries"/> times in total (one Warning at the first failure,
    /// one Error when it is given up; the claim then stays for the sweep).
    /// </summary>
    private async Task SignAndWriteAsync(UnsignedResult result, int deferredBefore, CancellationToken ct)
    {
        AcceptedJob accepted = result.Job;
        JobReply reply = result.Reply;
        string id = accepted.File.Id.Value;
        (Model? signed, WriteFailed? signFailed) = await _bus.SignReportAsync(accepted, result.Fields, reply.Body, _signWith, ct).ConfigureAwait(false);
        if (signed is null)
        {
            int tries = result.Tries + 1;
            if (tries >= MaxSignTries)
            {
                _unsigned.TryRemove(id, out _);
                KeptStore(() => Running?.Forget(accepted.File.Id), id);
                LogSignGivenUp(id, tries);
            }
            else
            {
                _unsigned[id] = result with { Tries = tries };
                if (tries == 1)
                {
                    LogSignDeferred(id, signFailed!.Detail, MaxSignTries);
                }
            }

            return;
        }

        _unsigned.TryRemove(id, out _);

        // Spec 61: the result is kept in the node folder before the bus write and removed only once its commit is on the remote.
        byte[] bytes = EnvelopeWriter.Serialize(signed);
        string fingerprint = JobFingerprint.Of(accepted.Job);
        bool kept = KeptStore(() => Kept?.Keep(accepted.File.Id, bytes, reply.Attachment?.Bytes), accepted.File.Id);
        if (kept && reply.Status == ReportStatus.Done)
        {
            // Spec 61: a done id is remembered for 14 days, so a later copy of the job is removed as a duplicate, never run. Noted only
            // once the result is kept: a failed keep, or a crash before this line, never leaves a done id without a kept result or a report.
            KeptStore(() => LogInvalidMarks(Done, Done?.Note(accepted.File.Id, _clock.GetUtcNow(), fingerprint)), accepted.File.Id);
        }

        WriteOutcome report = await _bus.WriteReportAsync(signed, bytes, reply.Attachment?.Bytes, fingerprint, ct, result.Withdrawal, LiveRuns(minus: accepted.File.Id)).ConfigureAwait(false);
        if (report is WriteFailed failed)
        {
            LogWriteFailed("report", id, failed.Stage, failed.Detail);
            if (Kept is not null && kept)
            {
                LogReportKept(id);
            }

            return;
        }

        if (report is Pushed)
        {
            KeptStore(
                () =>
                {
                    Kept?.Remove(accepted.File.Id);
                    Running?.Forget(accepted.File.Id);
                },
                accepted.File.Id);
        }

        _lastReportUtc = _clock.GetUtcNow();
        string status = EnvelopeWire.ToWire(reply.Status);
        LogReported(id, status, report is Deferred ? "deferred" : "pushed");
        await NoteDeferredAsync(report, deferredBefore, ct).ConfigureAwait(false);
    }

    /// <summary>Spec 61: signs again, once per pass, the results whose signing failed (see <see cref="SignAndWriteAsync"/>).</summary>
    private async Task SignUnsignedAsync(CancellationToken ct)
    {
        foreach (UnsignedResult result in _unsigned.Values.ToArray())
        {
            using (Scope("report"))
            {
                int deferredBefore = await _bus.UnpushedCommitCountAsync(ct).ConfigureAwait(false);
                await SignAndWriteAsync(result, deferredBefore, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Spec 61: writes every kept result whose run has ended (after every pull and at start-up, as the first step of a pass); a result
    /// leaves the node folder once its report is on the remote, with one Information line. A failed write is logged by the repository
    /// and tried again at the next pass.
    /// </summary>
    private async Task WriteKeptReportsAsync(CancellationToken ct)
    {
        if (Kept is null)
        {
            return;
        }

        IReadOnlyList<KeptReport> pending = [];
        if (!KeptStore(() => pending = Kept.List(), "-"))
        {
            return;
        }

        foreach (KeptReport kept in pending)
        {
            if (_runs.ContainsKey(kept.Job.Value))
            {
                continue;
            }

            using (Scope("report"))
            {
                WriteOutcome outcome = await _bus.WriteKeptReportAsync(kept.Job, kept.Report, kept.Attachment is { } file ? new ReadOnlyMemory<byte>(file) : (ReadOnlyMemory<byte>?)null, RunFingerprint(kept.Job), ct, LiveRuns()).ConfigureAwait(false);
                if (outcome is WriteFailed { Stage: "verify" } refused)
                {
                    // Spec 61 (slice 1 correction a): a corrupt or foreign kept file is moved aside, never run, never written to the bus.
                    // Slice 2 correction: its id no longer counts as done either, so the job is run or reported, never dropped as a duplicate.
                    string? moved = null;
                    if (KeptStore(
                        () =>
                        {
                            moved = Kept.Quarantine(kept.Job);
                            Done?.Forget(kept.Job);
                        },
                        kept.Job))
                    {
                        LogKeptQuarantined(kept.Job.Value, refused.Detail, moved!);
                    }
                }
                else if (outcome is Pushed)
                {
                    KeptStore(
                        () =>
                        {
                            Kept.Remove(kept.Job);
                            Running?.Forget(kept.Job);
                        },
                        kept.Job);
                    _lastReportUtc = _clock.GetUtcNow();
                    LogKeptWritten(kept.Job.Value);
                }
            }
        }
    }

    /// <summary>Runs one change of the node folder's kept results; a disk failure is one Warning and never stops the report write. True when it succeeded.</summary>
    private bool KeptStore(Action change, EnvelopeId job) => KeptStore(change, job.Value);

    private bool KeptStore(Action change, string job)
    {
        try
        {
            change();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogKeptFailed(job, ex.Message);
            return false;
        }
    }

    /// <summary>After a successful pull: the instant, the head and this machine's claimed count for <see cref="Status"/>.</summary>
    private async Task NotePulledAsync(CancellationToken ct)
    {
        _lastPullUtc = _clock.GetUtcNow();
        _busHeadSha = await _bus.HeadShaAsync(ct).ConfigureAwait(false);
        _jobsClaimedByMe = (await _bus.ListClaimedAsync(ct).ConfigureAwait(false)).Count;
        Publish();
    }

    /// <summary>Spec 61 §3: the ids with a live run on this node, for the registry key <c>running</c>; <paramref name="plus"/> added, <paramref name="minus"/> left out.</summary>
    private List<EnvelopeId> LiveRuns(EnvelopeId? plus = null, EnvelopeId? minus = null)
    {
        var ids = new HashSet<string>(_runs.Keys, StringComparer.Ordinal);
        if (plus is not null)
        {
            ids.Add(plus.Value);
        }

        if (minus is not null)
        {
            ids.Remove(minus.Value);
        }

        return [.. ids.Order(StringComparer.Ordinal).Select(EnvelopeId.Parse)];
    }

    /// <summary>
    /// Spec 61 §3: rewrites this node's registry with its live runs and a fresh <c>last_seen</c> — at a noted wake-up always, at start-up
    /// (and after resuming claims) only when the bus copy lists other ids, so a clean start adds no commit. A failure is logged by the
    /// repository; the next claim, report or start-up writes the list again.
    /// </summary>
    private async Task RefreshRunningAsync(bool wokeUp, CancellationToken ct)
    {
        List<EnvelopeId> live = LiveRuns();
        if (!wokeUp)
        {
            byte[]? bytes = await _bus.ReadOwnRegistryAsync(ct).ConfigureAwait(false);
            if (bytes is null || RegistryDocument.Parse(bytes).Document is not { } copy || copy.Running.Select(r => r.Value).SequenceEqual(live.Select(r => r.Value), StringComparer.Ordinal))
            {
                return;
            }
        }

        using IDisposable? scope = Scope("running");
        if (await _bus.RefreshRunningAsync(live, ct).ConfigureAwait(false) is not (null or WriteFailed))
        {
            LogRunningRefreshed(live.Count, wokeUp ? "wake-up" : "start-up");
        }
    }

    private void Publish() =>
        Status = new ListenerStatus(State, _lastPollUtc, _lastPullUtc, _lastReportUtc, _busHeadSha, _runs.Count, _jobsClaimedByMe, _mode);

    /// <summary>After a pushed write, reports how many previously deferred commits went with it (§5, ex-OQ9).</summary>
    private async Task<int> NoteDeferredAsync(WriteOutcome outcome, int deferredBefore, CancellationToken ct)
    {
        int after = await _bus.UnpushedCommitCountAsync(ct).ConfigureAwait(false);
        if (outcome is Pushed && deferredBefore > 0 && after < deferredBefore)
        {
            LogPushedDeferred(deferredBefore - after);
        }

        return after;
    }

    private IDisposable? Scope(string phase)
    {
        if (!_log.IsEnabled(LogLevel.Information))
        {
            return null;
        }

        var scope = new Dictionary<string, object>
        {
            ["tenant"] = _bus.Me.Tenant.Value,
            ["machine"] = _bus.Me.Machine.Value,
            ["phase"] = phase,
        };
        return _log.BeginScope(scope);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Store} record of job {Id} is invalid ({Why}); ignored and removed")]
    private partial void LogMarkInvalid(string store, string id, string why);

    [LoggerMessage(Level = LogLevel.Information, Message = "claimed job {Id} from {From} ({Push})")]
    private partial void LogClaimed(string id, string from, string push);

    [LoggerMessage(Level = LogLevel.Information, Message = "reported job {Id}: {Status} ({Push})")]
    private partial void LogReported(string id, string status, string push);

    [LoggerMessage(Level = LogLevel.Warning, Message = "report of job {Id} kept in the node folder; it is written at a later pass")]
    private partial void LogReportKept(string id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "kept result of job {Id} not stored in the node folder: {Detail}")]
    private partial void LogKeptFailed(string id, string detail);

    [LoggerMessage(Level = LogLevel.Information, Message = "report of job {Id} written from the node folder")]
    private partial void LogKeptWritten(string id);

    [LoggerMessage(Level = LogLevel.Information, Message = "job {Id} is back in the inbox while its run is alive; claimed again without a second run ({Push})")]
    private partial void LogReclaimed(string id, string push);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id} was reported done by this node at {DoneAt}; removed as a duplicate, not run")]
    private partial void LogDuplicate(string id, DateTimeOffset doneAt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "kept result of job {Id} does not verify ({Detail}); moved to {Path}, never written to the bus")]
    private partial void LogKeptQuarantined(string id, string detail, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "report of job {Id} could not be signed ({Detail}); signing is tried again at each pass, {Max} tries in all")]
    private partial void LogSignDeferred(string id, string detail, int max);

    [LoggerMessage(Level = LogLevel.Error, Message = "report of job {Id} could not be signed after {Tries} tries; it is given up and the claim stays for the sweep")]
    private partial void LogSignGivenUp(string id, int tries);

    [LoggerMessage(Level = LogLevel.Warning, Message = "progress: publish failed for {Id}: {Step}")]
    private partial void LogProgressPublishFailed(string id, string step);

    [LoggerMessage(Level = LogLevel.Information, Message = "pushed {Count} deferred commit(s)")]
    private partial void LogPushedDeferred(int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "sweep every {Minutes} min")]
    private partial void LogSweepEvery(double minutes);

    [LoggerMessage(Level = LogLevel.Information, Message = "polling")]
    private partial void LogPhasePolling();

    [LoggerMessage(Level = LogLevel.Information, Message = "poll mode {Mode}")]
    private partial void LogPollMode(string mode);

    [LoggerMessage(Level = LogLevel.Information, Message = "resuming {Count} claimed job(s) from a previous run")]
    private partial void LogResuming(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "claimed job {Id} does not verify; left for the sweep")]
    private partial void LogClaimedNotVerifying(string id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "safety fetch: branch moved while the doorbell said unchanged; resynchronising")]
    private partial void LogSafetyFetchMoved();

    [LoggerMessage(Level = LogLevel.Warning, Message = "safety fetch failed: {Detail}")]
    private partial void LogSafetyFetchFailed(string detail);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Phase} until {Until}: {Detail}")]
    private partial void LogPhaseBackoff(PollPhase phase, DateTimeOffset? until, string detail);

    [LoggerMessage(Level = LogLevel.Error, Message = "pull failed: {Detail}")]
    private partial void LogPullFailed(string detail);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Action} of job {Id} failed at {Stage}: {Detail}")]
    private partial void LogWriteFailed(string action, string id, string stage, string detail);

    [LoggerMessage(Level = LogLevel.Information, Message = "registry running list refreshed at {Moment}: {Count} live run(s)")]
    private partial void LogRunningRefreshed(int count, string moment);

    [LoggerMessage(Level = LogLevel.Error, Message = "the handler threw {Exception} for job {Id}; the job stays claimed")]
    private partial void LogHandlerFailed(string id, string exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "job {Id} refused under mandate {Mandate}: {Limit}")]
    private partial void LogMandateRefused(string id, string mandate, string limit);

    /// <summary>Spec 61: a finished run's result whose report could not be signed yet, and how often signing was tried.</summary>
    private sealed record UnsignedResult(AcceptedJob Job, ReportFields Fields, JobReply Reply, int Tries)
    {
        /// <summary>Gets the withdrawal the report answers (spec 61 slice 5), removed in the report's commit.</summary>
        public string? Withdrawal { get; init; }
    }

    /// <summary>A verified withdrawal of a live run, and where it sits.</summary>
    private sealed record SeenWithdrawal(string Path, Model Withdrawal);

    /// <summary>The lease of the probe path (no gate): nothing to release.</summary>
    private sealed class NoopLease : IDisposable
    {
        public static NoopLease Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
