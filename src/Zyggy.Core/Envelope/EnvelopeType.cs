namespace Zyggy.Core.Envelope;

/// <summary>The envelope <c>type</c> field (founding spec §4); wire strings via <see cref="EnvelopeWire"/>.</summary>
public enum EnvelopeType
{
    /// <summary><c>job</c>: work for the addressed node.</summary>
    Job,

    /// <summary><c>report</c>: the outcome of a job.</summary>
    Report,

    /// <summary><c>context</c>: facts sent to Central's memory.</summary>
    Context,

    /// <summary><c>item</c>: an archive item sent to Central (deliverable 41).</summary>
    Item,

    /// <summary><c>status</c>: the state of a live session, sent to Central (deliverable 18).</summary>
    Status,

    /// <summary><c>question</c>: what an agent asks Central while it works (deliverable 18).</summary>
    Question,

    /// <summary><c>decision</c>: Central's answer and its record (deliverable 18).</summary>
    Decision,

    /// <summary><c>mandate</c>: what the owner pre-approved for one project on one machine (deliverable 18).</summary>
    Mandate,

    /// <summary>
    /// <c>withdrawal</c>: the job's sender, or Central, withdraws a job a machine claimed (deliverable 61). <c>in_reply_to</c> is the job
    /// id, <c>to</c> the machine that claimed it; the body is empty or one line of 1–200 characters, data only.
    /// </summary>
    Withdrawal,

    /// <summary>
    /// <c>progress</c>: one live record of a running job, written by the machine that runs it into its own <c>progress/</c> folder, addressed
    /// to Central, <c>in_reply_to</c> the job (deliverable 65). Its facts are counts, times and a tool name; its body is data only.
    /// </summary>
    Progress,
}
