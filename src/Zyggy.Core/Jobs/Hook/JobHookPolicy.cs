using System.Text.Json;
using System.Text.RegularExpressions;

namespace Zyggy.Core.Jobs.Hook;

/// <summary>
/// The job hook's three checks, in order (spec 15 Behavior "The job hook"): the call matches an <c>allowed_tools</c> rule (a shell
/// pattern rule only when the command is simple, <see cref="ShellCommand.WhyNotSimple"/>); a file-tool write stays inside the run
/// directory and out of every <c>.git/</c>, <c>.claude/settings*.json</c> and <c>.claude/hooks/</c> in it, at any depth, under any
/// spelling; a shell command names no network program, however it is quoted, unless the part naming it matches a rule for that program.
/// With a read root (deliverable 18) a fourth check follows the first: a file-tool read, and a shell command naming a path, stay
/// inside the listed folders and files.
/// </summary>
internal sealed class JobHookPolicy
{
    private static readonly string[] NetworkPrograms = ["curl", "wget", "Invoke-WebRequest", "iwr", "Invoke-RestMethod", "irm"];

    private readonly string _root;
    private readonly IReadOnlyList<ToolRule> _rules;
    private readonly bool _ignoreCase;
    private readonly StringComparison _pathComparison;
    private readonly Regex _protected;
    private readonly IReadOnlyList<string> _readRoots;
    private readonly bool _workMail;
    private readonly bool _mailJob;

