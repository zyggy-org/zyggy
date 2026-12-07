using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Zyggy.Core.Envelope;
using Zyggy.Core.Registry;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Supervision;

/// <summary>What a memory run may read (deliverable 48): its folders, or the line of the refusal and no folder.</summary>
/// <param name="Folders">The absolute folders of the reach; empty when refused.</param>
/// <param name="Refusal">The refusal line of Behavior §1; <see langword="null"/> when the run may start.</param>
internal sealed record MemoryReach(IReadOnlyList<string> Folders, string? Refusal);

/// <summary>
/// A memory question's run (deliverable 48, "Answering"): the reach chosen from Central's own keys, the asker's registry file and its
/// verified <c>from</c> — never from anything the question says —, the fixed tool list on the question's id, and the fixed prompt.
/// </summary>
internal static partial class MemoryRequest
{
    /// <summary>The refusal of a machine with no registry file in the tenant.</summary>
    public const string UnknownMachine = "unknown machine";

    /// <summary>The refusal of a machine whose registry shape and Central's <c>supervision.workMachines</c> disagree (Behavior §0).</summary>
    public const string SignalsDisagree = "work machine signals disagree";

    /// <summary>The refusal of a work machine whose outbound folders are not all existing folders at or below <c>business/</c>.</summary>
    public const string OutsideBusiness = "outbound folders lie outside business";

    /// <summary>The refusal of a reach that holds a link to a place outside it (the guard does not follow links).</summary>
    public const string LinkOutside = "reach holds a link outside it";

    private const string ResourceName = "Zyggy.Core.Supervision.Prompts.memory-answer.md";

    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The reach of a question from <paramref name="asker"/>: Behavior §1 "Reach", in its order.</summary>
    /// <param name="asker">The question's verified <c>from</c>.</param>
    /// <param name="registry">The asker's registry file; <see langword="null"/> when the tenant has none for it.</param>
    /// <param name="workMachines">Central's <c>supervision.workMachines</c>.</param>
    /// <param name="outboundPaths">Central's <c>supervision.outboundPaths</c>: a work machine's reach.</param>
    /// <param name="recallReach">Central's <c>recall.reach</c>, relative to the principal: every other machine's reach.</param>
    /// <param name="principalDirectory">The principal's memory directory, <c>&lt;tenant&gt;/&lt;user&gt;/</c>.</param>
    public static MemoryReach Reach(
        MachineName asker,
        RegistryDocument? registry,
        IReadOnlyList<MachineName> workMachines,
        IReadOnlyList<string> outboundPaths,
        IReadOnlyList<string> recallReach,
        string principalDirectory)
    {
        if (registry is null)
        {
            return Refused(UnknownMachine);
        }

        bool work = workMachines.Contains(asker);
        if (WorkSignalsDisagree(registry, work))
        {
            return Refused(SignalsDisagree);
        }

        string principal = Full(principalDirectory);
        List<string> folders = [];
        if (work)
        {
            string business = ResolveLinks(Path.Join(principal, "business"));
            foreach (string outbound in outboundPaths)
            {
                if (!Path.IsPathFullyQualified(outbound) || !Directory.Exists(Full(outbound)) || !IsAtOrUnder(ResolveLinks(Full(outbound)), business))
                {
                    return Refused(OutsideBusiness);
                }

                folders.Add(Full(outbound));
            }
        }
        else
        {
            string resolvedPrincipal = ResolveLinks(principal);
            foreach (string entry in recallReach)
            {
                string folder = Full(Path.Join(principal, entry));
                if (!IsAtOrUnder(folder, principal) || !IsAtOrUnder(ResolveLinks(folder), resolvedPrincipal))
                {
                    return Refused(LinkOutside);
                }

                folders.Add(folder);
            }
        }

        List<string> resolved = [.. folders.Where(Directory.Exists).Select(ResolveLinks)];
        return folders.Where(Directory.Exists).Any(folder => HoldsLinkOutside(new DirectoryInfo(folder), resolved))
            ? Refused(LinkOutside)
            : new MemoryReach(folders, null);
    }

