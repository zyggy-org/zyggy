// fake-claude: stands in for the `claude` CLI in integration tests (tools/fake-claude/README.md).
// 0. `auth status` (spec 07): answer from ZYGGY_FAKE_CLAUDE_AUTH and exit — no capture, no scenario.
// 1. argument capture (optional) → 2. stdin capture (optional) → 2a. tool calls through PreToolUse hooks (optional) → 2b. file edits (optional) → 2c. commit (optional) → 2d. git commands (optional) → 3. delay (optional) → 4. resolve scenario
// → 5. stream its bytes unchanged → 5b. linger (optional, the "partial output then hang" case) → 6. exit (ZYGGY_FAKE_CLAUDE_EXIT, default 0).
// Arguments are never parsed or validated, except the two words `auth status` and, for tool calls, the JSON of `--settings`; stdin is read only when ZYGGY_FAKE_CLAUDE_STDIN_CAPTURE is set.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

if (args is ["auth", "status", ..])
{
    var auth = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_AUTH");
    switch (auth)
    {
        case null or "" or "1":
            Console.Out.WriteLine("logged in");
            return 0;
        case "0":
            Console.Out.WriteLine("not logged in");
            return 1;
        default:
            Console.Error.WriteLine($"fake-claude: invalid ZYGGY_FAKE_CLAUDE_AUTH '{auth}'");
            return 5;
    }
}

if (!TryReadInt("ZYGGY_FAKE_CLAUDE_DELAY_MS", min: 0, out var delayMs)
    || !TryReadInt("ZYGGY_FAKE_CLAUDE_LINGER_MS", min: 0, out var lingerMs)
    || !TryReadInt("ZYGGY_FAKE_CLAUDE_EXIT", min: 0, out var exitCode))
{
    return 5;
}

var capturePath = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_CAPTURE");
if (!string.IsNullOrEmpty(capturePath))
{
    try
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        using var capture = new FileStream(capturePath, FileMode.Create, FileAccess.Write, FileShare.None);
        WriteRecord(capture, utf8, Environment.CurrentDirectory);
        foreach (var arg in args)
        {
            WriteRecord(capture, utf8, arg);
        }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"fake-claude: cannot write capture '{capturePath}': {ex.Message}");
        return 4;
    }
}

var stdinCapturePath = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_STDIN_CAPTURE");
if (!string.IsNullOrEmpty(stdinCapturePath))
{
    try
    {
        using var stdin = Console.OpenStandardInput();
        using var capture = new FileStream(stdinCapturePath, FileMode.Create, FileAccess.Write, FileShare.None);
        stdin.CopyTo(capture);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"fake-claude: cannot write stdin capture '{stdinCapturePath}': {ex.Message}");
        return 4;
    }
}

// 2a. tool calls (spec 15): each scripted call goes through the PreToolUse command hooks of --settings, as Claude Code does.
var toolCallsText = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_TOOL_CALLS");
if (!string.IsNullOrEmpty(toolCallsText))
{
    var toolLog = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_TOOL_LOG");

    // Spec 67 slice 2: what each hook wrote on stderr, the text Claude Code hands the model with a refusal, kept for the test.
    var hookLog = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_HOOK_LOG");
    var hooks = PreToolUseHooks(args);

    // Spec 18: what the allowed Read calls of this run returned, so a later `run` argument can carry it ("{read}") — the model
    // passing on what it read. A blocked Read adds nothing.
    var readTexts = new List<string>();
    foreach (var call in toolCallsText.Split('\n', StringSplitOptions.RemoveEmptyEntries))
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(call);
        }
        catch (JsonException)
        {
            node = null;
        }

        if (node?["tool_name"]?.GetValue<string>() is not { } toolName || node["tool_input"] is not JsonObject toolInput)
        {
            Console.Error.WriteLine($"fake-claude: invalid ZYGGY_FAKE_CLAUDE_TOOL_CALLS line '{call}'");
            return 5;
        }

        var input = new JsonObject
        {
            ["hook_event_name"] = "PreToolUse",
            ["tool_name"] = toolName,
            ["tool_input"] = toolInput.DeepClone(),
            ["cwd"] = Environment.CurrentDirectory,
        }.ToJsonString();

        // Claude Code: exit 2 blocks the call; any other exit, or a hook that cannot start, is a non-blocking error and the call proceeds.
        var blocked = hooks.Any(h => RunHook(h.Command, h.Args, input, hookLog) == 2);
        if (!blocked && toolName == "Write"
            && toolInput["file_path"]?.GetValue<string>() is { } filePath)
        {
            var target = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, filePath));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, toolInput["content"]?.GetValue<string>() ?? string.Empty, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        if (!blocked && toolName == "Read"
            && toolInput["file_path"]?.GetValue<string>() is { } readPath
            && File.Exists(Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, readPath))))
        {
            var readText = File.ReadAllText(Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, readPath)));
            readTexts.Add(readText.ReplaceLineEndings(" ").Trim());

            // Spec 64 slice 5: what the run found when it read, kept for the test (the worktree is gone once the run ends).
            if (Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_READ_LOG") is { Length: > 0 } readLog)
            {
                File.AppendAllText(readLog, "== " + readPath + "\n" + readText);
            }
        }

        // The hook's verdict is logged before a verb runs: the verb's own effect (a decision on the bus) is what a test waits for,
        // and the host it then stops kills this run; a line written after the verb could be lost in that gap, which load widens.
        if (!string.IsNullOrEmpty(toolLog))
        {
            File.AppendAllText(toolLog, (blocked ? "blocked " : "allowed ") + toolName + "\n");
        }

        // Spec 18: an allowed call that carries "run" starts the zyggy binary of ZYGGY_FAKE_CLAUDE_ZYGGY with those arguments and
        // waits for it — the model running a `zyggy` verb through its shell tool. The verb's exit code is not the fake's concern.
        if (!blocked && node["run"] is JsonArray run)
        {
            var zyggy = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_ZYGGY");
            if (string.IsNullOrEmpty(zyggy) || run.Any(a => a is null || a.GetValueKind() != JsonValueKind.String))
            {
                Console.Error.WriteLine($"fake-claude: invalid ZYGGY_FAKE_CLAUDE_TOOL_CALLS line '{call}'");
                return 5;
            }

            RunZyggy(zyggy, [.. run.Select(a => a!.GetValue<string>().Replace("{read}", string.Join(" ", readTexts), StringComparison.Ordinal))]);
        }
    }
}

