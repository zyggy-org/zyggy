using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Bus;

/// <summary>One machine's folder counts (spec 08 AC-5): <c>*.md</c> files, not parsed.</summary>
/// <param name="Machine">The machine.</param>
/// <param name="Queued">Files in <c>jobs/</c> (top level).</param>
/// <param name="Claimed">Files in <c>jobs/claimed/</c>.</param>
/// <param name="Rejected">Files in <c>jobs/rejected/</c>.</param>
/// <param name="Reports">Files in <c>reports/</c>.</param>
/// <param name="Context">Files in <c>context/</c>.</param>
public sealed record MachineCounts(MachineName Machine, int Queued, int Claimed, int Rejected, int Reports, int Context);

/// <summary>One envelope as the inventory sees it: verified, or read leniently with its problem named.</summary>
/// <param name="RelativePath">Its path in the checkout.</param>
/// <param name="Id">Its id (from the file name).</param>
/// <param name="Type">The <c>type</c>, when readable.</param>
/// <param name="From">The <c>from</c>, when readable.</param>
/// <param name="To">The <c>to</c>, when readable.</param>
/// <param name="Created">The <c>created</c>, when readable.</param>
/// <param name="InReplyTo">The <c>in_reply_to</c>, when readable.</param>
/// <param name="Status">A report's <c>status</c>, when readable.</param>
/// <param name="Reason">A report's <c>reason</c>, when present.</param>
/// <param name="CostUsd">A report's <c>cost_usd</c>, when readable.</param>
/// <param name="Verified"><see langword="true"/> when the file parsed and its signature verified.</param>
/// <param name="Problem">The §4 rejection reason's wire name when not verified; <see langword="null"/> otherwise.</param>
/// <param name="Project">A verified job's or item's <c>project</c> (the trace line prints it).</param>
/// <param name="Priority">A verified envelope's <c>priority</c>.</param>
/// <param name="Via">A verified item's <c>via</c> (spec 41 AC-44).</param>
/// <param name="WorkNote">
/// A verified report's <c>work done, housekeeping failed: …</c> wording when it carries <c>work_status: done</c> (spec 67, BR-6);
/// <see langword="null"/> otherwise.
/// </param>
public sealed record EnvelopeSummary(
    string RelativePath,
    EnvelopeId Id,
    EnvelopeType? Type,
    MachineName? From,
    MachineName? To,
    DateTimeOffset? Created,
    EnvelopeId? InReplyTo,
    ReportStatus? Status,
    string? Reason,
    decimal? CostUsd,
    bool Verified,
    string? Problem,
    string? Project = null,
    EnvelopePriority? Priority = null,
    ItemRoute? Via = null,
    string? WorkNote = null);

/// <summary>Where a job stands (spec 08 AC-5): the §4 state machine read back from the files.</summary>
public enum TraceState
{
    /// <summary>In a machine's <c>jobs/</c>, or an item in its sender's <c>items/</c> waiting for Central (spec 41).</summary>
    Queued,

    /// <summary>In a machine's <c>jobs/claimed/</c>.</summary>
    Claimed,

    /// <summary>In <c>jobs/rejected/</c>, or answered by a verified <c>status: rejected</c> report.</summary>
    Rejected,

    /// <summary>Answered by a verified report that is not a rejection.</summary>
    Reported,

    /// <summary>Nowhere (the trace is <see langword="null"/> then).</summary>
    Unknown,
}

/// <summary>One job traced through the bus.</summary>
/// <param name="Id">The job id.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Machine">The machine whose folders hold it, or the newest report's sender when only reports remain.</param>
/// <param name="Job">The job file, when one is still on the bus.</param>
/// <param name="Reports">Every report answering it, oldest first, including the archive.</param>
/// <param name="ReportBody">The body of the newest verified report; never of an unverified one.</param>
public sealed record EnvelopeTrace(EnvelopeId Id, TraceState State, MachineName? Machine, EnvelopeSummary? Job, IReadOnlyList<EnvelopeSummary> Reports, string? ReportBody)
{
    /// <summary>
    /// Gets a value indicating whether the file is gone and the newest verified report is Central's report on an item (spec 41; owner
    /// 2026-11-02), so the trace still names the id an item.
    /// </summary>
    public bool AnsweredAsItem { get; init; }

    /// <summary>
    /// Gets the newest verified report answering the job, the envelope <see cref="ReportBody"/> was taken from (spec 15: <c>zyggy report</c>
    /// prints its fields); <see langword="null"/> when no answer verified.
    /// </summary>
    public Envelope.Envelope? NewestReport { get; init; }

    /// <summary>
    /// Gets the size in bytes of the file attached to <see cref="NewestReport"/> (spec 62 §2: <c>zyggy report</c> and <c>zyggy status --id</c>
    /// print it with the report's <c>file_name</c>); <see langword="null"/> when no attached file lies beside that report in the bus checkout.
    /// </summary>
    public long? AttachedBytes { get; init; }

    /// <summary>
    /// Gets the job file's envelope when it is still on the bus and verified (spec 50: <c>zyggy report</c> compares the model it asked for
    /// with the model the report names); <see langword="null"/> otherwise.
    /// </summary>
    public Envelope.Envelope? JobEnvelope { get; init; }

    /// <summary>Gets the withdrawals that name the job and still wait for their machine (spec 61 slice 5), oldest first.</summary>
    internal IReadOnlyList<PendingWithdrawal> Withdrawals { get; init; } = [];

    /// <summary>
    /// Gets the newest verified progress record of a claimed job in the holder's <c>progress/</c> folder (deliverable 65); <see langword="null"/>
    /// when the job is not claimed or its holder published none.
    /// </summary>
    internal Envelope.Envelope? Progress { get; init; }
}

/// <summary>A withdrawal waiting in a machine's <c>withdrawals/</c> (spec 61 slice 5), read leniently: the status lines name it, never act on it.</summary>
/// <param name="Machine">The machine whose folder holds it (the one asked to stop the job).</param>
/// <param name="From">Its writer, when readable.</param>
/// <param name="Created">Its <c>created</c>, when readable.</param>
internal sealed record PendingWithdrawal(MachineName Machine, MachineName? From, DateTimeOffset? Created);

/// <summary>The tenant's bus at a glance.</summary>
/// <param name="HeadSha">The checkout's <c>HEAD</c> at the time of the read.</param>
/// <param name="Machines">Every machine under <c>nodes/</c>, ordinal order.</param>
/// <param name="RecentReports">The newest reports across all machines, newest first.</param>
/// <param name="TenantDirectories">The directory names under <c>tenants/</c>, ordinal order (plan 08 A12: one per tenant is the rule; the auditor reports a second one).</param>
public sealed record InventoryReport(string? HeadSha, IReadOnlyList<MachineCounts> Machines, IReadOnlyList<EnvelopeSummary> RecentReports, IReadOnlyList<string> TenantDirectories)
{
    /// <summary>Gets every report on the bus: the live <c>reports/</c> files plus the archived reports (spec 13 AC-25), the "of n" of <c>zyggy status</c>.</summary>
    public int ReportsTotal { get; init; }

    /// <summary>Gets the withdrawals waiting in every machine's <c>withdrawals/</c> (spec 61 slice 5).</summary>
    internal int PendingWithdrawals { get; init; }
}
