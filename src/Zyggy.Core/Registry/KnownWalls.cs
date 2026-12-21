using System.Reflection;
using System.Text;

using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Registry;

/// <summary>
/// One known wall (spec 67 BR-13): something that stops a job in a way no retry fixes, with how it shows and its fix.
/// </summary>
/// <param name="Id">The wall's id, a label (<c>ask-rule</c>).</param>
/// <param name="Shows">How the wall shows, in plain words.</param>
/// <param name="Fix">What removes it.</param>
public sealed record KnownWall(string Id, string Shows, string Fix)
{
    /// <summary>The note <c>zyggy submit</c> prints for a wall of the target project.</summary>
    /// <param name="project">The target project's name.</param>
    /// <returns>The one-line note.</returns>
    public string Note(string project) => $"zyggy: wall {Id} on {project}: {Shows}. Fix: {Fix}";
}

/// <summary>
/// The list of known walls that ships with the product (spec 67 BR-13), read from the embedded <c>known-walls.md</c>, so nothing on a
/// machine or the bus can change it. Discovery detects <see cref="AskRule"/> and <see cref="NoOrigin"/>; the rest are listed only.
/// </summary>
public static class KnownWalls
{
    /// <summary>The id of the wall "the project's own settings hold a <c>permissions.ask</c> rule".</summary>
    public const string AskRule = "ask-rule";

    /// <summary>The id of the wall "the project has no <c>origin</c> remote".</summary>
    public const string NoOrigin = "no-origin";

    /// <summary>Gets every known wall, in the order the list gives them; read from the embedded list at each call (a few lines).</summary>
    public static IReadOnlyList<KnownWall> All => Load(ResourceName);

    private const string ResourceName = "Zyggy.Core.Registry.known-walls.md";

    /// <summary>Finds a wall by id.</summary>
    /// <param name="id">The id, as a registry file publishes it.</param>
    /// <returns>The wall, or <see langword="null"/> for an id this version does not know.</returns>
    public static KnownWall? Find(string id) => All.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.Ordinal));

    /// <summary>Reads the list from the embedded resource <paramref name="resource"/>; a missing one is a build defect.</summary>
    internal static List<KnownWall> Load(string resource)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The embedded resource {resource} is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var walls = new List<KnownWall>();
        foreach (string line in reader.ReadToEnd().Split('\n'))
        {
            string[] parts = line.TrimEnd('\r').Split(" | ");
            if (parts.Length == 3 && Label.IsValid(parts[0]))
            {
                walls.Add(new KnownWall(parts[0], parts[1], parts[2]));
            }
        }

        return walls;
    }
}
