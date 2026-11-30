using System.Text;

using Zyggy.Core.Bus;
using Zyggy.Core.Configuration;
using Zyggy.Core.Envelope;
using Zyggy.Core.Memory;
using Zyggy.Core.Registry;
using Zyggy.Core.Supervision;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Problems;

/// <summary>Which exit a refused problem gets (deliverable 48, CLI table of <c>zyggy problem submit</c>).</summary>
internal enum ProblemRefusalKind
{
    /// <summary>Command-line usage: exit 2.</summary>
    Usage,

    /// <summary>Routing, capability or the work signals: exit 3.</summary>
    Refused,

    /// <summary>A secret or contact-detail pattern, or a text over 64 KiB: exit 5.</summary>
    Pattern,
}

/// <summary>A refused problem: the exit it gets and its one line, never the problem's text.</summary>
/// <param name="Kind">The exit class.</param>
/// <param name="Field">The field the line names (<c>problem</c>, <c>title</c>, <c>body</c>, a §4 field), or <see langword="null"/> for a refusal.</param>
/// <param name="Detail">The line.</param>
internal sealed record ProblemRefusal(ProblemRefusalKind Kind, string? Field, string Detail);

/// <summary>What the owner gave <c>zyggy problem submit</c>, before any of it is checked.</summary>
/// <param name="Project">The <c>--project</c> name.</param>
/// <param name="Agent">The <c>--agent</c>, or <see langword="null"/>.</param>
/// <param name="Title">The <c>--title</c>, or <see langword="null"/>.</param>
/// <param name="TimeoutMinutes">The <c>--timeout</c>, or <see langword="null"/>.</param>
/// <param name="MaxTurns">The <c>--max-turns</c>, or <see langword="null"/>.</param>
/// <param name="TextGiven">Whether a <c>&lt;file | -&gt;</c> argument was given.</param>
internal sealed record ProblemSubmission(string Project, string? Agent, string? Title, int? TimeoutMinutes, int? MaxTurns, bool TextGiven);

/// <summary>The one machine a problem goes to.</summary>
/// <param name="Machine">The machine whose registry file publishes the project.</param>
/// <param name="Work">Whether Central treats it as a work machine (<c>supervision.workMachines</c>, Behavior §0).</param>
internal sealed record ProblemTarget(MachineName Machine, bool Work);

/// <summary>
/// Central's problem intake (deliverable 48, Behavior §2 "Intake"): routing by the registry, both work-signal checks from the registry
/// shape, the capability gate, the usage and pattern checks in the spec's order, and the job — kind <c>problem</c> in a worktree, the
/// work set or <c>problems.allowedTools</c>, and to a work machine the title alone. Never reads memory; the agent is the owner's.
/// </summary>
internal sealed class ProblemIntake
{
    /// <summary>The fixed tool set of every problem job to a work machine (not configurable).</summary>
    public static readonly IReadOnlyList<string> WorkToolSet = ["Read", "Grep", "Glob", "Edit", "Write", "Bash(zyggy recall *)"];

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly NodeConfiguration _configuration;
    private readonly SecretPatterns _patterns;

