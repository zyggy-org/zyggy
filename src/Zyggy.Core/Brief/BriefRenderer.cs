using System.Globalization;
using System.Text;

using Zyggy.Core.Reminders;

namespace Zyggy.Core.Brief;

/// <summary>
/// Renders a <see cref="BriefDocument"/> in the spec's "Rendered brief" format (R2 as revised by OD-6), then applies the page cap; the
/// result is the complete form with page markers, which <c>show</c> prints as the page and <c>show --full</c> whole.
/// </summary>
internal static class BriefRenderer
{
    public const string ICanDoTitle = "## I can do these — say \"do Z1, Z3\" or \"do all Z\" (each one asks you to confirm)";

    /// <summary>The most reminder lines the section shows (spec 46 AC-9); the rest are counted.</summary>
    public const int ReminderLines = 10;

    public static (string Markdown, bool PageExceeded) RenderMarkdown(BriefDocument document, int maxLines, int maxChars)
    {
        ArgumentNullException.ThrowIfNull(document);
        var lines = Lines(document);
        var (capped, exceeded) = PageCap.Apply(lines, maxLines, maxChars);
        var sb = new StringBuilder();
        foreach (var line in capped)
        {
            sb.Append(line).Append('\n');
        }

        return (sb.ToString(), exceeded);
    }

    /// <summary>The lines before the page cap, each with its kind.</summary>
    public static IReadOnlyList<RenderedLine> Lines(BriefDocument d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var lines = new List<RenderedLine>();
        void Fixed(string text) => lines.Add(new RenderedLine(text, LineKind.Fixed));
        if (d.Audit != "ok")
        {
            Fixed($"audit FLAGGED: {string.Join("; ", d.AuditReasons)}");
        }

        var date = BriefPaths.Iso(d.Date);
        if (d.Mode == BriefMode.Weekend)
        {
            Fixed($"Zyggy — morning brief {date} (weekend)");
            Fixed(string.Empty);
            Reminders(d, lines);
            Fixed("## For the long run");
            Ideas(d, lines);
            return lines;
        }

        var c = d.Counts;
        Fixed($"Zyggy — morning brief {date} ({c.NewMails} new mail{(c.NewMails == 1 ? string.Empty : "s")} since {d.Watermark}: {c.Urgent} urgent, {c.Important} important, {c.Other} other; {c.Files + c.FilesOther} changed file{(c.Files + c.FilesOther == 1 ? string.Empty : "s")})");
        Fixed(string.Empty);
        Reminders(d, lines);
        Fixed("## Mail");
        var order = 0;
        foreach (var m in d.Mail.Where(m => m.Class != MailClass.Other))
        {
            order++;
            var mark = m.Class == MailClass.Urgent ? "! " : string.Empty;
            lines.Add(new RenderedLine($"- {mark}{m.Time} {m.SenderName} — {m.Subject} — {m.Summary} → {m.Decision}", m.Class == MailClass.Urgent ? LineKind.MailUrgent : LineKind.MailImportant, m.Class == MailClass.Urgent, order));
        }

        if (d.OtherMailIds.Count > 0 && d.FileOtherItem is { } fileOther)
        {
            Fixed($"- {d.OtherMailIds.Count} other mail{(d.OtherMailIds.Count == 1 ? string.Empty : "s")}, none needing you → Z{fileOther.N}");
        }

        if (d.Mail.Count == 0)
        {
            Fixed("- none");
        }

        Fixed(string.Empty);
        Fixed("## Work in progress");
        order = 0;
        foreach (var f in d.Files)
        {
            order++;
            var action = f.YouAction is { } ya ? $"you: {ya}" : "nothing";
            lines.Add(new RenderedLine($"- {f.Name} ({f.Drive}:{f.Folder}, modified {f.Time} by {f.By}) — {f.About} → {action}", LineKind.File, false, order));
        }

        if (d.FilesOther > 0)
        {
            Fixed($"- {d.FilesOther} other changed file{(d.FilesOther == 1 ? string.Empty : "s")}");
        }
        else if (d.Files.Count == 0)
        {
            Fixed("- none");
        }

        Fixed(string.Empty);
        Fixed(ICanDoTitle);
        foreach (var z in d.Items)
        {
            var text = z.Kind switch
            {
                ZKind.Send => $"Z{z.N}. send reply to {z.Sender.Name} \"RE: {z.Subject}\" (draft in Drafts) — {z.Why}",
                ZKind.Move => $"Z{z.N}. {(z.Destination == ZDestination.Archive ? "file" : "move")} \"{z.Subject}\" from {z.Sender.Name} → {Destination(z.Destination)} — {z.Why}",
                ZKind.DiscardDraft => $"Z{z.N}. discard the reply draft \"{z.Subject}\" → Deleted Items — {z.Why}",
                _ => $"Z{z.N}. file {z.MessageIds?.Count ?? 0} other mails → Archive",
            };
            lines.Add(new RenderedLine(text, z.Kind == ZKind.FileOther ? LineKind.Fixed : LineKind.ZItem, z.FromUrgent, z.N));
        }

        if (d.Items.Count == 0)
        {
            Fixed("- none");
        }

        Fixed(string.Empty);
        Fixed("## Only you can do these");
        order = 0;
        foreach (var y in d.You)
        {
            order++;
            lines.Add(new RenderedLine($"- {y.Action} — {y.SenderName} \"{y.Subject}\" — {y.Why}", LineKind.YouItem, y.FromUrgent, order));
        }

        if (d.You.Count == 0)
        {
            Fixed("- none");
        }

        if (d.Decided.Count > 0)
        {
            Fixed(string.Empty);
            Fixed("## Decided for you");
            foreach (var decided in d.Decided)
            {
                Fixed($"- {decided.Time} {decided.Kind} — {decided.Machine}{(decided.Project is { } project ? ", " + project : string.Empty)} — {decided.Id}");
            }
        }

        if (!d.IdeasOff)
        {
            Fixed(string.Empty);
            Fixed("## For the long run");
            Ideas(d, lines);
        }

        return lines;
    }

