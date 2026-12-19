using System.Globalization;

using Microsoft.Extensions.Logging;

using Zyggy.Core.Envelope;
using Zyggy.Core.Git;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Jobs;

/// <summary>A leftover worktree folder the clean-up kept (spec 61 §5): the job id, the folder, and why.</summary>
/// <param name="Id">The job id the folder is named after.</param>
/// <param name="Path">The folder.</param>
/// <param name="Why">Why it was kept (the failed step and git's first error line, or <c>project not found</c>).</param>
internal sealed record KeptWorktree(string Id, string Path, string Why);

/// <summary>
/// Spec 61 §5 "Leftovers of finished jobs": at start-up and after each run, every folder under <c>&lt;nodeDir&gt;/worktrees/&lt;tenant&gt;/</c>
/// whose id has no claim and no live run is cleaned, never lost — uncommitted work is committed on its own <c>zyggy/&lt;id&gt;</c>, commits
/// the origin lacks are pushed to <c>origin/zyggy/&lt;id&gt;</c> (never forced, never another branch), and only then are the folder and the
/// local branch removed. A folder that cannot be committed, pushed or removed is kept whole, one Warning per folder per process, and
/// listed in <c>&lt;nodeDir&gt;/work/&lt;tenant&gt;/kept-worktrees.txt</c> for <c>zyggy status</c>. Never throws for a git or file failure.
/// </summary>
internal sealed partial class LeftoverWorktrees(GitClient git, string nodeDir, TenantId tenant, GitIdentity identity, ILogger<LeftoverWorktrees> log)
{
    // One clean-up at a time: a run that ends while another clean-up is under way leaves it to that one (and to the next run's).
    private int _cleaning;

    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);

    /// <summary>The folder the worktrees of <paramref name="tenant"/> live in.</summary>
    public static string RootFor(string nodeDir, TenantId tenant) => Path.Join(nodeDir, "worktrees", tenant.Value);

    /// <summary>The list of kept folders <c>zyggy status</c> reads.</summary>
    public static string KeptFileFor(string nodeDir, TenantId tenant) => Path.Join(nodeDir, "work", tenant.Value, "kept-worktrees.txt");

    /// <summary>Cleans every leftover folder whose id <paramref name="busy"/> does not name; returns (and records) the folders kept.</summary>
    public async Task<IReadOnlyList<KeptWorktree>> CleanAsync(Func<string, bool> busy, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(busy);
        if (Interlocked.Exchange(ref _cleaning, 1) == 1)
        {
            return ReadKept(nodeDir, tenant);
        }

        try
        {
            var previous = ReadKept(nodeDir, tenant);
            var kept = new List<KeptWorktree>();
            foreach (string folder in Folders())
            {
                string id = Path.GetFileName(folder);
                if (!EnvelopeId.TryParse(id, out _))
                {
                    continue;
                }

                if (busy(id))
                {
                    // A busy id's folder is left alone; a listing Prepare recorded for it (spec 61 §5) stays.
                    kept.AddRange(previous.Where(k => k.Id == id));
                    continue;
                }

                // Spec 64 AC-19: a review run's leftover is discarded, never committed or pushed.
                bool review = IsReview(nodeDir, tenant, id);
                if (await (review ? DiscardReviewAsync(folder, id, ct) : CleanOneAsync(folder, id, ct)).ConfigureAwait(false) is { } why)
                {
                    kept.Add(new KeptWorktree(id, folder, why));
                    if (_warned.Add(id))
                    {
                        LogKept(id, folder, why);
                    }
                }
                else if (review)
                {
                    LogReviewDiscarded(id);
                }
                else
                {
                    LogCleaned(id);
                }
            }

            WriteKept(nodeDir, tenant, kept);
            return kept;
        }
        finally
        {
            Volatile.Write(ref _cleaning, 0);
        }
    }

    /// <summary>The kept folders as the last clean-up recorded them; empty when none (or unreadable).</summary>
    public static IReadOnlyList<KeptWorktree> ReadKept(string nodeDir, TenantId tenant)
    {
        try
        {
            string file = KeptFileFor(nodeDir, tenant);
            return File.Exists(file)
                ? [.. File.ReadAllLines(file).Select(l => l.Split('\t', 3)).Where(p => p.Length == 3).Select(p => new KeptWorktree(p[0], p[1], p[2]))]
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Adds (or replaces, by id) one kept folder in the list <c>zyggy status</c> reads: the leftover a job's Prepare kept (spec 61 §5).</summary>
    public static void RecordKept(string nodeDir, TenantId tenant, KeptWorktree kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        WriteKept(nodeDir, tenant, [.. ReadKept(nodeDir, tenant).Where(k => k.Id != kept.Id), kept]);
    }

    /// <summary>Records <paramref name="kept"/> (removes the list when empty); a list that cannot be written is left as it was.</summary>
    public static void WriteKept(string nodeDir, TenantId tenant, IReadOnlyList<KeptWorktree> kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        string file = KeptFileFor(nodeDir, tenant);
        try
        {
            if (kept.Count == 0)
            {
                File.Delete(file);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string temp = file + ".tmp";
            File.WriteAllText(temp, string.Concat(kept.Select(k => k.Id + "\t" + k.Path + "\t" + OneLine(k.Why) + "\n")));
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // status shows the previous list; the next clean-up writes it again
        }
    }

    /// <summary>
    /// The mark that job <paramref name="id"/> is a review run (spec 64 AC-19), kept in the node's own work folder, outside the worktree, from
    /// before the worktree is made until it is gone: a leftover with this mark is discarded, never committed or pushed.
    /// </summary>
    public static string ReviewMarkFor(string nodeDir, TenantId tenant, string id) => Path.Join(nodeDir, "work", tenant.Value, "review-runs", id);

    /// <summary>Marks job <paramref name="id"/> as a review run (spec 64 AC-19); a mark that cannot be written throws, so the run never starts unmarked.</summary>
    public static void MarkReview(string nodeDir, TenantId tenant, string id)
    {
        string mark = ReviewMarkFor(nodeDir, tenant, id);
        Directory.CreateDirectory(Path.GetDirectoryName(mark)!);
        File.WriteAllText(mark, string.Empty);
    }

    /// <summary>Whether job <paramref name="id"/> carries the review mark.</summary>
    public static bool IsReview(string nodeDir, TenantId tenant, string id) => File.Exists(ReviewMarkFor(nodeDir, tenant, id));

    /// <summary>Removes the review mark of job <paramref name="id"/> once its worktree is gone; a mark that cannot be removed stays for the next clean-up.</summary>
    public static void ClearReview(string nodeDir, TenantId tenant, string id)
    {
        try
        {
            File.Delete(ReviewMarkFor(nodeDir, tenant, id));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // the mark only makes a later clean-up discard rather than commit; it never keeps a folder
        }
    }

    // Spec 64 AC-19: a review run's leftover (the node stopped mid-run, the runner threw, its own forced remove failed) is removed with its
    // local branch and nothing else: no commit, no push. Only the job's own worktree of its project is touched; otherwise it is kept.
    private async Task<string?> DiscardReviewAsync(string folder, string id, CancellationToken ct)
    {
        if (ProjectOf(folder) is not { } project)
        {
            return File.Exists(Path.Join(folder, ".git")) ? "project not found" : "not a git worktree";
        }

        var (worktrees, ambiguous) = await RunForAsync(project, id, recovery: null, ct).ConfigureAwait(false);
        if (ambiguous is not null)
        {
            return ambiguous;
        }

        if (await worktrees.NotOursAsync(project, folder, id, ct).ConfigureAwait(false) is { } notOurs)
        {
            return notOurs;
        }

        if (await worktrees.DiscardAsync(project, folder, id, ct).ConfigureAwait(false) is { } failed)
        {
            return "remove: " + failed + " (review run: never committed or pushed)";
        }

        ClearReview(nodeDir, tenant, id);
        return null;
    }

    // Spec 67 BR-9: only the id is known here, so the job's branch is the one local branch zyggy/<id> or zyggy/<title>-<id>; with two
    // nothing is committed, pushed or deleted and the folder is listed with both names. With none, zyggy/<id> is assumed and the
    // checkout check keeps the folder.
    private async Task<(WorktreeRun Run, string? Ambiguous)> RunForAsync(string project, string id, GitIdentity? recovery, CancellationToken ct)
    {
        var found = await new WorktreeRun(git).BranchesOfAsync(project, id, "refs/heads/", ct).ConfigureAwait(false);
        var run = new WorktreeRun(git) { Recovery = recovery, KnownBranch = found.Count == 1 ? found[0] : null };
        return (run, found.Count > 1 ? "branch: " + WorktreeRun.Ambiguous(id, found) : null);
    }

    private static string OneLine(string text) => text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    private List<string> Folders()
    {
        try
        {
            string root = RootFor(nodeDir, tenant);
            return Directory.Exists(root) ? [.. Directory.GetDirectories(root).Order(StringComparer.Ordinal)] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // null = cleaned (folder and branch gone, work on the origin); otherwise why the folder was kept.
    private async Task<string?> CleanOneAsync(string folder, string id, CancellationToken ct)
    {
        if (ProjectOf(folder) is not { } project)
        {
            return File.Exists(Path.Join(folder, ".git")) ? "project not found" : "not a git worktree";
        }

        var (worktrees, ambiguous) = await RunForAsync(project, id, identity, ct).ConfigureAwait(false);
        if (ambiguous is not null)
        {
            return ambiguous;
        }

        // Only the job's own branch in a worktree of its project is ever committed, pushed or deleted here.
        if (await worktrees.NotOursAsync(project, folder, id, ct).ConfigureAwait(false) is { } notOurs)
        {
            return notOurs;
        }

        string branch = worktrees.BranchOf(id);

        // Spec 62 §1.4: status, add and commit are tried once more after 5 s, as at Finish; when they still fail the folder is kept and
        // what the branch already has committed goes to origin/zyggy/<id> (never forced), so the model's commits are safe.
        if (await worktrees.CommitLeftoverAsync(folder, id, retryOnce: true, ct).ConfigureAwait(false) is { } notCommitted)
        {
            return notCommitted + await PushCommittedAsync(worktrees, project, branch, ct).ConfigureAwait(false);
        }

        var ahead = await UnpushedAsync(worktrees, project, branch, ct).ConfigureAwait(false);
        if (!ahead.Succeeded || !int.TryParse(ahead.Stdout.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int unpushed))
        {
            return "rev-list: " + (WorktreeRun.ErrorLine(ahead.Stderr) ?? "git rev-list failed");
        }

        if (unpushed > 0)
        {
            if (await git.ConfigGetAsync(project, "remote.origin.url", ct).ConfigureAwait(false) is null)
            {
                return "push: no origin";
            }

            var pushed = await git.PushBranchAsync(project, branch, ct).ConfigureAwait(false);
            if (!pushed.Succeeded)
            {
                return "push: " + (WorktreeRun.ErrorLine(pushed.Stderr) ?? "git push failed");
            }
        }

        var removed = await git.WorktreeRemoveAsync(project, folder, ct).ConfigureAwait(false);
        if (!removed.Succeeded)
        {
            return "remove: " + (WorktreeRun.ErrorLine(removed.Stderr) ?? "git worktree remove failed");
        }

        // Every commit of the branch is on the origin now (or was already): deleting the local branch loses nothing.
        await git.DeleteBranchAsync(project, branch, ct).ConfigureAwait(false);
        return null;
    }

    // How many commits of the branch the origin lacks; read once more after 5 s when git fails (spec 62 §1.4).
    private Task<GitResult> UnpushedAsync(WorktreeRun worktrees, string project, string branch, CancellationToken ct) =>
        worktrees.TwiceAsync(() => git.RunAsync(project, ["rev-list", "--count", "refs/heads/" + branch, "--not", "--remotes=origin"], null, ct), ct);

    // Spec 62 §1.3/§1.4: the leftover could not be committed; the commits the branch has and the origin lacks are pushed (never forced).
    // Returns the text added to why the folder was kept: empty when there is nothing to push (or it cannot be read).
    private async Task<string> PushCommittedAsync(WorktreeRun worktrees, string project, string branch, CancellationToken ct)
    {
        var ahead = await UnpushedAsync(worktrees, project, branch, ct).ConfigureAwait(false);
        if (!ahead.Succeeded || !int.TryParse(ahead.Stdout.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int unpushed) || unpushed == 0)
        {
            return string.Empty;
        }

        var tip = await git.RunAsync(project, ["rev-parse", "refs/heads/" + branch], null, ct).ConfigureAwait(false);
        if (!tip.Succeeded || tip.Stdout.Trim() is not { Length: > 0 } sha)
        {
            return string.Empty;
        }

        if (await git.ConfigGetAsync(project, "remote.origin.url", ct).ConfigureAwait(false) is null)
        {
            return "; branch " + branch + " kept locally, not pushed: push (no origin)";
        }

        var pushed = await git.PushBranchAsync(project, branch, ct).ConfigureAwait(false);
        return pushed.Succeeded
            ? "; branch " + branch + " pushed at " + sha + " (without the uncommitted changes)"
            : "; branch " + branch + " kept locally, not pushed: push (" + (WorktreeRun.ErrorLine(pushed.Stderr) ?? WorktreeRun.ErrorLine(pushed.Stdout) ?? "git push failed") + ")";
    }

    // The project a worktree belongs to, from its .git file (gitdir: <project>/.git/worktrees/<name>); null when that project is gone.
    private static string? ProjectOf(string folder)
    {
        try
        {
            string link = Path.Join(folder, ".git");
            if (!File.Exists(link))
            {
                return null;
            }

            string text = File.ReadAllText(link).Trim();
            if (!text.StartsWith("gitdir:", StringComparison.Ordinal))
            {
                return null;
            }

            string gitDir = Path.GetFullPath(text["gitdir:".Length..].Trim(), folder);
            string? common = Path.GetDirectoryName(Path.GetDirectoryName(gitDir));
            string? project = common is null ? null : Path.GetDirectoryName(common);
            return Directory.Exists(gitDir) && project is not null && Directory.Exists(project) ? project : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "leftover worktree of job {Id} kept at {Path}: {Why}")]
    private partial void LogKept(string id, string path, string why);

    [LoggerMessage(Level = LogLevel.Information, Message = "leftover worktree of job {Id} removed; its work is on the origin")]
    private partial void LogCleaned(string id);

    [LoggerMessage(Level = LogLevel.Information, Message = "leftover worktree of review job {Id} removed without a commit or a push")]
    private partial void LogReviewDiscarded(string id);
}