    /// <param name="root">The run directory: the worktree for a worktree job, else the project folder; absolute.</param>
    /// <param name="rules">The effective <c>allowed_tools</c>.</param>
    /// <param name="ignoreCase">Whether paths compare without case (Windows, macOS).</param>
    /// <param name="readRoots">The read roots (deliverable 18): absolute folders or files; empty or <see langword="null"/> leaves reads unrestricted.</param>
    /// <param name="workMail">
    /// Whether the job runs on a work machine (<c>outlook.enabled</c>, the runner's <c>--work-mail</c>, spec 58 decision B): only there does
    /// the hook refuse every command that names an outlook action, and, in a job that is not a mail job (its rules name no
    /// <c>zyggy outlook</c>, <see cref="Outlook.WorkMailToolMix.IsMailJob"/>), every <c>zyggy outlook</c> call. Elsewhere <c>zyggy</c>
    /// itself refuses every send and move from a job.
    /// </param>
    public JobHookPolicy(string root, IEnumerable<string> rules, bool ignoreCase, IEnumerable<string>? readRoots = null, bool workMail = false)
    {
        _workMail = workMail;
        var ruleList = rules.ToList();
        rules = ruleList;
        _mailJob = Outlook.WorkMailToolMix.IsMailJob(ruleList);
        _readRoots = [.. (readRoots ?? []).Select(r => Path.TrimEndingDirectorySeparator(Path.GetFullPath(r)))];
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _rules = [.. rules.Select(ToolRule.Parse).OfType<ToolRule>()];
        _ignoreCase = ignoreCase;
        _pathComparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        _protected = new Regex(
            @"(^|/)(\.git(/.*)?|\.claude/settings[^/]*\.json|\.claude/hooks(/.*)?)$",
            RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None),
            TimeSpan.FromSeconds(1));
    }

    /// <summary>Decides one tool call.</summary>
    /// <param name="tool">The input's <c>tool_name</c>.</param>
    /// <param name="input">The input's <c>tool_input</c> object.</param>
    /// <param name="cwd">The input's <c>cwd</c>; relative paths resolve against it, else against the run directory.</param>
    public HookDecision Decide(string tool, JsonElement input, string? cwd)
    {
        // Spec 62 Q8 (AC-13): a session tool acts only on the session's own state; it passes without a rule. Every other tool no rule
        // names is still refused below.
        if (JobToolSet.IsSessionTool(tool))
        {
            return HookDecision.Allow;
        }

        var shell = tool is "Bash" or "PowerShell";
        var command = shell ? Text(input, "command") ?? string.Empty : string.Empty;
        var path = PathOf(tool, input);

        // Spec 58 slice 7 (AC-11): on a work machine a send or a move of work mail never runs in a job, whatever the job's allowed_tools
        // say, however the command is quoted, escaped or assembled, or what it does to its environment first (verify
        // 01M81R40G1YGA46142HYTV5H7T: any command naming outlook with a write verb, or with a construct that can build one). Decision B
        // narrows the check to work machines (--work-mail), so jobs elsewhere may name outlook send or move in a test filter or a commit
        // message; on every machine the outlook tools refuse a send or a move from a job.
        if (shell && _workMail && (Outlook.OutlookShellCall.ActionNamed(command) is not null || Outlook.OutlookShellCall.MayWriteOutlook(command)))
        {
            return HookDecision.Deny(HookDecision.OutlookActionRule, command);
        }

        // Owner correction 2026-11-23: on a work machine a job that is not a mail job (its rules name no zyggy outlook) never reads
        // work mail, however generic its rules (bare Bash, Bash(zyggy *)); the runner gives it no work mail marker either.
        if (shell && _workMail && !_mailJob && Outlook.OutlookShellCall.CallsOutlook(command))
        {
            return HookDecision.Deny(HookDecision.OutlookReadRule, command);
        }

        // Spec 70, BR-10: a step's extra jobs are the owner's to give; no run reaches the verb, whatever its rules say.
        if (shell && ShellCommand.RunsMandateExtend(command))
        {
            return HookDecision.Deny(HookDecision.MandateExtendRule, command);
        }

        // A pattern rule vouches only for a simple command; one that is not simple is matched, and scanned, as a whole.
        var notSimple = shell ? ShellCommand.WhyNotSimple(command, ShellCommand.DialectOf(tool)) : null;
        IReadOnlyList<string> parts = !shell ? [] : notSimple is null ? ShellCommand.Parts(command) : [command];

        if (!Allowed(tool, input, parts, notSimple is not null, path, cwd))
        {
            var detail = !shell ? path ?? tool : notSimple is null ? command : $"not a simple command ({notSimple}): {command}";
            return HookDecision.Deny(HookDecision.NotAllowedRule, detail);
        }

        if (_readRoots.Count > 0 && ReadOutside(tool, input, shell, command, notSimple, parts, path, cwd) is { } outside)
        {
            return HookDecision.Deny(HookDecision.ReadOutsideRule, outside);
        }

        if (tool is "Write" or "Edit" or "MultiEdit" or "NotebookEdit" && !WritableInside(path, cwd))
        {
            return HookDecision.Deny(HookDecision.WriteOutsideRule, path ?? "no path");
        }

        if (shell && NetworkProgramIn(tool, parts))
        {
            return HookDecision.Deny(HookDecision.NetworkRule, command);
        }

        return HookDecision.Allow;
    }

    private static string? Text(JsonElement input, string name) =>
        input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string? PathOf(string tool, JsonElement input) => tool switch
    {
        "NotebookEdit" => Text(input, "notebook_path"),
        "Glob" or "Grep" => Text(input, "path"),
        _ => Text(input, "file_path"),
    };

    private bool Allowed(string tool, JsonElement input, IReadOnlyList<string> parts, bool notSimple, string? path, string? cwd)
    {
        var named = _rules.Where(r => r.Names(tool)).ToList();
        if (named.Count == 0)
        {
            return false;
        }

        if (named.Exists(r => r.Specifier is null))
        {
            return true;
        }

        switch (tool)
        {
            case "Bash" or "PowerShell":
                return notSimple
                    ? named.Exists(r => r.Specifier == "*")
                    : parts.Count > 0 && parts.All(part => named.Exists(r => r.MatchesCommand(part)));
            case "Edit" or "Write":
                // Spec 64 final review: a write is judged where it lands too. A link on the way (a symlinked artifacts/ on the branch) must
                // lead to a place a rule names; a place outside the run directory or protected is left to the write check below.
                return Relative(path, cwd) is { } written && named.Exists(r => r.MatchesPath(written, _ignoreCase))
                    && (RealRelative(path, cwd) is not { } landed || _protected.IsMatch(landed) || named.Exists(r => r.MatchesPath(landed, _ignoreCase)));
            case "Read" or "Glob" or "Grep":
                return Relative(path, cwd) is { } relative && named.Exists(r => r.MatchesPath(relative, _ignoreCase));
            case "WebFetch":
                return Text(input, "url") is { } url && named.Exists(r => r.MatchesUrl(url));
            default:
                return false;
        }
    }

    // The path relative to the run directory with forward slashes ("" for the directory itself); null when it lies outside.
    private string? Relative(string? path, string? cwd) =>
        Full(path ?? string.Empty, cwd) is { } full ? RelativeTo(full, _root) : null;

    // Where a write lands: the path with every link on the way resolved, relative to the run directory as resolved the same way; null
    // when it lands outside, or a link cannot be read.
    private string? RealRelative(string? path, string? cwd) =>
        Full(path ?? string.Empty, cwd) is { } full && RealPath(full, 0) is { } real && RealPath(_root, 0) is { } root ? RelativeTo(real, root) : null;

    private string? RelativeTo(string full, string root)
    {
        if (string.Equals(full, root, _pathComparison))
        {
            return string.Empty;
        }

        var prefix = root + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, _pathComparison) ? full[prefix.Length..].Replace('\\', '/') : null;
    }

    // The path with every link (symbolic link or junction) among its parts resolved to where it finally leads; parts that do not exist
    // yet are kept as written. Null when a link cannot be read or the links nest too deep.
    private static string? RealPath(string full, int depth)
    {
        if (depth > 40)
        {
            return null;
        }

        try
        {
            var root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root))
            {
                return full;
            }

            var current = root;
            foreach (var segment in full[root.Length..].Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Join(current, segment);
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (info.LinkTarget is null)
                {
                    continue;
                }

                if (info.ResolveLinkTarget(returnFinalTarget: true) is not { } target || RealPath(Path.TrimEndingDirectorySeparator(Path.GetFullPath(target.FullName)), depth + 1) is not { } resolved)
                {
                    return null;
                }

                current = resolved;
            }

            return Path.TrimEndingDirectorySeparator(current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private string? Full(string path, string? cwd)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path, cwd is { Length: > 0 } && Path.IsPathFullyQualified(cwd) ? cwd : _root));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    // Deliverable 18, the read root: what the call would read outside every root, or null when it stays inside. A file-tool read
    // is judged by its path (a search without one reads the run directory). A shell command is judged word by word: an argument is
    // a path when it has no blank and holds a path separator or starts with '~' or '.', or when it exists on disk; a command that
    // is not simple cannot be read and is refused whole. Links are not followed here (the write rule follows them, spec 64 final review).
    private string? ReadOutside(string tool, JsonElement input, bool shell, string command, string? notSimple, IReadOnlyList<string> parts, string? path, string? cwd)
    {
        if (tool is "Read" or "Grep" or "Glob" or "NotebookRead")
        {
            var target = path ?? (tool == "Read" ? null : ".");
            if (target is null || !InsideReadRoot(Full(target, cwd)))
            {
                return path ?? "no path";
            }

            // A search pattern is part of what is read: one that climbs out of its folder, or names another place, is refused.
            foreach (var name in new[] { "pattern", "glob" })
            {
                if (tool != "Read" && !(tool == "Grep" && name == "pattern") && Text(input, name) is { } pattern && LeavesItsFolder(pattern))
                {
                    return pattern;
                }
            }

            return null;
        }

        if (!shell)
        {
            return null;
        }

        if (notSimple is not null)
        {
            return $"not a simple command ({notSimple}): {command}";
        }

        foreach (var part in parts)
        {
            foreach (var (word, blank, quoted) in ShellCommand.Words(part).Skip(1))
            {
                // An option's value: --file=<path>.
                var equals = word.StartsWith('-') ? word.IndexOf('=', StringComparison.Ordinal) : -1;
                var candidate = equals >= 0 ? word[(equals + 1)..] : word;
                if (candidate.Length == 0 || (!quoted && ShellCommand.HarmlessRedirects.Contains(word, StringComparer.Ordinal)))
                {
                    // An unquoted harmless redirect (spec 59 slice 8) reads nothing: /dev/null is no path to check. A quoted one
                    // ("2>/dev/null") is an ordinary argument the program reads, judged as a path like any other (slice 9 repair).
                    continue;
                }

                // A quoted sentence with blanks is text, unless it exists on disk: then it is a path with blanks in it.
                // A UNC path (\\server\share\file) names another machine's share: rooted on every system, never under the run directory.
                var full = candidate.StartsWith('~') ? null
                    : candidate.StartsWith(@"\\", StringComparison.Ordinal) ? Full(candidate.Replace('\\', Path.DirectorySeparatorChar), cwd)
                    : Full(candidate, cwd);
                var shaped = !blank
                    && (candidate.Contains('/', StringComparison.Ordinal) || candidate.Contains('\\', StringComparison.Ordinal) || candidate[0] is '~' or '.');
                if ((shaped || (full is not null && (File.Exists(full) || Directory.Exists(full)))) && !InsideReadRoot(full))
                {
                    return command;
                }
            }
        }

        return null;
    }

    private static bool LeavesItsFolder(string pattern) =>
        pattern.Split('/', '\\').Contains("..") || pattern.StartsWith('~') || Path.IsPathRooted(pattern);

    private bool InsideReadRoot(string? full) =>
        full is not null && _readRoots.Any(root =>
            string.Equals(full, root, _pathComparison) || full.StartsWith(root + Path.DirectorySeparatorChar, _pathComparison));

    private bool WritableInside(string? path, string? cwd)
    {
        if (path is not { Length: > 0 } || Relative(path, cwd) is not { Length: > 0 } relative)
        {
            return false;
        }

        // A colon names an alternate stream on Windows ("settings.json::$DATA", ".git::$INDEX_ALLOCATION"), and a segment ending in a
        // dot or a space is trimmed there to another name (".git /config"): both would reach a protected file under another spelling.
        // Refused on every system, for one rule.
        if (relative.Contains(':', StringComparison.Ordinal)
            || path.Split('/', '\\').Any(segment => segment is not ("." or "..") && (segment.EndsWith('.') || segment.EndsWith(' '))))
        {
            return false;
        }

        // Spec 64 final review: links are followed for a write; where it lands must be inside the run directory and not protected either.
        return !_protected.IsMatch(relative) && RealRelative(path, cwd) is { Length: > 0 } landed && !_protected.IsMatch(landed);
    }

    // A part names a network program unless that part itself matches a rule of this tool whose pattern starts with the program.
    private bool NetworkProgramIn(string tool, IReadOnlyList<string> parts) =>
        parts.Any(part => NetworkPrograms.Any(program =>
            ShellCommand.NamesProgram(part, program)
            && !_rules.Any(r => r.Names(tool) && r.Specifier is { } s && ShellCommand.StartsWithWord(s, program) && r.MatchesCommand(part))));
}
