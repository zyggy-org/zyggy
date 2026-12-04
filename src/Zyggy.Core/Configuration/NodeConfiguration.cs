using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Configuration;

/// <summary>
/// The typed <c>node.json</c> a machine runs with (founding spec §10, the minimum of deliverable 04): who the node is, which
/// bus it reads, how often it polls, where its secrets live. There is no default tenant; the file names it or the node refuses
/// to start. Deliverable 06 adds <c>claude</c>, <c>devRoots</c> and <c>nodeDir</c>; the Node service's other keys (role, user, work
/// hours …) are ignored by the reader.
/// </summary>
/// <param name="Tenant">The <c>tenant</c> — required.</param>
/// <param name="Machine">The <c>machine</c> — required.</param>
/// <param name="SignWith">The <c>signWith</c> key id (its tenant equals <paramref name="Tenant"/>); required by the verbs that sign, not by <c>reach</c>.</param>
/// <param name="Bus">The <c>bus</c> section.</param>
/// <param name="Poll">The <c>poll</c> section.</param>
/// <param name="Secrets">The <c>secrets</c> section.</param>
public sealed record NodeConfiguration(
    TenantId Tenant,
    MachineName Machine,
    KeyId? SignWith,
    BusSettings Bus,
    PollSettings Poll,
    SecretsSettings Secrets)
{
    /// <summary>Gets the <c>claude</c> section (spec 06); the §10 defaults when absent.</summary>
    public ClaudeSettings Claude { get; init; } = new();

    /// <summary>Gets the <c>devRoots</c> (absolute paths); read in 06, enforced with the registry (O18).</summary>
    public IReadOnlyList<string> DevRoots { get; init; } = [];

    /// <summary>Gets the <c>nodeDir</c> (an absolute path) that holds the node's <c>runs/</c> transcripts; <see langword="null"/> means the per-OS default.</summary>
    public string? NodeDir { get; init; }

    /// <summary>Gets the <c>workHours</c> section (spec 07); <see langword="null"/> means always inside work hours (A7-2 — Central's setting).</summary>
    public WorkHoursSettings? WorkHours { get; init; }

    /// <summary>Gets <c>maxConcurrentJobs</c> (§6); 2 when absent.</summary>
    public int MaxConcurrentJobs { get; init; } = 2;

    /// <summary>Gets the <c>log</c> section (§11, A7-3); <c>Information</c> when absent.</summary>
    public LogSettings Log { get; init; } = new();

    /// <summary>Gets the <c>archive</c> section (spec 41, W41-15); the defaults (10 MiB cap, no OneDrive folder) when absent.</summary>
    public ArchiveSettings Archive { get; init; } = new();

    /// <summary>Gets the <c>discovery</c> section (spec 14, A14-5); every 60 minutes, refreshed after 6 hours, full detail when absent.</summary>
    public DiscoverySettings Discovery { get; init; } = new();

    /// <summary>Gets the <c>sweep</c> section (spec 17); every 60 minutes when absent, and always the default on a machine that is not Central.</summary>
    public SweepSettings Sweep { get; init; } = new();

    /// <summary>Gets the <c>supervision</c> section (deliverable 18); enabled, a status at most every 10 minutes, full detail when absent.</summary>
    public SupervisionSettings Supervision { get; init; } = new();

    /// <summary>
    /// Gets <c>recall.reach</c> (deliverable 48, Central only): the folders, relative to the memory principal, that a memory question from
    /// a machine outside <c>supervision.workMachines</c> is answered from; <see cref="DefaultRecallReach"/> when absent.
    /// </summary>
    public IReadOnlyList<string> RecallReach { get; init; } = DefaultRecallReach;

    /// <summary>The default <c>recall.reach</c>: <c>business/</c> and <c>private/problems/</c>.</summary>
    public static IReadOnlyList<string> DefaultRecallReach { get; } = ["business/", "private/problems/"];

    /// <summary>
    /// Gets <c>problems.allowedTools</c> (deliverable 48, Central only): the <c>allowed_tools</c> of every problem job to a machine outside
    /// <c>supervision.workMachines</c>; <see cref="DefaultProblemsAllowedTools"/> when absent. The node still removes push-capable rules.
    /// </summary>
    public IReadOnlyList<string> ProblemsAllowedTools { get; init; } = DefaultProblemsAllowedTools;

    /// <summary>The default <c>problems.allowedTools</c>: file tools, read-only git, build and test, and <c>zyggy recall</c>.</summary>
    public static IReadOnlyList<string> DefaultProblemsAllowedTools { get; } =
        ["Read", "Grep", "Glob", "Edit", "Write", "Bash(git status)", "Bash(git diff *)", "Bash(git log *)", "Bash(dotnet build *)", "Bash(dotnet test *)", "Bash(zyggy recall *)"];

    /// <summary>Gets the <c>agentCore</c> section (spec 15); the default checkout of <c>zyggy setup</c> when absent.</summary>
    public AgentCoreSettings AgentCore { get; init; } = new();

    /// <summary>
    /// Gets the <c>commands</c> allow-list (spec 59 slice 2): name (<c>[a-z0-9-]</c>) → argv and an optional <c>timeoutMinutes</c> (1–30);
    /// empty when absent.
    /// </summary>
    public IReadOnlyDictionary<string, Policy.NodeCommand> Commands { get; init; } = new Dictionary<string, Policy.NodeCommand>(StringComparer.Ordinal);

    /// <summary>
    /// Gets <c>jobs.fetchMaxBytes</c> (spec 59): the largest file a <c>fetch</c> job reads and the cap of an attached file;
    /// <see cref="Policy.NodePolicy.DefaultFetchMaxBytes"/> when absent.
    /// </summary>
    public int FetchMaxBytes { get; init; } = Policy.NodePolicy.DefaultFetchMaxBytes;

    /// <summary>
    /// Gets <c>jobs.attachMaxBytes</c> (spec 62 §7): on the sender, the largest file <c>zyggy submit --attach</c> sends with a job
    /// (1 – <see cref="MaxAttachMaxBytes"/>); <see cref="DefaultAttachMaxBytes"/> when absent.
    /// </summary>
    public int AttachMaxBytes { get; init; } = DefaultAttachMaxBytes;

    /// <summary>
    /// Gets <c>projects.cloneFrom</c> (spec 62 §8, Q3): on the target, the URL prefixes a <c>project_add</c> job may clone from; empty when
    /// absent, which refuses every <c>project_add</c>.
    /// </summary>
    public IReadOnlyList<string> CloneFrom { get; init; } = [];

    /// <summary>The default of <c>jobs.attachMaxBytes</c>: 1 MB.</summary>
    public const int DefaultAttachMaxBytes = 1_048_576;

    /// <summary>The highest <c>jobs.attachMaxBytes</c> a <c>node.json</c> may set: 25 MB (spec 62 Q7).</summary>
    public const int MaxAttachMaxBytes = 26_214_400;

    /// <summary>
    /// Gets the <c>outlook</c> object of <c>node.json</c> (spec 58 Configuration), kept as JSON for the outlook tools of the work laptop
    /// (<c>Outlook.OutlookSettings</c>, <c>Outlook.OutlookActionSettings</c>); <see langword="null"/> when absent or not an object. The node
    /// service does not read it.
    /// </summary>
    internal System.Text.Json.JsonElement? Outlook { get; init; }

    /// <summary>Gets the <c>reminders</c> section (spec 46); off and 08:00 when absent, and always the default on a machine that is not Central.</summary>
    internal ReminderSettings Reminders { get; init; } = new();

    /// <summary>Gets the <c>followups</c> section (spec 46); off with the default windows when absent, and always on a machine that is not Central.</summary>
    internal FollowUpSettings FollowUps { get; init; } = new();

    /// <summary>Gets <see cref="NodeDir"/> or, when it is <see langword="null"/>, the per-OS default (<c>%LOCALAPPDATA%\zyggy</c>, <c>~/.local/share/zyggy</c>) — the one place that rule lives (spec 07).</summary>
    public string EffectiveNodeDir => NodeDir ?? Jobs.TranscriptPaths.DefaultNodeDir();
}
