namespace Zyggy.Core.Bus;

/// <summary>
/// The fixed tool list of a mandate job of kind <c>review</c> (spec 64 Behavior 3, Q2, Q6a): the one accepted exception to "the mandate
/// is the ceiling". A constant in code, the same on Central and the node, read from nothing else: never from the mandate, a report, a
/// step label, a job body or any other text on the bus. No shell, no edit and no network tool.
/// </summary>
internal static class ReviewCeiling
{
    /// <summary>Gets the review ceiling: <c>Read, Grep, Glob, Agent, Skill, Write(artifacts/**)</c>, in that order.</summary>
    public static IReadOnlyList<string> Tools { get; } = ["Read", "Grep", "Glob", "Agent", "Skill", "Write(artifacts/**)"];

    /// <summary>Whether <paramref name="tools"/> is exactly the review ceiling, in any order: each entry once, none missing, none added.</summary>
    /// <param name="tools">A job's tools.</param>
    /// <returns><see langword="true"/> when the list equals the ceiling as a set of distinct entries, compared as text.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="tools"/> is null.</exception>
    public static bool Matches(IReadOnlyList<string> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);
        return tools.Count == Tools.Count && Tools.All(t => tools.Contains(t, StringComparer.Ordinal));
    }

    /// <summary>Whether a mandate job's <c>job_type</c> names the kind <c>review</c> (spec 64 Q4: Central's signed <c>job_type</c> is the kind).</summary>
    /// <param name="jobType">The job's <c>job_type</c>, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> only for exactly <c>review</c>.</returns>
    public static bool IsReview(string? jobType) =>
        string.Equals(jobType, Envelope.EnvelopeWire.ToWire(Envelope.MandateJobKind.Review), StringComparison.Ordinal);
}
