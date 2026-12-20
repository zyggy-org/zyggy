using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Zyggy.Core.Configuration;
using Zyggy.Core.Health;
using Zyggy.Core.Policy;

namespace Zyggy.Core.Registry;

/// <summary>
/// The node's discovery cycle (spec 14, plan A3): scan the <c>devRoots</c>, replace the <see cref="RegistrySnapshot"/>, publish. One cycle at
/// start, then one every <see cref="DiscoveryOptions.Interval"/> on the injected clock; a tick while a cycle runs is skipped, never overlapped.
/// A failing scan keeps the previous snapshot and is warned once per streak; <see cref="FirstScan"/> completes after the first cycle's scan
/// whatever its outcome, so the host never waits forever. Notices are logged once per change of their subject set, never file content.
/// The Node's timer only schedules <see cref="RunAsync"/>.
/// </summary>
public sealed partial class DiscoveryLoop
{
    private readonly DiscoveryScanner _scanner;
    private readonly RegistrySnapshot _snapshot;
    private readonly RegistryPublisher _publisher;
    private readonly IPolicySource _policy;
    private readonly NodeConfiguration _configuration;
    private readonly DiscoveryOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<DiscoveryLoop> _log;
    private readonly TaskCompletionSource _firstScan = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dictionary<ScanNoticeKind, HashSet<string>> _noticed = [];
    private int _running;
    private Task _cycle = Task.CompletedTask;
    private long _lastCycleStartTicks = long.MinValue;
    private bool _published;
    private bool _scanFailedWarned;

    internal DiscoveryLoop(
        DiscoveryScanner scanner,
        RegistrySnapshot snapshot,
        RegistryPublisher publisher,
        IPolicySource policy,
        NodeConfiguration configuration,
        IOptions<DiscoveryOptions> options,
        TimeProvider clock,
        ILogger<DiscoveryLoop> log)
    {
        _scanner = scanner;
        _snapshot = snapshot;
        _publisher = publisher;
        _policy = policy;
        _configuration = configuration;
        _options = options.Value;
        _clock = clock;
        _log = log;
    }

    /// <summary>Gets a task that completes after the first cycle's scan (successful or not); the host awaits it before admitting any job (A1).</summary>
    public Task FirstScan => _firstScan.Task;

    /// <summary>Gets or sets the source of the <c>health</c> key at publish time; <see langword="null"/> keeps the bus copy's value.</summary>
    public Func<HealthLevel?> Health { get; set; } = () => null;

    /// <summary>Gets or sets what the first publish waits for (the host's readiness, A2); completed by default.</summary>
    public Func<CancellationToken, Task> BeforeFirstPublish { get; set; } = _ => Task.CompletedTask;

    /// <summary>Runs one cycle at start and then one per interval until cancelled.</summary>
    /// <param name="ct">Stops the loop.</param>
    /// <returns>A task that completes when the loop stops.</returns>
    public async Task RunAsync(CancellationToken ct)
    {
        // The file walk is synchronous: each cycle runs on the thread pool so a slow scan never blocks the timer or the host start-up.
        Task current = Task.Run(() => RunCycleAsync(ct), ct);
        using var timer = new PeriodicTimer(_options.Interval, _clock);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (!current.IsCompleted)
                {
                    LogSkipped(_log);
                    continue;
                }

                current = Task.Run(() => RunCycleAsync(ct), ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // stopping
        }

        try
        {
            await current.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // stopping
        }
    }

    /// <summary>Runs one scan → snapshot → publish cycle; a concurrent call returns at once.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the cycle ends.</returns>
    public async Task RunCycleAsync(CancellationToken ct)
    {
        if (!await TryRunCycleAsync(ct).ConfigureAwait(false))
        {
            LogSkipped(_log);
        }
    }

    /// <summary>
    /// Runs one cycle now, or — when a cycle is running — one more right after it (spec 55: a changed <c>devRoots</c> or
    /// <c>discovery.exclude</c> is published at once, never left to the next interval because a cycle happened to be running).
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when a cycle that started after this call has ended.</returns>
    public async Task RescanAsync(CancellationToken ct)
    {
        while (true)
        {
            Task running = Volatile.Read(ref _cycle);
            if (await TryRunCycleAsync(ct).ConfigureAwait(false))
            {
                return;
            }

            // The running cycle's own outcome is its business (it logs and keeps the snapshot); only its end matters here.
            await Task.WhenAny(running).WaitAsync(ct).ConfigureAwait(false);
            await Task.Yield();
        }
    }

    /// <summary>
    /// Spec 62 §5: makes sure the snapshot comes from a scan that started at or after <paramref name="since"/> (the job's claim), so a
    /// project published at any moment before it is seen. Nothing runs when the last finished cycle already started then; a running cycle
    /// is awaited, never doubled, and answers every caller it covers; only when it started earlier does one more cycle follow it.
    /// </summary>
    /// <param name="since">The instant the scan must not start before (the job's claim).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when such a cycle has ended (or has been seen to end).</returns>
    internal async Task RescanUnlessScannedSinceAsync(DateTimeOffset since, CancellationToken ct)
    {
        while (Interlocked.Read(ref _lastCycleStartTicks) < since.UtcTicks)
        {
            Task running = Volatile.Read(ref _cycle);
            if (await TryRunCycleAsync(ct).ConfigureAwait(false))
            {
                return;
            }

            // The running cycle's own outcome is its business; its start decides whether it answers this caller.
            await Task.WhenAny(running).WaitAsync(ct).ConfigureAwait(false);
            await Task.Yield();
        }
    }