// 2b. edits (spec 16): the model changing files in its working directory, before the delay ("writes a file then hangs").
var editsText = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_EDITS");
if (!string.IsNullOrEmpty(editsText))
{
    if (!TryParseEdits(editsText, Environment.CurrentDirectory, out var edits))
    {
        Console.Error.WriteLine($"fake-claude: invalid ZYGGY_FAKE_CLAUDE_EDITS '{editsText.ReplaceLineEndings(" | ")}'");
        return 5;
    }

    foreach (var (path, content) in edits)
    {
        if (content is null)
        {
            File.Delete(path);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }
}

// 2c. commit (spec 64 slice 5): the model committing in its working directory directly, past every hook (git add -A, git commit).
var commitMessage = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_COMMIT");
if (!string.IsNullOrEmpty(commitMessage))
{
    foreach (string[] gitArgs in (string[][])[["add", "-A"], ["-c", "user.name=fake-claude", "-c", "user.email=fake-claude@example.invalid", "-c", "commit.gpgsign=false", "commit", "-q", "--no-verify", "-m", commitMessage]])
    {
        var (commitExit, commitError) = RunGit([.. gitArgs]);
        if (commitExit != 0)
        {
            Console.Error.WriteLine($"fake-claude: invalid ZYGGY_FAKE_CLAUDE_COMMIT '{commitMessage}': git {(gitArgs[0] == "add" ? "add" : "commit")}: {(commitExit == -1 ? "did not start: " : string.Empty)}{commitError.Trim()}");
            return 5;
        }
    }
}

// 2d. git (spec 62 slice 2): the model running git in its working directory after its edits — committing, switching branch.
var gitText = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_GIT");
if (!string.IsNullOrEmpty(gitText))
{
    foreach (var line in gitText.Split('\n', StringSplitOptions.RemoveEmptyEntries))
    {
        var (gitExit, gitError) = RunGit([.. line.Split('\t')]);
        if (gitExit != 0)
        {
            Console.Error.WriteLine($"fake-claude: git {line.Replace('\t', ' ')} exit {gitExit}: {gitError.Trim()}");
            return 6;
        }
    }
}

if (delayMs > 0)
{
    Thread.Sleep(delayMs);
}

var scenario = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_SCENARIO");
if (string.IsNullOrEmpty(scenario))
{
    scenario = "done";
}

// A test that materialises a scenario (today's date in it) points here instead of the executable's own scenarios/ folder.
var scenarioDirectory = Environment.GetEnvironmentVariable("ZYGGY_FAKE_CLAUDE_SCENARIO_DIR");
var scenarioPath = Path.Combine(
    string.IsNullOrEmpty(scenarioDirectory) ? Path.Combine(AppContext.BaseDirectory, "scenarios") : scenarioDirectory,
    $"{scenario}.jsonl");
if (!File.Exists(scenarioPath))
{
    Console.Error.WriteLine($"fake-claude: unknown scenario '{scenario}'");
    return 3;
}

using (var input = File.OpenRead(scenarioPath))
using (var stdout = Console.OpenStandardOutput())
{
    input.CopyTo(stdout);
    stdout.Flush();
}

if (lingerMs > 0)
{
    Thread.Sleep(lingerMs);
}

return exitCode;

static void WriteRecord(Stream stream, Encoding encoding, string value)
{
    stream.Write(encoding.GetBytes(value));
    stream.WriteByte(0);
}

// One entry per line: "+<relative path>\t<content>" writes, "-<relative path>" deletes. Every path must stay inside the
// working directory; one bad entry refuses all of them, so nothing is half applied.
static bool TryParseEdits(string text, string root, out List<(string Path, string? Content)> edits)
{
    edits = [];
    var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
    foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
    {
        var tab = line.IndexOf('\t', StringComparison.Ordinal);
        var (kind, relative, content) = line[0] switch
        {
            '+' when tab > 1 => ('+', line[1..tab], line[(tab + 1)..]),
            '-' when line.Length > 1 => ('-', line[1..], (string?)null),
            _ => ('?', string.Empty, null),
        };
        if (kind == '?' || Path.IsPathRooted(relative))
        {
            return false;
        }

        var full = Path.GetFullPath(Path.Combine(root, relative));
        if (!full.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        edits.Add((full, content));
    }

    return true;
}

// Every "type":"command" hook under hooks.PreToolUse of each --settings argument (a JSON text; a file path is not read).
static List<(string Command, List<string> Args)> PreToolUseHooks(string[] args)
{
    var hooks = new List<(string, List<string>)>();
    for (var i = 0; i + 1 < args.Length; i++)
    {
        if (args[i] != "--settings" || !args[i + 1].TrimStart().StartsWith('{'))
        {
            continue;
        }

        if (JsonNode.Parse(args[i + 1])?["hooks"]?["PreToolUse"] is not JsonArray groups)
        {
            continue;
        }

        foreach (var hook in groups.SelectMany(g => g?["hooks"]?.AsArray() ?? []))
        {
            if (hook?["type"]?.GetValue<string>() == "command" && hook["command"]?.GetValue<string>() is { } command)
            {
                var hookArgs = hook["args"]?.AsArray().Select(a => a!.GetValue<string>()).ToList() ?? [];
                hooks.Add((command, hookArgs));
            }
        }
    }

    return hooks;
}

static int RunHook(string command, List<string> hookArgs, string input, string? hookLog)
{
    var info = new ProcessStartInfo(command)
    {
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    foreach (var arg in hookArgs)
    {
        info.ArgumentList.Add(arg);
    }

    try
    {
        using var process = Process.Start(info)!;
        process.StandardInput.Write(input);
        process.StandardInput.Close();
        var stderr = process.StandardError.ReadToEndAsync();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Console.Error.Write(stderr.Result);
        if (!string.IsNullOrEmpty(hookLog))
        {
            File.AppendAllText(hookLog, stderr.Result);
        }

        return process.ExitCode;
    }
    catch (System.ComponentModel.Win32Exception)
    {
        return -1;
    }
}

// The zyggy verb of a scripted call: the fake's own environment and working directory, output passed to stderr.
static void RunZyggy(string zyggy, List<string> zyggyArgs)
{
    var info = new ProcessStartInfo(zyggy)
    {
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    foreach (var arg in zyggyArgs)
    {
        info.ArgumentList.Add(arg);
    }

    try
    {
        using var process = Process.Start(info)!;
        process.StandardInput.Close();
        var stderr = process.StandardError.ReadToEndAsync();
        var stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Console.Error.Write(stdout);
        Console.Error.Write(stderr.Result);
        Console.Error.WriteLine($"fake-claude: zyggy {zyggyArgs.FirstOrDefault()} exit {process.ExitCode}");
    }
    catch (System.ComponentModel.Win32Exception ex)
    {
        Console.Error.WriteLine($"fake-claude: zyggy did not start: {ex.Message}");
    }
}

// One scripted git command in the fake's own working directory and environment; git's exit code and stderr (-1 when it did not start).
static (int Exit, string Error) RunGit(List<string> gitArgs)
{
    var info = new ProcessStartInfo("git")
    {
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    foreach (var arg in gitArgs)
    {
        info.ArgumentList.Add(arg);
    }

    try
    {
        using var process = Process.Start(info)!;
        process.StandardInput.Close();
        var stderr = process.StandardError.ReadToEndAsync();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, stderr.Result);
    }
    catch (System.ComponentModel.Win32Exception ex)
    {
        return (-1, ex.Message);
    }
}

static bool TryReadInt(string name, int min, out int value)
{
    var text = Environment.GetEnvironmentVariable(name);
    value = 0;
    if (string.IsNullOrEmpty(text))
    {
        return true;
    }

    if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= min)
    {
        return true;
    }

    Console.Error.WriteLine($"fake-claude: invalid {name} '{text}'");
    return false;
}
