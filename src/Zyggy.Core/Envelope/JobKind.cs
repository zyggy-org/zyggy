namespace Zyggy.Core.Envelope;

/// <summary>What a node runs for a job (spec 59, the job field <c>kind</c>); wire strings via <see cref="EnvelopeWire"/>.</summary>
public enum JobKind
{
    /// <summary><c>model</c> (the default, never written): the node runs the model on the job's body, as before spec 59.</summary>
    Model,

    /// <summary><c>fetch</c>: the node reads one file of the project at <c>origin/&lt;fetch_ref&gt;</c> and attaches it to the report; no model.</summary>
    Fetch,

    /// <summary><c>command</c>: the node runs the argv its own <c>node.json</c> <c>commands</c> lists under the job's <c>command</c> name; no model, no shell.</summary>
    Command,

    /// <summary>
    /// <c>project_add</c> (spec 62 §8): the node clones the job's <c>clone_url</c> into a <c>devRoots</c> entry as the new project named by
    /// the job's <c>project</c>; no model. Sent only to a machine whose registry advertises <c>project_add</c>.
    /// </summary>
    ProjectAdd,

    /// <summary>
    /// <c>problem</c> (deliverable 48): the node runs the model on a problem the owner pasted on Central, in a worktree only, with tools
    /// that cannot push or switch branches; the run ends with a handover report.
    /// </summary>
    Problem,
}
