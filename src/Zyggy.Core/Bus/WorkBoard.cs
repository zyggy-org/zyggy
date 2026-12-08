using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Bus;

/// <summary>How a live session looks from its status, judged by the reader's clock (deliverable 18, "Reading").</summary>
public enum SessionActivity
{
    /// <summary>The last turn ended less than 10 minutes ago.</summary>
    Working,

    /// <summary>The last turn ended 10 minutes ago or more.</summary>
    Idle,

    /// <summary>The status file itself is 60 minutes old or more: the session stopped saying anything.</summary>
    Silent,

    /// <summary>An open question in the machine's <c>questions/</c> folder names the session: it waits for Central.</summary>
    WaitingForCentral,
}

/// <summary>One question of a machine that has no decision yet (it still sits in the machine's <c>questions/</c> folder). Never its text.</summary>
/// <param name="Id">The question's id.</param>
/// <param name="Project">The project it is about.</param>
/// <param name="Session">The asking session, when a session asked.</param>
/// <param name="Job">The asking job, when a job run asked.</param>
/// <param name="Asked">When it was asked.</param>
public sealed record WorkQuestion(EnvelopeId Id, string Project, string? Session, EnvelopeId? Job, DateTimeOffset Asked);

/// <summary>One session of a machine, from a status that verified and passed the writer rule.</summary>
/// <param name="Activity">Working, idle, silent or waiting for Central.</param>
/// <param name="Status">The status fields; for a work machine only the four fixed ones.</param>
public sealed record WorkSession(SessionActivity Activity, StatusFields Status);

/// <summary>One job of a machine that has no report yet.</summary>
/// <param name="Id">The job id.</param>
/// <param name="Project">The job's project when the file verifies; otherwise <see langword="null"/>.</param>
/// <param name="Claimed"><see langword="true"/> in <c>jobs/claimed/</c>, <see langword="false"/> in <c>jobs/</c>.</param>
/// <param name="Submitted">When the job was created (the time in its id).</param>
public sealed record WorkJob(EnvelopeId Id, string? Project, bool Claimed, DateTimeOffset Submitted)
{
    /// <summary>Gets a value indicating whether a withdrawal of this claimed job waits in its machine's <c>withdrawals/</c> (spec 61 slice 5).</summary>
    internal bool WithdrawalRequested { get; init; }

    /// <summary>
    /// Gets the claimed job's newest accepted progress record (deliverable 65 slice 3, BR-6): its facts and the job's own lines, which are
    /// data; <see langword="null"/> for a queued job or one whose holder published none that is accepted.
    /// </summary>
    internal Zyggy.Core.Envelope.Envelope? Progress { get; init; }
}

/// <summary>What one machine is doing: its live sessions, its open jobs and its newest report.</summary>
/// <param name="Machine">The machine.</param>
/// <param name="Sessions">Its sessions, newest activity first.</param>
/// <param name="Jobs">Its claimed, then queued jobs, oldest first.</param>
/// <param name="LastReport">Its newest verified report, live or archived (spec 62 slice 5), when there is one.</param>
public sealed record MachineWork(MachineName Machine, IReadOnlyList<WorkSession> Sessions, IReadOnlyList<WorkJob> Jobs, EnvelopeSummary? LastReport)
{
    /// <summary>Its open questions, oldest first.</summary>
    public IReadOnlyList<WorkQuestion> Questions { get; init; } = [];
}

/// <summary>The board <c>zyggy work</c> prints (deliverable 18).</summary>
/// <param name="At">The reader's clock.</param>
/// <param name="Machines">The machines that have a session, an open job, an open question or a report, in name order.</param>
/// <param name="StatusesNotShown">Status and progress files left out because their signature or the writer rule failed (deliverable 65, BR-6).</param>
public sealed record WorkBoard(DateTimeOffset At, IReadOnlyList<MachineWork> Machines, int StatusesNotShown);
