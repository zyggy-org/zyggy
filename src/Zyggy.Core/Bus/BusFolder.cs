namespace Zyggy.Core.Bus;

/// <summary>
/// The folders of the bus repository layout (founding spec §4 "Repository layout"). Closed: a new folder is a protocol
/// change. <see cref="BusPaths"/> builds the paths; <see cref="BusPaths.TryParse"/> maps a path back to one of these.
/// </summary>
public enum BusFolder
{
    /// <summary><c>tenants/&lt;org&gt;/nodes/&lt;machine&gt;/jobs</c>: envelopes addressed to the machine, not yet claimed.</summary>
    Jobs,

    /// <summary><c>…/jobs/claimed</c>: jobs the machine has claimed (§4 state machine row 2).</summary>
    Claimed,

    /// <summary><c>…/jobs/rejected</c>: envelopes the machine refused (§4 "Signature").</summary>
    Rejected,

    /// <summary><c>…/reports</c>: reports written by the machine, addressed to the sender.</summary>
    Reports,

    /// <summary><c>…/context</c>: context envelopes written for the machine (nodes write Central's).</summary>
    Context,

    /// <summary><c>tenants/&lt;org&gt;/registry</c>: one <c>&lt;machine&gt;.yaml</c> per machine (§4 registry).</summary>
    Registry,

    /// <summary><c>tenants/&lt;org&gt;/archive/&lt;YYYY-MM&gt;</c>: envelopes moved out of the live folders by the sweep (§4).</summary>
    Archive,

    /// <summary><c>…/items</c>: archive items written by the machine, addressed to Central (deliverable 41).</summary>
    Items,

    /// <summary><c>…/status</c>: the state of the machine's live sessions, written by the machine, addressed to Central (deliverable 18).</summary>
    Status,

    /// <summary><c>…/questions</c>: what the machine's agents ask Central, written by the machine (deliverable 18).</summary>
    Questions,

    /// <summary><c>…/decisions</c>: Central's answers and decision records, written by Central in its own folder (deliverable 18).</summary>
    Decisions,

    /// <summary><c>tenants/&lt;org&gt;/mandates</c>: the mandates in force, written by Central (deliverable 18).</summary>
    Mandates,

    /// <summary><c>tenants/&lt;org&gt;/mandates/revoked</c>: the mandates Central revoked (deliverable 18).</summary>
    RevokedMandates,

    /// <summary>
    /// <c>…/withdrawals</c>: withdrawals of jobs the machine claimed, written by the job's sender or Central, removed by the machine
    /// (deliverable 61).
    /// </summary>
    Withdrawals,

    /// <summary>
    /// <c>…/progress</c>: one live record per job the machine runs, written only by that machine, addressed to Central (deliverable 65).
    /// Central never moves or archives one.
    /// </summary>
    Progress,
}
