using System.Text.RegularExpressions;

namespace Zyggy.Core.Envelope;

/// <summary>
/// The shape rules of the job fields <c>branch</c> and <c>description</c> (spec 53, founding spec §4 "Job-specific fields"). The single
/// source of these rules: the parser applies them, and through it the envelope factory and the submitter's read-back.
/// </summary>
internal static partial class JobBranchRules
{
    /// <summary>The <c>branch</c> length cap.</summary>
    internal const int MaxBranchLength = 100;

    /// <summary>The <c>description</c> length cap, in characters (Unicode scalar values).</summary>
    internal const int MaxDescriptionLength = 200;

    /// <summary>The rule text a refused <c>branch</c> is reported with (never the value).</summary>
    internal const string BranchRule =
        "must be a branch name of 1–100 characters of A–Z a–z 0–9 . _ / -, without an empty segment, a segment starting with . or - or ending in .lock, "
        + "'..', a trailing / or ., and not HEAD, zyggy/… or refs/…";

    /// <summary>The rule text a refused <c>description</c> is reported with (never the value).</summary>
    internal const string DescriptionRule = "must be one line of 1–200 characters without control characters";

    /// <summary>Whether <paramref name="branch"/> has the §4 shape of a job <c>branch</c>.</summary>
    /// <param name="branch">The field text.</param>
    /// <returns><see langword="true"/> when the name is acceptable.</returns>
    internal static bool IsValidBranch(string branch) =>
        BranchCharacters().IsMatch(branch)
        && !branch.Contains("..", StringComparison.Ordinal)
        && !branch.EndsWith('.')
        && !string.Equals(branch, "HEAD", StringComparison.Ordinal)
        && !branch.StartsWith("zyggy/", StringComparison.OrdinalIgnoreCase)
        && !branch.StartsWith("refs/", StringComparison.OrdinalIgnoreCase)
        && branch.Split('/').All(IsValidSegment);

    /// <summary>Whether <paramref name="description"/> has the §4 shape of a job <c>description</c>.</summary>
    /// <param name="description">The field text.</param>
    /// <returns><see langword="true"/> when the text is acceptable.</returns>
    internal static bool IsValidDescription(string description) =>
        !string.IsNullOrWhiteSpace(description)
        && !description.Any(char.IsControl)
        && description.EnumerateRunes().Count() <= MaxDescriptionLength;

    /// <summary>The longest title a job's branch carries (spec 67 BR-9).</summary>
    internal const int MaxTitleLength = 40;

    /// <summary>The prefix of every branch a node names for a job.</summary>
    internal const string JobPrefix = "zyggy/";

    /// <summary>
    /// The branch a worktree job without <c>branch</c> runs on (spec 67 BR-9): <c>zyggy/&lt;title&gt;-&lt;id&gt;</c>, the title lowercased
    /// (invariant), every run of characters outside <c>a-z0-9</c> one <c>-</c>, cut to 40 characters, <c>-</c> trimmed before and after
    /// the cut; a title empty after this (or none) gives <c>zyggy/&lt;id&gt;</c>.
    /// </summary>
    internal static string JobBranch(string jobId, string? title)
    {
        string slug = NotSlug().Replace((title ?? string.Empty).ToLowerInvariant(), "-").Trim('-');
        slug = slug[..Math.Min(slug.Length, MaxTitleLength)].Trim('-');
        return slug.Length == 0 ? JobPrefix + jobId : JobPrefix + slug + "-" + jobId;
    }

    /// <summary>The title of a job's branch (spec 67 BR-9): its description, else the mandate step's label, else none.</summary>
    internal static string? TitleOf(string? description, string? step) =>
        !string.IsNullOrEmpty(description) ? description : string.IsNullOrEmpty(step) ? null : step;

    /// <summary>Whether <paramref name="name"/> is a branch of job <paramref name="jobId"/>: <c>zyggy/&lt;id&gt;</c> or <c>zyggy/&lt;title&gt;-&lt;id&gt;</c> (spec 67 BR-9).</summary>
    internal static bool IsBranchOf(string name, string jobId)
    {
        if (!name.StartsWith(JobPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string rest = name[JobPrefix.Length..];
        if (string.Equals(rest, jobId, StringComparison.Ordinal))
        {
            return true;
        }

        string suffix = "-" + jobId;
        return rest.Length > suffix.Length
            && rest.EndsWith(suffix, StringComparison.Ordinal)
            && rest[0] != '-'
            && !rest.Contains('/', StringComparison.Ordinal);
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlug();

    // An empty segment also covers a leading, trailing or doubled '/'.
    private static bool IsValidSegment(string segment) =>
        segment.Length > 0
        && segment[0] is not '.' and not '-'
        && !segment.EndsWith(".lock", StringComparison.Ordinal);

    [GeneratedRegex(@"^[A-Za-z0-9._/-]{1,100}\z")]
    private static partial Regex BranchCharacters();
}