    // Spec 46 AC-9: open reminders due on the brief's day or before it, oldest first, then the follow-ups told since the previous brief;
    // at most ReminderLines of them together and then a count line; or why the store could not be read; nothing at all when there is
    // none of these. Fixed lines: the page cap never drops them.
    private static void Reminders(BriefDocument d, List<RenderedLine> lines)
    {
        var shown = d.Reminders
            .Where(r => !r.IsClosed && r.LocalDay <= d.Date)
            .OrderBy(r => r.DueUtc)
            .Select(r => $"- {r.Id} {(r.LocalDay < d.Date ? "overdue" : "today")}, due {r.DueDisplay} ({ReminderWire.ToWire(r.Kind)}): {r.Text}{(r.Ref is { } text ? $" (ref: {text})" : string.Empty)}")
            .Concat(d.FollowUps.Select(FollowUpText))
            .ToList();
        if (d.RemindersNote is null && shown.Count == 0)
        {
            return;
        }

        lines.Add(new RenderedLine("## Reminders and follow-ups", LineKind.Fixed));
        if (d.RemindersNote is { } note)
        {
            lines.Add(new RenderedLine($"- Reminders unavailable: {note}", LineKind.Fixed));
        }

        foreach (var text in shown.Take(ReminderLines))
        {
            lines.Add(new RenderedLine(text, LineKind.Fixed));
        }

        if (shown.Count > ReminderLines)
        {
            lines.Add(new RenderedLine($"… and {shown.Count - ReminderLines} more — say \"list reminders\"", LineKind.Fixed));
        }

        lines.Add(new RenderedLine(string.Empty, LineKind.Fixed));
    }

    // "- F3 not delivered: Carol Example "Invoice 2026-41", sent Mon 5 Oct 2026 10:02" (spec 46 AC-9); without a display name
    // "- F3 not delivered: "Invoice 2026-41", …" — never an address.
    private static string FollowUpText(FollowUpLine f)
    {
        var outcome = f.State switch
        {
            FollowUpState.Bounced => "not delivered",
            FollowUpState.NoReply => $"no reply in {f.ReplyDays.GetValueOrDefault().ToString(CultureInfo.InvariantCulture)} days",
            _ => "cannot be followed (not found in Sent Items)",
        };
        return $"- {f.Id} {outcome}: {(f.Recipient is { } name ? name + " " : string.Empty)}\"{f.Subject}\", sent {f.SentLocal.ToString("ddd d MMM yyyy HH:mm", CultureInfo.InvariantCulture)}";
    }

    // AC-35: "<n>. <text> — <why now> — <area> → I can prepare: <what> | you   (basis: <file>, "<line>")"; AC-37: the note when the run failed.
    private static void Ideas(BriefDocument d, List<RenderedLine> lines)
    {
        if (d.IdeasNote is { } note)
        {
            lines.Add(new RenderedLine($"- not available today ({note}) — runbook 13 \"Ideas run failed but mail run succeeded\"", LineKind.Fixed));
            return;
        }

        foreach (var idea in d.Ideas)
        {
            var next = idea.Prepare is { } prepare ? "I can prepare: " + prepare : "you";
            lines.Add(new RenderedLine(
                $"{idea.N}. {idea.Text} — {idea.WhyNow} — {idea.Area} → {next}   (basis: {idea.BasisFile}, \"{idea.BasisLine}\")", LineKind.Idea, true, idea.N));
        }

        if (d.Ideas.Count == 0)
        {
            lines.Add(new RenderedLine("- none", LineKind.Fixed));
        }
    }

    private static string Destination(ZDestination? destination) => destination == ZDestination.Archive ? "Archive" : "Deleted Items";

    internal static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
