using Zyggy.Core.Bus;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Supervision;

/// <summary>Why Central's supervisor cannot start a run, in the order the readiness check looks at them (spec 63, "Supervisor readiness").</summary>
public enum SupervisionCause
{
    /// <summary>No cause holds: the supervisor can start a run.</summary>
    Ready,

    /// <summary>Cause 1: <c>supervision.enabled</c> is <see langword="false"/>.</summary>
    Disabled,

    /// <summary>Cause 2: <c>supervision.project</c> is absent.</summary>
    ProjectNotSet,

    /// <summary>Cause 3: <c>supervision.project</c> names no project found on this machine.</summary>
    ProjectNotFound,

    /// <summary>Cause 4: the owner's stop marker is in the node folder.</summary>
    Stopped,

    /// <summary>Cause 5 (verbs only): the node does not answer on its health URL.</summary>
    NodeNotAnswering,

    /// <summary>Cause 6 (verbs only): <c>/health</c> says <c>claudeAuthOk: false</c>.</summary>
    ClaudeLoginExpired,
}

/// <summary>Whether a cause is one of Central's settings (1–4) or of the running node (5–6).</summary>
public enum SupervisionCauseKind
{
    /// <summary>A settings cause: only the owner's change of <c>node.json</c> or the stop marker removes it.</summary>
    Settings,

    /// <summary>A runtime cause: the node service or the Claude login of its user.</summary>
    Runtime,
}

/// <summary>What a verb learnt from the node's <c>/health</c>; the node itself checks no health.</summary>
/// <param name="Answering">Whether the node answered on its health URL.</param>
/// <param name="ClaudeAuthOk">Its <c>claudeAuthOk</c>; <see langword="null"/> (not probed yet) is not a cause.</param>
public sealed record SupervisionHealth(bool Answering, bool? ClaudeAuthOk);

/// <summary>
/// The one answer, in the node and in the verbs, to whether Central's supervisor can start a run now (spec 63): the first cause that
/// holds in the order of <see cref="SupervisionCause"/>, or ready. Ids and names only; ASCII text, no culture-dependent formatting.
/// </summary>
/// <param name="Cause">The first cause that holds, or <see cref="SupervisionCause.Ready"/>.</param>
/// <param name="Project">The <c>supervision.project</c> value, when set.</param>
/// <param name="ProjectsFound">The project names found on this machine; <see langword="null"/> when the scan failed.</param>
public sealed record SupervisionReadiness(SupervisionCause Cause, string? Project, IReadOnlyList<string>? ProjectsFound)
{
    /// <summary>Gets a value indicating whether the supervisor can start a run.</summary>
    public bool IsReady => Cause == SupervisionCause.Ready;

    /// <summary>Gets the kind of the cause; <see langword="null"/> when ready.</summary>
    public SupervisionCauseKind? Kind => Cause switch
    {
        SupervisionCause.Ready => null,
        SupervisionCause.NodeNotAnswering or SupervisionCause.ClaudeLoginExpired => SupervisionCauseKind.Runtime,
        _ => SupervisionCauseKind.Settings,
    };

    /// <summary>Gets <c>ready in &lt;project&gt;</c>, or the cause as the verbs and the waits line report it.</summary>
    public string Text => Cause switch
    {
        SupervisionCause.Ready => "ready in " + Project,
        SupervisionCause.Disabled => "supervision.enabled is false",
        SupervisionCause.ProjectNotSet => "supervision.project is not set",
        SupervisionCause.ProjectNotFound => "supervision.project " + Project + " is not a project of this machine (projects: " + Found() + ")",
        SupervisionCause.Stopped => "stopped by the owner",
        SupervisionCause.NodeNotAnswering => "node not answering",
        _ => "claude login expired",
    };

