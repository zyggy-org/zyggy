namespace Zyggy.Core.Registry;

/// <summary>
/// One Claude Code project of a machine's registry file (founding spec §4 "Registry file"). Equality is structural, lists
/// compared element by element.
/// </summary>
/// <param name="Name">The derived routable label (<c>[a-z0-9-]</c>).</param>
/// <param name="Path">The absolute folder path with <c>/</c> separators; <see langword="null"/> under <see cref="DiscoveryDetail.Names"/>.</param>
/// <param name="DefaultBranch">The default branch; <see langword="null"/> when unknown (key omitted).</param>
/// <param name="Agents">The subagents, ordered by name; empty under <see cref="DiscoveryDetail.Names"/>.</param>
/// <param name="Skills">The skills, ordered by name; empty under <see cref="DiscoveryDetail.Names"/>.</param>
/// <param name="Summary">The <c>CLAUDE.md</c> summary line; <see langword="null"/> when absent (key omitted).</param>
public sealed record RegistryProject(
    string Name,
    string? Path,
    string? DefaultBranch,
    IReadOnlyList<RegistryEntry> Agents,
    IReadOnlyList<RegistryEntry> Skills,
    string? Summary)
{
    /// <summary>
    /// Gets the ids of the known walls discovery sees in this project (spec 67 BR-13, the optional key <c>walls</c>), in ordinal order;
    /// written at every detail level, never a rule's text. Empty omits the key, as every file written before spec 67 does.
    /// </summary>
    public IReadOnlyList<string> Walls { get; init; } = [];

    /// <summary>
    /// Gets what the project's jobs call (spec 70 BR-11, the optional key <c>job_needs</c>): per kind (<c>build</c>, <c>prove</c>,
    /// <c>verify</c>, <c>correct</c>) the sample calls of <c>.claude/zyggy-needs.json</c> in the file's order; published only at full
    /// detail. Empty omits the key. Data to warn with at a grant: it adds no tool to anything.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> JobNeeds { get; init; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

    /// <summary>Determines whether both projects are structurally equal.</summary>
    /// <param name="other">The other project.</param>
    /// <returns><see langword="true"/> when every field and every list item is equal.</returns>
    public bool Equals(RegistryProject? other) =>
        other is not null
        && string.Equals(Name, other.Name, StringComparison.Ordinal)
        && string.Equals(Path, other.Path, StringComparison.Ordinal)
        && string.Equals(DefaultBranch, other.DefaultBranch, StringComparison.Ordinal)
        && Agents.SequenceEqual(other.Agents)
        && Skills.SequenceEqual(other.Skills)
        && string.Equals(Summary, other.Summary, StringComparison.Ordinal)
        && Walls.SequenceEqual(other.Walls, StringComparer.Ordinal)
        && NeedsEqual(JobNeeds, other.JobNeeds);

    /// <summary>Returns a structural hash code.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Name, StringComparer.Ordinal);
        hash.Add(Path, StringComparer.Ordinal);
        hash.Add(DefaultBranch, StringComparer.Ordinal);
        foreach (RegistryEntry agent in Agents)
        {
            hash.Add(agent);
        }

        foreach (RegistryEntry skill in Skills)
        {
            hash.Add(skill);
        }

        hash.Add(Summary, StringComparer.Ordinal);
        foreach (string wall in Walls)
        {
            hash.Add(wall, StringComparer.Ordinal);
        }

        foreach (string kind in JobNeeds.Keys.Order(StringComparer.Ordinal))
        {
            hash.Add(kind, StringComparer.Ordinal);
            foreach (string call in JobNeeds[kind])
            {
                hash.Add(call, StringComparer.Ordinal);
            }
        }

        return hash.ToHashCode();
    }

    private static bool NeedsEqual(IReadOnlyDictionary<string, IReadOnlyList<string>> a, IReadOnlyDictionary<string, IReadOnlyList<string>> b) =>
        a.Count == b.Count
        && a.All(pair => b.TryGetValue(pair.Key, out IReadOnlyList<string>? calls) && pair.Value.SequenceEqual(calls, StringComparer.Ordinal));
}