    // One cycle unless one is running (false).
    private async Task<bool> TryRunCycleAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            return false;
        }

        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Volatile.Write(ref _cycle, ended.Task);
        long started = _clock.GetUtcNow().UtcTicks;
        try
        {
            await CycleAsync(ct).ConfigureAwait(false);
            return true;
        }
        finally
        {
            // Recorded when the cycle has ended, so a caller never takes a running cycle's start for a finished scan (spec 62 §5).
            Interlocked.Exchange(ref _lastCycleStartTicks, started);
            Volatile.Write(ref _running, 0);
            ended.TrySetResult();
        }
    }

    private async Task CycleAsync(CancellationToken ct)
    {
        using IDisposable? scope = _log.BeginScope(new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["tenant"] = _configuration.Tenant.Value,
            ["machine"] = _configuration.Machine.Value,
            ["phase"] = "discover",
        });
        ScanResult? scan = await ScanAsync(ct).ConfigureAwait(false);
        if (scan is null)
        {
            _firstScan.TrySetResult();
            return;
        }

        LogNotices(scan.Notices);
        RegistryDocument document = RegistryDocument.FromScan(_configuration, scan, _clock.GetUtcNow(), health: null, _options.Version);
        // The folders stay beside the document in memory (spec 56): the publisher only ever sees the document.
        _snapshot.Replace(document, scan.Folders, scan.Ambiguous);
        _firstScan.TrySetResult();
        if (!_published)
        {
            await BeforeFirstPublish(ct).ConfigureAwait(false);
            _published = true;
        }

        await _publisher.PublishAsync(document, Health(), ct).ConfigureAwait(false);
    }

    private async Task<ScanResult?> ScanAsync(CancellationToken ct)
    {
        try
        {
            NodePolicy policy = await _policy.GetAsync(ct).ConfigureAwait(false);
            ScanResult scan = await _scanner.ScanAsync(policy.DevRoots, _options.Detail, ct).ConfigureAwait(false);
            _scanFailedWarned = false;
            return scan;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (!_scanFailedWarned)
            {
                _scanFailedWarned = true;
                LogScanFailed(_log, exception.GetType().Name);
            }

            return null;
        }
    }

    private void LogNotices(IReadOnlyList<ScanNotice> notices)
    {
        foreach (ScanNoticeKind kind in Enum.GetValues<ScanNoticeKind>())
        {
            List<ScanNotice> current = notices.Where(n => n.Kind == kind).ToList();
            HashSet<string> previous = _noticed.TryGetValue(kind, out HashSet<string>? seen) ? seen : [];
            var subjects = new HashSet<string>(StringComparer.Ordinal);
            foreach (ScanNotice notice in current)
            {
                string key = notice.Subject + "\n" + notice.Detail;
                subjects.Add(key);
                if (previous.Contains(key))
                {
                    continue;
                }

                // The level is chosen by kind (spec 45 Q8): a nested root is configuration working as asked, not a problem.
                if (kind == ScanNoticeKind.RootNested)
                {
                    LogRootNested(_log, notice.Subject, notice.Detail);
                }
                else
                {
                    LogNotice(_log, NoticeText(notice));
                }
            }

            _noticed[kind] = subjects;
        }
    }

    /// <summary>How the owner resolves a duplicate name (spec 45, Failure modes); the same text as the <c>discover</c> verb's line.</summary>
    private const string DuplicateHint = " - set discovery.naming to path or rename one";

    private static string NoticeText(ScanNotice notice) => notice.Kind switch
    {
        ScanNoticeKind.DuplicateName => $"duplicate name {notice.Subject}: {notice.Detail}{DuplicateHint}",
        ScanNoticeKind.RootMissing => $"root missing {notice.Subject}",
        ScanNoticeKind.RootUnreadable => $"root unreadable {notice.Subject}",
        ScanNoticeKind.NameUnusable => $"name unusable for {notice.Subject}",
        ScanNoticeKind.ProjectCapReached => $"project cap reached ({notice.Detail})",
        ScanNoticeKind.EntryCapReached => $"entry cap reached in {notice.Subject} ({notice.Detail})",
        ScanNoticeKind.SecretRedacted => $"secret pattern {notice.Detail} redacted in {notice.Subject}",
        ScanNoticeKind.PatternsUnavailable => "secret patterns not registered; publishing names only",
        ScanNoticeKind.SlowScan => $"scan took {notice.Detail}",
        ScanNoticeKind.FolderUnreadable => $"folder unreadable {notice.Subject}",
        ScanNoticeKind.FolderCapReached => $"folder cap reached ({notice.Detail})",
        ScanNoticeKind.JobNeedsRefused => $"job needs left out in {notice.Subject}: {notice.Detail} breaks a limit or does not parse",
        _ => notice.Kind + " " + notice.Subject,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "discovery: {Notice}")]
    private static partial void LogNotice(ILogger logger, string notice);

    [LoggerMessage(Level = LogLevel.Information, Message = "discovery: root nested {Root} under {Parent}")]
    private static partial void LogRootNested(ILogger logger, string root, string? parent);

    [LoggerMessage(Level = LogLevel.Warning, Message = "discovery: scan failed {ExceptionType}")]
    private static partial void LogScanFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Debug, Message = "discovery: scan skipped, previous still running")]
    private static partial void LogSkipped(ILogger logger);
}