    /// <summary>Gets what the owner does to remove the cause; <see langword="null"/> when ready.</summary>
    public string? Remedy => Cause switch
    {
        SupervisionCause.Ready => null,
        SupervisionCause.Disabled => "set supervision.enabled to true in node.json and restart the node",
        SupervisionCause.ProjectNotSet or SupervisionCause.ProjectNotFound =>
            "zyggy settings set supervision.project <name> (first zyggy settings add devRoots <parent> --exclude <home folder> when no project is found)",
        SupervisionCause.Stopped => "zyggy supervise start",
        SupervisionCause.NodeNotAnswering => "start the node service",
        _ => "claude auth login as the node's user",
    };

    /// <summary>Looks at the causes in order and returns the first that holds, or ready.</summary>
    /// <param name="enabled"><c>supervision.enabled</c>.</param>
    /// <param name="project"><c>supervision.project</c>, or <see langword="null"/> when absent.</param>
    /// <param name="projectsFound">The project names found on this machine; <see langword="null"/> when a verb's scan failed.</param>
    /// <param name="stopped">Whether the owner's stop marker is in the node folder.</param>
    /// <param name="health">What the node's <c>/health</c> said; <see langword="null"/> in the node itself, which checks no health.</param>
    /// <returns>The readiness.</returns>
    public static SupervisionReadiness Check(bool enabled, string? project, IReadOnlyList<string>? projectsFound, bool stopped, SupervisionHealth? health)
    {
        SupervisionCause cause = true switch
        {
            _ when !enabled => SupervisionCause.Disabled,
            _ when project is null => SupervisionCause.ProjectNotSet,
            _ when projectsFound is null || !projectsFound.Contains(project, StringComparer.Ordinal) => SupervisionCause.ProjectNotFound,
            _ when stopped => SupervisionCause.Stopped,
            _ when health is { Answering: false } => SupervisionCause.NodeNotAnswering,
            _ when health is { ClaudeAuthOk: false } => SupervisionCause.ClaudeLoginExpired,
            _ => SupervisionCause.Ready,
        };
        return new SupervisionReadiness(cause, project, projectsFound);
    }

    private string Found() => ProjectsFound switch
    {
        null => "scan failed",
        [] => "none",
        _ => string.Join(", ", ProjectsFound),
    };
}

/// <summary>
/// The node's memory of what it said about readiness (spec 63, "The node (Central)"): one line per change of readiness, never per pass,
/// and one line per waiting event while the supervisor cannot run, remembered while the event waits and forgotten once it is handled
/// or gone, so the memory is bounded by the open events. Not thread-safe: the wake calls it under its own gate.
/// </summary>
internal sealed class SupervisorReadinessWatch
{
    private readonly HashSet<string> _named = new(StringComparer.Ordinal);

    private (SupervisionCause Cause, string? Project)? _last;

    /// <summary>Whether <paramref name="readiness"/> differs from the last one seen (cause or project), the first call included.</summary>
    public bool Changed(SupervisionReadiness readiness)
    {
        (SupervisionCause, string?) now = (readiness.Cause, readiness.Project);
        if (_last == now)
        {
            return false;
        }

        _last = now;
        return true;
    }

    /// <summary>
    /// The events to name now as waiting: of the events that would otherwise be offered to a run — undecided, a question or a report of
    /// an active mandate, fewer than <see cref="SupervisorWake.MaxAttempts"/> runs, and not a work machine's event while no outbound
    /// folder is set — those not named before, and only while the supervisor cannot run. Every call forgets the ids of events that no
    /// longer wait.
    /// </summary>
    public IReadOnlyList<SupervisorEvent> Waiting(SupervisionReadiness readiness, IReadOnlyList<SupervisorEvent> events, Func<SupervisorEvent, int> attempts, Func<MachineName, bool> isWorkMachine, bool hasOutboundPaths)
    {
        SupervisorEvent[] open =
        [
            .. events.Where(e => !e.Handled
                && (e.Kind == SupervisorEventKind.Question || e.MandateState == MandateState.Active)
                && attempts(e) < SupervisorWake.MaxAttempts
                && (hasOutboundPaths || !isWorkMachine(e.Machine))),
        ];
        _named.IntersectWith(open.Select(e => e.Id.Value));
        return readiness.IsReady ? [] : [.. open.Where(e => _named.Add(e.Id.Value))];
    }
}
