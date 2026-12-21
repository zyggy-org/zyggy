namespace Zyggy.Core.Envelope;

/// <summary>
/// The fields of a <c>question</c> envelope: what an agent asks Central while it works (deliverable 18, "Questions and decisions").
/// The question itself is the body, 1–600 characters. Exactly one of <paramref name="Session"/> and <paramref name="Job"/> names the asker.
/// </summary>
/// <param name="Project">The <c>project</c>: the registry name, 1–100 characters of <c>[a-z0-9-]</c> (mandatory).</param>
/// <param name="Default">The <c>default</c>: one line of 1–200 characters saying what the agent does when no answer comes (mandatory).</param>
/// <param name="Options">The <c>options</c> the agent sees: 0–5 lines of 1–200 characters each.</param>
/// <param name="Session">The asking <c>session</c>: 8 characters of <c>[a-z0-9]</c>.</param>
/// <param name="Job">The asking <c>job</c>: the id of the job run.</param>
/// <param name="Topic">
/// The optional <c>topic</c> (deliverable 48): absent for an ordinary question; <see cref="MemoryTopic"/> asks Central what memory knows,
/// with no <c>options</c> and the <c>default</c> <see cref="MemoryDefault"/>.
/// </param>
public sealed record QuestionFields(string Project, string Default, IReadOnlyList<string> Options, string? Session = null, EnvelopeId? Job = null, string? Topic = null)
{
    /// <summary>The one <c>topic</c> value (deliverable 48): a memory question, answered only with <c>answer</c> or <c>refuse</c>.</summary>
    public const string MemoryTopic = "memory";

    /// <summary>The fixed <c>default</c> of a memory question (deliverable 48).</summary>
    public const string MemoryDefault = "no answer from memory";

    /// <summary>Gets a value indicating whether this is a memory question (<c>topic: memory</c>).</summary>
    public bool IsMemory => string.Equals(Topic, MemoryTopic, StringComparison.Ordinal);
}

/// <summary>What a <c>decision</c> does (deliverable 18, the decision classes); wire strings via <see cref="EnvelopeWire"/>.</summary>
public enum DecisionKind
{
    /// <summary><c>answer</c>: an answer to a question.</summary>
    Answer,

    /// <summary><c>accept</c>: a step whose checks passed is accepted.</summary>
    Accept,

    /// <summary><c>correct</c>: work is sent back to be brought in line with the approved spec.</summary>
    Correct,

    /// <summary><c>next</c>: the next step is started.</summary>
    Next,

    /// <summary><c>stop</c>: a mandate ended; the body is its summary.</summary>
    Stop,

    /// <summary><c>escalate</c>: the owner decides.</summary>
    Escalate,

    /// <summary><c>refuse</c>: never allowed.</summary>
    Refuse,

    /// <summary><c>resume</c>: the owner lifted a pause.</summary>
    Resume,
}

/// <summary>What a <c>decision</c> rests on (deliverable 18, honest reporting); wire strings via <see cref="EnvelopeWire"/>.</summary>
public enum DecisionBasis
{
    /// <summary><c>verified</c>: Central read the result of a check that ran.</summary>
    Verified,

    /// <summary><c>reported</c>: Central only read an agent's account.</summary>
    Reported,
}

/// <summary>
/// The fields of a <c>decision</c> envelope: Central's answer and its record at once (deliverable 18). The header's
/// <c>in_reply_to</c> names the question, report, job or mandate it settles; the body says what was decided and why, 1–1200 characters.
/// </summary>
/// <param name="Kind">The <c>kind</c> (mandatory).</param>
/// <param name="Basis">The <c>basis</c> (mandatory).</param>
/// <param name="Undo">The <c>undo</c>: one line of 1–200 characters saying how to reverse it (mandatory).</param>
/// <param name="Mandate">The <c>mandate</c> the decision acts under.</param>
/// <param name="Project">The <c>project</c> concerned.</param>
/// <param name="Step">The <c>step</c> concerned: 1–60 characters of <c>[a-z0-9 -]</c>.</param>
/// <param name="Evidence">The <c>evidence</c>: 0–10 envelope ids or commit shas (7–40 lowercase hexadecimal characters).</param>
public sealed record DecisionFields(
    DecisionKind Kind,
    DecisionBasis Basis,
    string Undo,
    EnvelopeId? Mandate = null,
    string? Project = null,
    string? Step = null,
    IReadOnlyList<string>? Evidence = null)
{
    /// <summary>
    /// Gets a value indicating whether the decision is <c>provisional: true</c> (spec 67, BR-12): taken under a mandate so the work goes on,
    /// it stands until the owner closes it with <c>accept</c> or reverts it with <c>correct</c>. Written only when <see langword="true"/>.
    /// </summary>
    public bool Provisional { get; init; }

    /// <summary>
    /// Gets who wrote the decision (spec 70, BR-6), the optional field <c>by</c>; <see langword="null"/> for a decision written before
    /// the field. Nothing is ever allowed on it. Written only when set.
    /// </summary>
    public DecisionAuthor? By { get; init; }

    /// <summary>
    /// Gets the extra jobs the owner gave the decision's step (spec 70, BR-10), the optional field <c>step_jobs</c>: 1 to 4, only on a
    /// <c>next</c> under a mandate that names a step; <see langword="null"/> when absent. Written only when set.
    /// </summary>
    public int? StepJobs { get; init; }
}

/// <summary>Who wrote a <c>decision</c> (spec 70, BR-6); wire strings via <see cref="EnvelopeWire"/>.</summary>
public enum DecisionAuthor
{
    /// <summary><c>node</c>: the node itself (the wake's own escalate and stop).</summary>
    Node,

    /// <summary><c>run</c>: an unattended process (a supervisor run or a job).</summary>
    Run,

    /// <summary><c>session</c>: an attended session.</summary>
    Session,
}
