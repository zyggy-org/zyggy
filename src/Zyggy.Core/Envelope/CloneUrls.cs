namespace Zyggy.Core.Envelope;

/// <summary>
/// The shape of a <c>project_add</c> job's <c>clone_url</c> (spec 62 §8), the same at the sender and the parser: 1–500 characters, no
/// space or control character, never starting with <c>-</c> (git would read it as an option), and no <c>..</c> segment between
/// <c>/</c>, <c>\</c> or <c>:</c>, so a prefix in <c>projects.cloneFrom</c> cannot be walked out of. Whether a node may clone from it is
/// that node's own check.
/// </summary>
internal static class CloneUrls
{
    /// <summary>The longest <c>clone_url</c>.</summary>
    public const int MaxLength = 500;

    /// <summary>The rule, as a refusal states it.</summary>
    public const string Rule = "must be 1 to 500 characters without spaces or control characters, not start with -, and have no .. segment";

    private static readonly char[] Separators = ['/', '\\', ':'];

    /// <summary>Whether <paramref name="url"/> has the shape of a <c>clone_url</c>.</summary>
    /// <param name="url">The value.</param>
    /// <returns><see langword="true"/> when every rule holds.</returns>
    public static bool IsValid(string? url) =>
        url is { Length: > 0 and <= MaxLength }
        && url[0] != '-'
        && !url.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
        && !url.Split(Separators).Contains("..", StringComparer.Ordinal);
}
