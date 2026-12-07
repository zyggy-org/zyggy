using Zyggy.Core.Git;

namespace Zyggy.Core.Bus;

/// <summary>
/// What the origin of Central's own checkout of a project says about a mandate's branches (spec 59 slice 3, reshaped by spec 64 slice 2):
/// asked only when this machine holds a checkout of the project, with <c>git ls-remote --exit-code origin refs/heads/&lt;branch&gt;</c> in
/// that checkout. A branch the origin answers "not there" (exit 2) becomes a note, never a refusal: the node's first pushing build creates
/// it (spec 64 Behavior 1). Any other git failure (no network, no origin) is "could not tell" and gives no note. Never throws except for
/// the caller's cancellation.
/// </summary>
/// <param name="git">The git client.</param>
/// <param name="localProject">The folder of this machine's checkout of a project, by registry name, or <see langword="null"/>.</param>
internal sealed class OriginBranchCheck(GitClient git, Func<string, CancellationToken, string?> localProject)
{
    /// <summary>The note for a branch the origin lacks (spec 64 Behavior 1, "On Central").</summary>
    /// <param name="branch">The branch.</param>
    /// <param name="project">The project's registry name.</param>
    public static string MissingNote(string branch, string project) =>
        branch + " is not on the origin of " + project + " yet: the first build step that pushes creates it from the default branch";

    /// <summary>Looks at <paramref name="branches"/> on the origin of this machine's checkout of <paramref name="project"/>.</summary>
    /// <param name="project">The project's registry name, as the mandate names it.</param>
    /// <param name="branches">The branches to look for.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The checkout's default branch as git names it and the branches the origin lacks; <see cref="OriginBranches.Unknown"/> without a checkout.</returns>
    public async Task<OriginBranches> InspectAsync(string project, IReadOnlyList<string> branches, CancellationToken ct)
    {
        if (branches.Count == 0 || localProject(project, ct) is not { } folder)
        {
            return OriginBranches.Unknown;
        }

        string? defaultBranch = await git.DefaultBranchAsync(folder, ct).ConfigureAwait(false);
        var missing = new List<string>();
        foreach (string branch in branches)
        {
            // --exit-code: 2 when the origin answered and has no such ref; every other failure is "could not tell".
            GitResult result = await git.RunAsync(folder, ["ls-remote", "--exit-code", "origin", "refs/heads/" + branch], null, ct).ConfigureAwait(false);
            if (result.ExitCode == 2)
            {
                missing.Add(branch);
            }
        }

        return new OriginBranches(defaultBranch, missing);
    }
}

/// <summary>What <see cref="OriginBranchCheck"/> found.</summary>
/// <param name="DefaultBranch">The default branch of Central's checkout as git names it, or <see langword="null"/>.</param>
/// <param name="Missing">The branches the origin answered "not there", in the order asked.</param>
internal sealed record OriginBranches(string? DefaultBranch, IReadOnlyList<string> Missing)
{
    /// <summary>No checkout of the project on this machine: nothing known.</summary>
    public static readonly OriginBranches Unknown = new(null, []);
}
