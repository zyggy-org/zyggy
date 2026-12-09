using Zyggy.Core.Envelope;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Bus;

/// <summary>Deliverable 65: the live progress record of a job this node runs.</summary>
public sealed partial class BusRepository
{
    /// <summary>BR-2: a node removes its own <c>progress/</c> files older than this, whatever job they name.</summary>
    internal static readonly TimeSpan ProgressMaxAge = TimeSpan.FromHours(24);

    /// <summary>
    /// Deliverable 65 (BR-1, BR-2): signs a progress record of <paramref name="job"/> with <paramref name="fields"/>, from this node to Central,
    /// and adds it to this node's own <c>nodes/&lt;me&gt;/progress/</c> folder; the same commit <c>&lt;tenant&gt; progress &lt;id&gt; &lt;me&gt;→central</c>
    /// removes the job's previous record, so the folder never holds two files of one job, and this node's files of jobs not in
    /// <paramref name="running"/> and files older than 24 hours (the prune of BR-2).
    /// </summary>
    /// <param name="job">The job the record is about, its <c>in_reply_to</c>.</param>
    /// <param name="fields">The observed facts.</param>
    /// <param name="body">The job's kept lines, already screened and bounded (slice 3), or empty.</param>
    /// <param name="running">The jobs with a live run on this node; their records are kept unless older than 24 hours.</param>
    /// <param name="signWith">The key this node signs with.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <param name="stillRunning">Asked once the write lock is held: when it answers <see langword="false"/> the job's run ended while this
    /// write waited (its report may already have removed its record), and nothing is written.</param>
    /// <returns>The write outcome; <see cref="WriteFailed"/> with stage <c>sign</c> or <c>secret-store</c> when the record could not be signed,
    /// and with stage <c>ended</c>, not logged, when the run ended before the lock.</returns>
    internal async Task<WriteOutcome> PublishProgressAsync(EnvelopeId job, ProgressFields fields, string body, IReadOnlyCollection<EnvelopeId> running, KeyId signWith, CancellationToken ct, Func<bool>? stillRunning = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(running);
        ArgumentNullException.ThrowIfNull(signWith);
        DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(_clock.GetUtcNow().ToUnixTimeSeconds());
        var header = new EnvelopeHeader(_me.Tenant, EnvelopeId.New(now), _me.Machine, MachineName.Central, now, EnvelopePriority.Normal, job);
        Model signed;
        try
        {
            EnvelopeResult result = await _signer.SignAsync(Model.CreateProgress(header, fields, System.Text.Encoding.UTF8.GetBytes(body)), signWith, ct).ConfigureAwait(false);
            if (!result.IsAccepted)
            {
                return new WriteFailed("sign", result.Rejection!.Detail);
            }

            signed = result.Envelope!;
        }
        catch (SecretStoreUnavailableException ex)
        {
            return new WriteFailed("secret-store", ex.Message);
        }

        byte[] bytes = EnvelopeWriter.Serialize(signed);
        string path = BusPaths.EnvelopeFile(BusPaths.Progress(_me.Tenant, _me.Machine), header.Id);
        AssertMayWrite(path, BusFolder.Progress);
        IReadOnlyList<string> replaced = await ProgressFilesToRemoveAsync(f => f.InReplyTo == job || IsStale(f, running), ct).ConfigureAwait(false);
        return await WriteAsync(
            Subject("progress", header.Id, _me.Machine.Value, MachineName.Central.Value),
            [path, .. replaced],
            async token =>
            {
                await WriteFileAsync(path, bytes, token).ConfigureAwait(false);
                WriteFailed? added = Failure("add", await _git.AddAsync(_checkoutRoot, [path], token).ConfigureAwait(false));
                return added is not null || replaced.Count == 0
                    ? added
                    : Failure("rm", await _git.RemoveAsync(_checkoutRoot, replaced, token).ConfigureAwait(false));
            },
            ct,
            quietDeferred: true,
            wanted: stillRunning,
            finishOnceStarted: true).ConfigureAwait(false);
    }