    public ProblemIntake(NodeConfiguration configuration, SecretPatterns patterns)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _patterns = patterns ?? throw new ArgumentNullException(nameof(patterns));
    }

    /// <summary>Step 2: the usage that does not depend on the target — the agent's shape, <c>--timeout</c> and <c>--max-turns</c> ranges.</summary>
    public static ProblemRefusal? CheckUsage(ProblemSubmission submission)
    {
        ArgumentNullException.ThrowIfNull(submission);
        // A fixed valid target, project and body, so only the agent and the timeout can be refused here.
        JobRequestError? error = JobRequest.TryCreate(MachineName.Central.Value, "x", submission.Agent, submission.TimeoutMinutes, null, null, "-", out _);
        if (error is not null && error.Field is "agent" or "timeout_minutes")
        {
            return new ProblemRefusal(ProblemRefusalKind.Usage, error.Field, error.Detail);
        }

        return submission.MaxTurns is < 1 ? new ProblemRefusal(ProblemRefusalKind.Usage, "max_turns", "max_turns must be at least 1") : null;
    }

    /// <summary>Steps 3–5: the one machine publishing the project, whose work signals agree and which publishes <c>problems</c>.</summary>
    /// <param name="project">The project name.</param>
    /// <param name="registries">Every readable registry file of the tenant.</param>
    /// <param name="refusal">The refusal (exit 3), or <see langword="null"/>.</param>
    /// <returns>The target, or <see langword="null"/> when refused.</returns>
    public ProblemTarget? Route(string project, IReadOnlyList<RegistryDocument> registries, out ProblemRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(registries);
        RegistryDocument[] publishing = [.. registries.Where(r => r.Projects.Any(p => string.Equals(p.Name, project, StringComparison.Ordinal)))];
        if (publishing.Length != 1)
        {
            refusal = Refused(publishing.Length == 0
                ? "no machine publishes " + project
                : $"more than one machine publishes {project}: {string.Join(", ", publishing.Select(r => r.Machine.Value).Order(StringComparer.Ordinal))}");
            return null;
        }

        RegistryDocument registry = publishing[0];
        bool work = _configuration.Supervision.WorkMachines.Contains(registry.Machine);
        refusal = MemoryRequest.WorkSignalsDisagree(registry, work)
            ? Refused(MemoryRequest.SignalsDisagree)
            : !registry.Capabilities.Contains(RegistryDocument.ProblemsCapability, StringComparer.Ordinal)
                ? Refused($"upgrade {registry.Machine.Value} first")
                : null;
        return refusal is null ? new ProblemTarget(registry.Machine, work) : null;
    }

    /// <summary>Step 6: the usage that depends on the target's kind; a work target takes only a title, any other a problem text.</summary>
    public static ProblemRefusal? CheckTargetUsage(ProblemSubmission submission, ProblemTarget target)
    {
        ArgumentNullException.ThrowIfNull(submission);
        ArgumentNullException.ThrowIfNull(target);
        if (target.Work && submission.TextGiven)
        {
            return Usage($"a work problem carries only a title; paste the detail on {target.Machine.Value} with zyggy problem detail <id>");
        }

        if (target.Work && string.IsNullOrWhiteSpace(submission.Title))
        {
            return Usage("a work problem needs --title");
        }

        return !target.Work && !submission.TextGiven ? Usage("give the problem as a file or - for standard input") : null;
    }

    /// <summary>Step 7 and the job: the patterns and size, then the request — signed later by <see cref="JobSubmitter"/>.</summary>
    /// <param name="submission">The options.</param>
    /// <param name="target">The routed target.</param>
    /// <param name="text">The problem text (a non-work target), or <see langword="null"/> (a work target).</param>
    /// <param name="request">The job request when every check passes.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public ProblemRefusal? Build(ProblemSubmission submission, ProblemTarget target, string? text, out JobRequest? request)
    {
        ArgumentNullException.ThrowIfNull(submission);
        ArgumentNullException.ThrowIfNull(target);
        request = null;
        string normalised = (text ?? string.Empty).TrimStart('﻿').Replace("\r\n", "\n", StringComparison.Ordinal);
        string? title = Title(submission.Title ?? normalised);
        if (title is not null && _patterns.TryMatch(title, out string titleSecret))
        {
            return Pattern("title matches secret pattern " + titleSecret);
        }

        if (title is not null && ContactDetailPatterns.Contains(title))
        {
            return Pattern("title matches a contact-detail pattern");
        }

        if (!target.Work)
        {
            if (Utf8.GetByteCount(normalised.TrimEnd('\n') + "\n") > JobRequest.MaxBodyBytes)
            {
                return Pattern("body is longer than 64 KiB");
            }

            if (_patterns.TryMatchAnyLine(normalised, out string bodySecret))
            {
                return Pattern("body matches secret pattern " + bodySecret);
            }
        }

        if (title is null)
        {
            return Usage("the problem has no line to use as its title; give --title");
        }

        IReadOnlyList<string> tools = target.Work ? WorkToolSet : _configuration.ProblemsAllowedTools;
        JobRequestError? error = JobRequest.TryCreate(target.Machine.Value, submission.Project, submission.Agent, submission.TimeoutMinutes, tools, null, target.Work ? title : normalised, out JobRequest? created);
        if (error is not null)
        {
            return new ProblemRefusal(ProblemRefusalKind.Usage, error.Field, error.Detail);
        }

        request = created! with { Kind = JobKind.Problem, Worktree = true, Description = title, MaxTurns = submission.MaxTurns };
        return null;
    }

    /// <summary>The title: its first non-blank line, trimmed and cut to the description limit; <see langword="null"/> when there is none.</summary>
    private static string? Title(string text)
    {
        string? line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        if (line is null)
        {
            return null;
        }

        line = new string([.. line.Where(c => !char.IsControl(c))]);
        Rune[] runes = [.. line.EnumerateRunes()];
        return runes.Length <= JobBranchRules.MaxDescriptionLength ? line : string.Concat(runes.Take(JobBranchRules.MaxDescriptionLength).Select(r => r.ToString())).TrimEnd();
    }

    private static ProblemRefusal Refused(string detail) => new(ProblemRefusalKind.Refused, null, detail);

    private static ProblemRefusal Usage(string detail) => new(ProblemRefusalKind.Usage, "problem", detail);

    private static ProblemRefusal Pattern(string detail) => new(ProblemRefusalKind.Pattern, null, detail);
}
