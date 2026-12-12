namespace Zyggy.Core.Envelope;

/// <summary>
/// Spec 67 BR-6: the words <c>zyggy status --id</c>, <c>zyggy work</c>, <c>zyggy report</c> and the <c>reported</c> frame line use for a
/// report whose work was done and whose housekeeping (commit, push, worktree removal) failed. The one place that wording is written.
/// </summary>
internal static class WorkStatusWording
{
    private const string Prefix = "work done, housekeeping failed: ";

    private const int MaxLine = 200;

    /// <summary>
    /// The wording for <paramref name="fields"/>, or <see langword="null"/> when the report carries no <c>work_status: done</c>.
    /// </summary>
    /// <param name="fields">The report's fields.</param>
    /// <param name="body">The report's body: the node's result lines name the failed finish step.</param>
    /// <returns><c>work done, housekeeping failed: &lt;the first result line&gt;</c>, or <see langword="null"/>.</returns>
    internal static string? For(ReportFields fields, string? body) =>
        fields.WorkStatus == ReportStatus.Done && fields.Status != ReportStatus.Done
            ? Prefix + (FirstResultLine(body) ?? fields.Reason ?? "git_error")
            : null;

    // The finish's first line that names what failed, as the worktree finish writes it: "git_error: <step> (...)", or a branch line that
    // says the branch was not pushed or not changed. Bounded, so a long git line never floods a status line.
    private static string? FirstResultLine(string? body)
    {
        if (body is null)
        {
            return null;
        }

        foreach (string raw in body.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("git_error: ", StringComparison.Ordinal)
                || (line.StartsWith("branch ", StringComparison.Ordinal)
                    && (line.Contains(" not pushed", StringComparison.Ordinal) || line.Contains(" not changed: ", StringComparison.Ordinal))))
            {
                return line.Length > MaxLine ? line[..MaxLine] : line;
            }
        }

        return null;
    }
}
