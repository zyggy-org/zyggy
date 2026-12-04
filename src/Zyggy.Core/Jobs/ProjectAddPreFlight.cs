using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Runs;

namespace Zyggy.Core.Jobs;

/// <summary>
/// The pre-flight of a <c>project_add</c> job (spec 62 §8), which inverts §6 step 1: the job's <c>clone_url</c> starts with a prefix of
/// this node's own <c>projects.cloneFrom</c> (Q3: an envelope cannot widen it), its <c>dev_root</c> is one of this node's <c>devRoots</c>
/// (the first entry when absent), its <c>project</c> name resolves to no folder (one folder or two), and nothing exists at
/// <c>&lt;root&gt;/&lt;project&gt;</c>. Read-only: no process runs and nothing is created; <see cref="PreFlightResult.Ok.ProjectPath"/> is the
/// folder the clone will create.
/// </summary>
internal static class ProjectAddPreFlight
{
    /// <summary>The check word of a URL this node may not clone from (<c>schema_unsupported</c>).</summary>
    public const string CloneUrlCheck = "clone_url";

    /// <summary>The check word of a name that resolves or a target that exists (<c>schema_unsupported</c>).</summary>
    public const string ExistsCheck = "exists";

    /// <summary>The check word of a root that is not one of this node's <c>devRoots</c> (<c>unknown_project</c>), as §6 step 1 words it.</summary>
    public const string OutsideDevRootsCheck = "outside devRoots";

    public static PreFlightResult Check(JobFields job, RegistrySnapshot registry, IReadOnlyList<string> devRoots, IReadOnlyList<string> cloneFrom)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(devRoots);
        ArgumentNullException.ThrowIfNull(cloneFrom);

        if (job.CloneUrl is not { } url || !cloneFrom.Any(prefix => url.StartsWith(prefix, StringComparison.Ordinal)))
        {
            return new PreFlightResult.Rejected(RunFailureReason.SchemaUnsupported, CloneUrlCheck);
        }

        string? root = job.DevRoot is { } named
            ? devRoots.FirstOrDefault(r => Path.IsPathFullyQualified(r) && Path.IsPathFullyQualified(named) && SamePath(r, named))
            : devRoots.FirstOrDefault(Path.IsPathFullyQualified);
        if (root is null)
        {
            return new PreFlightResult.Rejected(RunFailureReason.UnknownProject, OutsideDevRootsCheck);
        }

        if (registry.TryResolve(job.Project, out _) || registry.IsAmbiguous(job.Project))
        {
            return new PreFlightResult.Rejected(RunFailureReason.SchemaUnsupported, ExistsCheck);
        }

        string target = Path.Join(Normalise(root), job.Project);
        return Directory.Exists(target) || File.Exists(target)
            ? new PreFlightResult.Rejected(RunFailureReason.SchemaUnsupported, ExistsCheck)
            : new PreFlightResult.Ok(target, null);
    }

    private static string Normalise(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool SamePath(string left, string right) =>
        string.Equals(Normalise(left), Normalise(right), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
