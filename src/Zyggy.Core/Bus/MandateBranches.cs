namespace Zyggy.Core.Bus;

/// <summary>
/// The branch rules of a mandate's <c>base</c> (spec 64 Behavior 1), one place for the node (a base the origin lacks) and the grant: which
/// names are protected and never created, which kinds need the branch to exist, and which kinds create it with their push. A kind is the
/// mandate job's <c>job_type</c> (spec 64 Q4); letter case is ignored in every name comparison.
/// </summary>
internal static class MandateBranches
{
    private static readonly string[] Fixed = ["main", "master", "dev"];

    private static readonly string[] NeedingTheBranch = ["prove", "verify", "review", "merge", "release", "deploy"];

    private static readonly string[] Creators = ["build", "correct"];

    /// <summary>
    /// Whether <paramref name="branch"/> is protected: one of <paramref name="defaultBranches"/> (git's name, the node's registry entry; a
    /// <see langword="null"/> or empty entry is skipped), <c>main</c>, <c>master</c>, <c>dev</c>, or a name starting with <c>release/</c>.
    /// </summary>
    public static bool IsProtected(string branch, params string?[] defaultBranches) =>
        Fixed.Concat(defaultBranches.OfType<string>().Where(d => d.Length > 0)).Contains(branch, StringComparer.OrdinalIgnoreCase)
        || branch.StartsWith("release/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a job of <paramref name="kind"/> needs its base on the origin (prove, verify, review, merge, release, deploy).</summary>
    public static bool NeedsTheBranch(string? kind) => kind is not null && NeedingTheBranch.Contains(kind, StringComparer.Ordinal);

    /// <summary>Whether a done run of <paramref name="kind"/> creates a base the origin lacks with its push (build, correct).</summary>
    public static bool CreatesTheBranch(string? kind) => kind is not null && Creators.Contains(kind, StringComparer.Ordinal);
}