    /// <summary>
    /// Deliverable 65 (BR-2): removes this node's own <c>progress/</c> files of jobs not in <paramref name="running"/> and files older than
    /// 24 hours, in one commit <c>&lt;tenant&gt; progress-prune &lt;id&gt; &lt;me&gt;→central</c>; another machine's files are never touched.
    /// </summary>
    /// <param name="running">The jobs with a live run on this node.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The write outcome, or <see langword="null"/> when there was nothing to remove (nothing is written).</returns>
    internal async Task<WriteOutcome?> PruneProgressAsync(IReadOnlyCollection<EnvelopeId> running, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(running);
        IReadOnlyList<string> stale = await ProgressFilesToRemoveAsync(f => IsStale(f, running), ct).ConfigureAwait(false);
        if (stale.Count == 0)
        {
            return null;
        }

        return await WriteAsync(
            Subject("progress-prune", EnvelopeId.New(_clock.GetUtcNow()), _me.Machine.Value, MachineName.Central.Value),
            stale,
            async token =>
            {
                string[] present = [.. stale.Where(p => File.Exists(BusPaths.Resolve(_checkoutRoot, p)))];
                return present.Length == 0 ? null : Failure("rm", await _git.RemoveAsync(_checkoutRoot, present, token).ConfigureAwait(false));
            },
            ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Deliverable 65 (BR-2): inside a write, removes this node's own records about <paramref name="job"/> (the report's commit), adding their
    /// paths to the commit's <paramref name="paths"/>; nothing when there is none. Best effort, so progress never blocks a report: a record
    /// that cannot be read is not recognised, and one whose <c>git rm</c> fails is restored and left out of the commit; both are left for the
    /// prune of a later publish or the next start.
    /// </summary>
    private async Task RemoveProgressOfAsync(EnvelopeId job, List<string> paths, CancellationToken ct)
    {
        foreach (string record in await ProgressFilesToRemoveAsync(f => f.InReplyTo == job, ct).ConfigureAwait(false))
        {
            if ((await _git.RemoveAsync(_checkoutRoot, [record], ct).ConfigureAwait(false)).Succeeded)
            {
                paths.Add(record);
            }
            else
            {
                await RestoreAsync([record], ct).ConfigureAwait(false);
            }
        }
    }

    // BR-2: a file of a job this node does not run, or older than 24 hours (its created, or its file name's time when unreadable).
    private bool IsStale(ProgressFile file, IReadOnlyCollection<EnvelopeId> running) =>
        file.InReplyTo is null || !running.Contains(file.InReplyTo) || _clock.GetUtcNow() - file.Created > ProgressMaxAge;

    // This node's own progress/ files that match, read leniently: only this node writes the folder. A file that cannot be read (locked, no
    // access) is judged like one that does not parse: by its file name's time and no job.
    private async Task<IReadOnlyList<string>> ProgressFilesToRemoveAsync(Func<ProgressFile, bool> match, CancellationToken ct)
    {
        var paths = new List<string>();
        foreach (BusFile file in await ListFolderAsync(BusPaths.Progress(_me.Tenant, _me.Machine), ct).ConfigureAwait(false))
        {
            PeekedHeader? peeked = BusPaths.TryParse(file.RelativePath, out _)
                ? await PeekProgressAsync(file.RelativePath, ct).ConfigureAwait(false)
                : null;
            if (match(new ProgressFile(peeked?.InReplyTo, peeked?.Created ?? file.Id.Timestamp)))
            {
                AssertMayWrite(file.RelativePath, BusFolder.Progress);
                paths.Add(file.RelativePath);
            }
        }

        return paths;
    }

    private async Task<PeekedHeader?> PeekProgressAsync(string relativePath, CancellationToken ct)
    {
        try
        {
            return EnvelopeParser.PeekHeader(await File.ReadAllBytesAsync(BusPaths.Resolve(_checkoutRoot, relativePath), ct).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private sealed record ProgressFile(EnvelopeId? InReplyTo, DateTimeOffset Created);
}