    /// <summary>
    /// Behavior §0, the one rule for both directions (a memory question and <c>zyggy problem submit</c>): a registry file with at least one
    /// project whose shape and Central's <c>supervision.workMachines</c> disagree — names only outside the list, or a path inside it.
    /// </summary>
    /// <param name="registry">The machine's registry file.</param>
    /// <param name="work">Whether the machine is in <c>supervision.workMachines</c>.</param>
    public static bool WorkSignalsDisagree(RegistryDocument registry, bool work) =>
        registry.Projects.Count > 0 && (work ? registry.Projects.Any(p => p.Path is not null) : registry.Projects.All(p => p.Path is null));

    /// <summary>Why <c>recall.reach</c> refuses the node start (AC-7): an entry that leaves the principal once links are resolved; else <see langword="null"/>.</summary>
    /// <param name="recallReach">The entries, already checked by the reader.</param>
    /// <param name="principalDirectory">The principal's memory directory.</param>
    public static string? ReachStartError(IReadOnlyList<string> recallReach, string principalDirectory)
    {
        ArgumentNullException.ThrowIfNull(recallReach);
        string principal = ResolveLinks(Full(principalDirectory));
        string? outside = recallReach.FirstOrDefault(entry => !IsAtOrUnder(ResolveLinks(Full(Path.Join(principalDirectory, entry))), principal));
        return outside is null ? null : "recall.reach: " + outside + " lies outside the principal once links are resolved";
    }

    /// <summary>The run's fixed tools (AC-3): the read tools and <c>zyggy decide</c> on its own question only.</summary>
    /// <param name="question">The question the run answers.</param>
    public static IReadOnlyList<string> Tools(EnvelopeId question) =>
        ["Read", "Grep", "Glob", "Bash(zyggy decide --reply-to " + question.Value + " *)"];

    /// <summary>The body of the node-written <c>refuse</c> after two runs without a decision.</summary>
    /// <param name="blocked">The calls the guard refused in the last run.</param>
    public static string NotAnswered(int blocked) =>
        string.Create(CultureInfo.InvariantCulture, $"memory request not answered ({blocked} blocked calls)");

    /// <summary>The prompt of the run on <paramref name="supervisorEvent"/>, whose question sits at <paramref name="questionFile"/>.</summary>
    /// <param name="supervisorEvent">The memory question: id and machine, validated names only.</param>
    /// <param name="questionFile">The question's path in the node's own bus checkout.</param>
    public static string Prompt(SupervisorEvent supervisorEvent, string questionFile)
    {
        ArgumentNullException.ThrowIfNull(supervisorEvent);
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["event"] = supervisorEvent.Id.Value,
            ["machine"] = supervisorEvent.Machine.Value,
            ["file"] = questionFile,
        };

        // One pass: a value is never searched for a placeholder again.
        return Placeholder().Replace(Template(), m => values[m.Groups[1].Value]);
    }

    private static string Template()
    {
        using Stream stream = typeof(MemoryRequest).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The embedded resource " + ResourceName + " is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static MemoryReach Refused(string line) => new([], line);

    // A link (symbolic link or junction) anywhere below the folder whose target lies outside every folder of the reach; links are not entered.
    private static bool HoldsLinkOutside(DirectoryInfo folder, IReadOnlyList<string> reach)
    {
        foreach (FileSystemInfo entry in folder.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true }))
        {
            if (entry.LinkTarget is not null)
            {
                string? target = entry.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
                if (target is null || !reach.Any(root => IsAtOrUnder(ResolveLinks(target), root)))
                {
                    return true;
                }
            }
            else if (entry is DirectoryInfo child && HoldsLinkOutside(child, reach))
            {
                return true;
            }
        }

        return false;
    }

    private static string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // By whole segments: business-x is not under business.
    private static bool IsAtOrUnder(string path, string folder) =>
        path.Equals(folder, PathComparison) || path.StartsWith(folder + Path.DirectorySeparatorChar, PathComparison);

    /// <summary>The path with every link along it resolved to its final target, segment by segment.</summary>
    private static string ResolveLinks(string path)
    {
        string full = Path.GetFullPath(path);
        string root = Path.GetPathRoot(full) ?? string.Empty;
        string current = root;
        foreach (string part in full[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Join(current, part);
            var info = new DirectoryInfo(current);
            if (info.LinkTarget is not null && info.ResolveLinkTarget(returnFinalTarget: true) is { } target)
            {
                current = Path.GetFullPath(target.FullName);
            }
        }

        return Path.TrimEndingDirectorySeparator(current);
    }

    [GeneratedRegex(@"\{\{(event|machine|file)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
