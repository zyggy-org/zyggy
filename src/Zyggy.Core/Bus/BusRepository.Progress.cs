using Zyggy.Core.Envelope;
using Zyggy.Core.Secrets;
using Zyggy.Core.Tenancy;

using Model = Zyggy.Core.Envelope.Envelope;

namespace Zyggy.Core.Bus;

/// <summary>Deliverable 65: the live progress record of a job this node runs.</summary>
public sealed partial class BusRepository
{
    /// <summary>
    /// Deliverable 65 (BR-1, BR-2): signs a progress record of <paramref name="job"/> with <paramref name="fields"/>, from this node to Central,
    /// and adds it to this node's own <c>nodes/&lt;me&gt;/progress/</c> folder; the same commit <c>&lt;tenant&gt; progress &lt;id&gt; &lt;me&gt;→central</c>
    /// removes the job's previous record, so the folder never holds two files of one job.
    /// </summary>
    /// <param name="job">The job the record is about, its <c>in_reply_to</c>.</param>
    /// <param name="fields">The observed facts.</param>
    /// <param name="signWith">The key this node signs with.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The write outcome; <see cref="WriteFailed"/> with stage <c>sign</c> or <c>secret-store</c> when the record could not be signed.</returns>
    internal async Task<WriteOutcome> PublishProgressAsync(EnvelopeId job, ProgressFields fields, KeyId signWith, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(signWith);
        DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(_clock.GetUtcNow().ToUnixTimeSeconds());
        var header = new EnvelopeHeader(_me.Tenant, EnvelopeId.New(now), _me.Machine, MachineName.Central, now, EnvelopePriority.Normal, job);
        Model signed;
        try
        {
            EnvelopeResult result = await _signer.SignAsync(Model.CreateProgress(header, fields), signWith, ct).ConfigureAwait(false);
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
        IReadOnlyList<string> replaced = [.. (await ListFolderAsync(BusPaths.Progress(_me.Tenant, _me.Machine), ct).ConfigureAwait(false))
            .Where(f => RepliesTo(f, job))
            .Select(f => f.RelativePath)];
        foreach (string old in replaced)
        {
            AssertMayWrite(old, BusFolder.Progress);
        }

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
            ct).ConfigureAwait(false);
    }

    // A file of this node's progress/ whose header names the job; read leniently, only this node writes the folder.
    private bool RepliesTo(BusFile file, EnvelopeId job) =>
        BusPaths.TryParse(file.RelativePath, out _)
        && EnvelopeParser.PeekHeader(File.ReadAllBytes(BusPaths.Resolve(_checkoutRoot, file.RelativePath)))?.InReplyTo == job;
}
