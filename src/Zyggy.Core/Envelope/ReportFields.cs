namespace Zyggy.Core.Envelope;

/// <summary>The fields of a <c>report</c> envelope (founding spec §4 "Mandatory fields per type", row <c>report</c>).</summary>
/// <param name="Status">The <c>status</c> (mandatory).</param>
/// <param name="Reason">The <c>reason</c> snake_case token; present exactly when <paramref name="Status"/> is not <c>done</c>.</param>
/// <param name="Started">The optional <c>started</c> instant, in UTC.</param>
/// <param name="Finished">The optional <c>finished</c> instant, in UTC.</param>
/// <param name="DurationSeconds">The optional <c>duration_seconds</c>.</param>
/// <param name="CostUsd">The optional <c>cost_usd</c>.</param>
/// <param name="InputTokens">The optional <c>input_tokens</c>.</param>
/// <param name="OutputTokens">The optional <c>output_tokens</c>.</param>
/// <param name="NumTurns">The optional <c>num_turns</c> (§11 cost tracking).</param>
/// <param name="Model">The optional <c>model</c>.</param>
/// <param name="FilesChanged">The <c>files_changed</c> list; <see langword="null"/> when absent.</param>
/// <param name="DiffRef">The optional <c>diff_ref</c>.</param>
/// <param name="Mandate">The <c>mandate</c> of the job this report answers, copied from the job (deliverable 18), so the job still counts under its mandate once its file is gone.</param>
/// <param name="Step">The <c>step</c> of that job, copied from it.</param>
/// <param name="FileName">
/// The <c>file_name</c> of the file attached beside the report (spec 59, Q2: <c>reports/&lt;id&gt;.att</c>): one path segment; present
/// exactly when <paramref name="FileSha256"/> is.
/// </param>
/// <param name="FileSha256">The <c>file_sha256</c> of the attached file, 64 lowercase hexadecimal characters; signed with the report, so the signature covers the file.</param>
/// <param name="MaxTurns">The optional <c>max_turns</c> (spec 60): the turn limit the run had, at least 1.</param>
/// <param name="CacheWriteTokens">The optional <c>cache_write_tokens</c> (spec 60): the result usage's <c>cache_creation_input_tokens</c>.</param>
/// <param name="CacheReadTokens">The optional <c>cache_read_tokens</c> (spec 60): the result usage's <c>cache_read_input_tokens</c>.</param>
/// <param name="JobType">The optional <c>job_type</c> (spec 50), copied from the job, so a report alone tells which type of job it answered.</param>
/// <param name="WorkStatus">
/// The optional <c>work_status</c> (spec 67, BR-6): <see cref="ReportStatus.Done"/> on a report that is not <c>done</c> when the run itself
/// ended done and only its finish (commit, push, worktree removal) failed; <see langword="null"/> otherwise. No other value is written or read.
/// </param>
public sealed record ReportFields(
    ReportStatus Status,
    string? Reason = null,
    DateTimeOffset? Started = null,
    DateTimeOffset? Finished = null,
    int? DurationSeconds = null,
    decimal? CostUsd = null,
    int? InputTokens = null,
    int? OutputTokens = null,
    int? NumTurns = null,
    string? Model = null,
    IReadOnlyList<string>? FilesChanged = null,
    string? DiffRef = null,
    EnvelopeId? Mandate = null,
    string? Step = null,
    string? FileName = null,
    string? FileSha256 = null,
    int? MaxTurns = null,
    int? CacheWriteTokens = null,
    int? CacheReadTokens = null,
    string? JobType = null,
    ReportStatus? WorkStatus = null);
