# Spec: Job sessions get the MCP servers their rules name

## Status

- 2026-12-09: branch `spec/66-job-mcp-servers` from `origin/main` (2396ab9). Branch name set by the job's TASK (`spec/<n>-…`), not the project's `feature/<NN>-…` default (Q5).
- 2026-12-09: investigation done (job 01M9E9HT2FXBQYFX8P6GSR79W6, unattended, owner's request of 2026-12-09).
- 2026-12-09: spec written. Not approved. Critic run (one pass, NOT READY with 6 blocking findings); all six worked in: B1 where a worktree job's `.mcp.json` is read (after the worktree, failure finishes it as a failed run), B2 a real clean-up of a killed run's configuration file, B3 the `--tools` question settled by an owner-run probe before slice 2, B4 the exact rule texts that fail a job early, B5 slice 3 narrowed to sources with stated formats and gated on an owner sample, B6 slice 2 split in two. Improvements I1–I7 and I9 taken; I8 (line numbers in Findings) kept only for the root cause, which the TASK asks for.
- Before slice 2: the owner runs the `--tools` probe (Q1) and records its outcome here. Before slice 3: the owner gives the plugin file sample (Q6).

## Goal

The gap: a job whose `allowed_tools` name an MCP server (for example `mcp__playwright__*` or `mcp__plugin_playwright_playwright__*`) starts with no MCP server at all, so the work it was sent for (a browser check, a project tool) cannot be done, and nothing in the report or the node's log says why. Spec 62 promised the opposite: "no MCP server unless a rule names an `mcp__` tool". After this fix, a job gets exactly the servers its rules name, found where Claude Code itself would find them; a job that names a server that exists nowhere, or writes an MCP rule the node does not understand, fails at once with a line that says so; and the node's log shows the full `claude` command line of every run, so the next such problem is seen without a diagnosis job.

## Findings

- **Reference feature**: spec 62 slice 7 (offered tool set, Q9 `--strict-mcp-config`) is closer than the discovery registry: same runner, same hook, same integration test shape (a round trip in `tests/Zyggy.Integration/Jobs/` with `tools/fake-claude` capturing the argv). Secondary precedent: spec 36's m365 run, which already writes a reduced MCP configuration and loads it with `--strict-mcp-config --mcp-config` (`RunMcpConfig`).
- **The evidence** (home laptop, zyggy 0.32.0, Claude Code 2.1.318, diagnosis job 01M9E7SPBWEC7JGAVME3B06SM4, given in the TASK, not re-run here): jobs whose rules were `mcp__playwright__*` and `mcp__plugin_playwright_playwright__*` started with `"mcp_servers":[]` in the stream-json init line and no `mcp__` tool; the plugin `playwright@claude-plugins-official` was enabled at user level and listed as loaded in the same init line; the project had no `.mcp.json`; the node does not log the `claude` command line; `claude` is not on the job shell's `PATH`.
- **How the argv is built today** (read in the code at 2396ab9):
  - `JobRunner` builds the job's `ModelRunRequest`: `AllowedTools` = the job's rules (or `claude.defaultAllowedTools`); `Tools` = `JobToolSet.Offered(rules)` when there are rules; `Isolation` = `NoMcp` when there are rules and `JobToolSet.NamesMcp(rules)` is false, else `None`; `PreToolUseHook` = `zyggy hook pre-tool-use --root … --blocked-file … --allow <rule>…`; `McpConfig` is never set.
  - `ClaudeArguments.Build` turns that into `-p --output-format stream-json --verbose --permission-mode auto --permission-prompts none --no-session-persistence --max-turns <n>`, then `--tools <list>`, `--allowedTools <rules>`, for `NoMcp` `--strict-mcp-config --disallowedTools mcp__*`, `--settings <json with the PreToolUse hook>`, and `--strict-mcp-config --mcp-config <file>` only when the request names an MCP configuration (it throws if that comes with `NoMcp`). No `--setting-sources` flag is ever passed, so user, project and local settings all load (that is why the plugin shows as loaded).
  - `JobToolSet.Offered` drops every `mcp__` rule from `--tools`, on spec 62's finding that `--tools` limits built-in tools only.
- **Root cause** (read in the code): `ToolRule.Parse` accepts only `^(?<tool>[A-Za-z0-9_\-]+)(\((?<spec>.*)\))?$` (`src/Zyggy.Core/Jobs/Hook/ToolRule.cs:113`). A rule with a `*` in the tool name — `mcp__playwright__*`, the form Claude Code accepts for "every tool of a server" — does not match, so it parses to `null` ("malformed, allows nothing"). `JobToolSet.NamesMcp` (`src/Zyggy.Core/Jobs/Hook/JobToolSet.cs:23-24`) therefore sees no MCP rule, `src/Zyggy.Core/Jobs/JobRunner.cs:380` sets `ModelSessionIsolation.NoMcp`, and `src/Zyggy.Core/Models/ClaudeArguments.cs:77-80` adds `--strict-mcp-config --disallowedTools mcp__*`. `--strict-mcp-config` with no `--mcp-config` loads no server at all (plugin servers included, hence `mcp_servers: []` with the plugin loaded), and `--disallowedTools mcp__*` would remove any that did load. The same null parse makes the job's hook (`JobHookPolicy`, rules parsed in its constructor, matched in `Allowed`) refuse every call to such a server's tools: even a loaded server would have been unusable.
- **Second defect, same area** (read in the code): when a rule does parse as MCP (the bare form `mcp__playwright`, or one tool `mcp__playwright__browser_navigate`), `Isolation` is `None`: no `--strict-mcp-config`, so every server of the project's `.mcp.json`, the user's config, every enabled plugin and the claude.ai connectors loads and is offered, not only the named one. Their calls are refused by the hook, but they are offered, start processes and cost context. That contradicts "nothing else is added".
- **The hook already sees MCP calls**: the job's `PreToolUse` hook is one command hook with no matcher, so every tool call, MCP included, passes through it; `ToolRule.Names` already treats a bare `mcp__<server>` rule as naming each `mcp__<server>__<tool>`.
- **Order in the runner** (read in `JobRunner`): the hook self-test ("hook unavailable") runs before the project lock; then the lock is taken; then a worktree job's worktree is prepared (`WorktreeRun.PrepareAsync`); then the request is built and the model runs; after the run, `FinishAsync` finishes the worktree with the run's status (a failed run's work is committed on `zyggy/<id>` only, a clean worktree is removed). A worktree job's `.mcp.json` therefore exists only after the worktree is prepared.
- **Clean-up today** (read in the code): `JobRunner.SweepTranscripts` runs once per job and deletes `*.jsonl` and `*.blocked` in `<nodeDir>/runs/<tenant>/` older than the transcript retention (30 days). The listener's leftover clean-up (`BusListener.CleanLeftoversAsync` → `LeftoverWorktrees.CleanAsync`) runs at the node's start and after each run, with a "busy" predicate built from the live runs, the claimed and the deferred jobs. Nothing cleans other files of `runs/<tenant>/` at start-up.
- **Where Claude Code keeps servers**: the project's `.mcp.json` (`mcpServers` object; read by `RunMcpConfig`); the user's Claude folder is `CLAUDE_CONFIG_DIR` of the model environment, else `~/.claude` (`MemoryRunContext.UserClaudeDirectory`); user settings `settings.json` carry `enabledPlugins` (`"<plugin>@<marketplace>": true`), and `plugins/installed_plugins.json` version 2 lists installs per plugin, each with a `scope` (`MemoryRunContext.IsIsolated` reads both). **Not read anywhere in this code**, so stated as assumptions to confirm by the owner's sample (Q6) before slice 3: the user-scope servers in `.claude.json` (top-level `mcpServers`), an install's `installPath`, a plugin's servers in its `.mcp.json` (with or without an `mcpServers` wrapper), `${CLAUDE_PLUGIN_ROOT}` in a plugin server's definition, and the session name `plugin_<plugin>_<server>` (the evidence's tool prefix `mcp__plugin_playwright_playwright__` agrees with it).
- **The command line is not logged**: `JobRunner` logs `job <id>: started in <dir> (agent …, timeout … min)`; `ClaudeCodeCliRunner` builds the argv and logs only transcript failures and the auth probe.
- **`claude` on the job's `PATH`**: the node starts `claude` from `ClaudeCodeOptions.Path` (`ZYGGY_CLAUDE_PATH`, an absolute path or a name on `PATH`); the job's process gets the node's own environment plus `ModelEnvironment` and the `ZYGGY_*` variables; nothing adds the `claude` folder to `PATH`. A job's shell therefore finds `claude` only when the node's own `PATH` has it.
- **Tests today**: `JobToolSetRoundTripTests` proves spec 62's AC-12 through the listener, runner and real hook with fake-claude capturing the argv; `ClaudeArguments*Tests` and `JobRunnerInvocationTests` cover the argv and the request. fake-claude replays a canned scenario whose first line is a fixed init line (`scenarios/done.jsonl`) and never reads `--mcp-config`, so no test today can see which servers a session would get. `RecordingLoggerProvider` records log entries in an integration test.
- **Risk areas touched**: the work-laptop boundary (§8: what an unattended run may reach); a shared contract (§6 runner I/O: the argv and new failure lines, no new reason code); secrets (a per-job MCP configuration may hold a server's `env` values, copied from files where they already are).
- **Options considered**:
  - (A, chosen) The node resolves each server a rule names, writes a per-job MCP configuration holding only those servers, and always passes `--strict-mcp-config` for a job with rules, with `--mcp-config <file>` when a server is named. Exactly the named servers load, from whichever source; the m365 runs already work this way.
  - (B) Drop `--strict-mcp-config` when a rule names a server and `--disallowedTools` every other server. Rejected: every configured server still starts and is listed; plugin and claude.ai connectors cannot be held back.
  - (C) Only fix the rule grammar. Rejected alone: it fixes the evidence but leaves the second defect and no early failure.

## Constraints

- ⚠️ **Work-laptop boundary (§8)**: never softened. Signature verification before any model call, no `--dangerously-skip-permissions`, no secrets in committed files: all unchanged. On a work machine the outlook rules stay exactly as they are: the hook's `--work-mail` refusals, and a mail job keeping only its mail rules (so a mail job gets no MCP server). No server is offered that no rule names, on any machine.
- ⚠️ **Shared contract (§6)**: the argv for a job with rules changes (always `--strict-mcp-config`; `--mcp-config` when a server is named); new pre-model failure lines reuse the existing reason `claude_error`; no new reason code, no envelope field.
- ⚠️ **Secrets**: the per-job MCP configuration copies a server's definition verbatim, `env` included. It is written outside every run directory, never logged, never committed, deleted when the run ends, and a killed run's copy is deleted at the node's next start or after its next run.
- The `PreToolUse` hook stays the ceiling: it decides every call, MCP calls included; the grammar change widens only what a well-formed rule can name.
- A job without rules (empty `allowed_tools` and no `claude.defaultAllowedTools`) is unchanged.
- Runs other than jobs (dream, brief, supervisor wake, m365) are unchanged, except that slice 1's log line applies to them too.
- fake-claude's fake MCP server and MCP client are hand-written JSON-RPC over stdio: no new NuGet package anywhere.

## Behavior

### 1. The command line in the node's log

Before it starts `claude`, the model runner writes one Information line `claude: <path> <arg> <arg> …`: the executable and every argument in order; an argument that holds a space or a double quote, or is empty, is written in double quotes with inner double quotes doubled (no culture, no localisation). The values of `--append-system-prompt` and `--json-schema` are written as `<N chars>` (they hold prompts and schemas, not configuration); every other value is written whole, the `--settings` JSON (hook command and the job's rules) included. The line is written in the caller's log scope (a job's carries the job id), once per run. It never holds the prompt (that goes on standard input) nor any environment value; the MCP configuration appears only as its file path.

### 2. MCP rules

A rule is an **MCP rule** when its text starts with `mcp__`. An MCP rule is one of exactly three forms; nothing else:

| Rule | Names server | Allows calls to |
|---|---|---|
| `mcp__<server>` | `<server>` | every tool of `<server>` |
| `mcp__<server>__*` | `<server>` | every tool of `<server>` (new: same as the bare form) |
| `mcp__<server>__<tool>` | `<server>` | that one tool |

`<server>` and `<tool>` are non-empty, made of letters, digits, `_` and `-`, and `<server>` holds no `__` (it may hold single underscores: `plugin_playwright_playwright`). Every other MCP rule is **not understood** — for example `mcp__`, `mcp__*`, `mcp__s__`, `mcp__*__x`, `mcp__s__a*`, `mcp__s__t__u`, `mcp__s__*(x)`, `mcp__s__t(x)` (a specifier in brackets is never allowed on an MCP rule). A rule that is not an MCP rule keeps today's grammar and today's behavior (malformed → allows nothing, silently).

### 3. Finding a named server

For each server the rules name, the node looks in this order and takes the first match:

1. **Project**: the run directory's `.mcp.json`, `mcpServers.<server>` (for a worktree job: the worktree's copy, i.e. the branch the job runs on).
2. **User**: the user config's top-level `mcpServers.<server>`. The user config is `.claude.json` in `CLAUDE_CONFIG_DIR` of the model environment when that is set, else `.claude.json` in the user's home folder.
3. **Enabled user plugin**: only for a `<server>` starting `plugin_`. For each plugin key `<plugin>@<marketplace>` that is `true` in the user settings' `enabledPlugins` (the user's Claude folder, as `MemoryRunContext` finds it) and for which `<server>` starts with `plugin_<plugin>_`, the rest of `<server>` is the plugin's server name `<name>`. The plugin must have exactly one install with `scope` `user` in `installed_plugins.json`; its `installPath` folder's `.mcp.json` declares `<name>` either under an `mcpServers` object or, when there is no such object, at the top level. Exactly one (plugin, name) pair must match. `${CLAUDE_PLUGIN_ROOT}` in that server's definition is replaced by the install folder; nothing else in it is changed.

A source that is missing is skipped; a source that cannot be read or parsed is skipped and marked `(unreadable)` in the failure line. A plugin with two or more user installs, or a server name two enabled plugins can both claim, is not found and marked `(ambiguous)`. Not sources in this spec (see Out of scope): local scope (`projects.<path>.mcpServers` in `.claude.json`), `.claude-plugin/plugin.json`, project-scope or local-scope plugin installs, `enabledPlugins` in project settings, and claude.ai connectors.

### 4. What the session gets

For a job with rules:

- **No MCP rule**: as today (spec 62 Q9): `--strict-mcp-config --disallowedTools mcp__*`, no `--mcp-config`.
- **MCP rules, all understood, every named server found**: the node writes the per-job MCP configuration `{"mcpServers": {<server>: <definition>, …}}` with exactly the named servers under their session names (a plugin's as `plugin_<plugin>_<name>`), once each, and passes `--strict-mcp-config --mcp-config <file>`; `--disallowedTools mcp__*` is not passed. Nothing else from any source is added. `--allowedTools` carries the rules as written. `--tools` carries the built-in tools and session tools as today, plus — only if the Q1 probe shows the CLI needs it — each MCP rule as written.
- **An MCP rule not understood, or a named server found nowhere**: the model never starts. The report is `status: failed`, `reason: claude_error`, its body one line per problem, in rule order: `claude_error: mcp rule not understood: <rule>` and `claude_error: mcp server not found: <server> (looked in project .mcp.json, user config, plugins)`, with ` (unreadable)` or ` (ambiguous)` after a source it applies to. One Warning in the node log per problem, same text.
  - The understanding check runs before the lock (as the hook self-test): a job with a rule not understood takes no lock and gets no worktree.
  - The server search runs after the lock and, for a worktree job, after the worktree is prepared (so the branch's `.mcp.json` counts). A server not found ends the run there: the lock is released, and the worktree is finished exactly as for a run that failed without changes (nothing committed, nothing pushed, the folder removed by `FinishAsync`, or kept and listed by its usual rules if removal fails).

The per-job configuration file is `<nodeDir>/runs/<tenant>/<job id>.mcp.json` (beside the transcript and the blocked file, outside every run directory). On Linux it is created with mode 0600; on Windows it inherits the ACL of `<nodeDir>`, which lies in the node user's profile. It is deleted when the run ends, whatever the outcome. A file left by a killed node is deleted by the listener's leftover clean-up — at the node's start and after each run — for every `*.mcp.json` whose job has no live run on this node; the transcript sweep also deletes any older than the retention.

### 5. The hook

Unchanged except for the grammar of §2: an MCP call passes when a rule names its tool (bare server, server with `__*`, or the exact tool); otherwise it is refused `not in allowed_tools` and counted in the report's `blocked:` line. The work-mail checks run before it, as today. (A job with a rule not understood never reaches the hook: §4.)

### 6. `claude` on the job's `PATH`

Not changed by this spec (Q3): a job's shell keeps the node's own `PATH`.

### 7. Documentation

`src/Zyggy.Core/README.md`'s "Jobs: blocked tool calls" row states the rule forms of §2, the sources of §3, that only named servers load (replacing "no MCP server unless a rule names an `mcp__` tool"), and points at the `claude:` log line; a new row "Jobs: MCP rule or server" gives the two failure lines of §4, their cause and what to do (fix the rule; add the server to the project's `.mcp.json` or the user config, or enable the plugin, on that machine). It states that a job's shell finds `claude` only when the node's `PATH` holds it and that a job is not meant to start `claude` itself. A documentation change, not a criterion: it ships with the slice whose behavior it describes.

### Edge cases

| Case | Expected behavior |
|---|---|
| Rules `Read` and `mcp__fake__*`, project `.mcp.json` has `fake` and `other` | Session gets `fake` only; `mcp__other__…` is not offered and, if called, refused by the hook |
| Rule `mcp__fake__echo` only | Session gets server `fake` (the CLI lists all its tools); the hook allows `mcp__fake__echo` and refuses `mcp__fake__other` |
| Two rules naming the same server | One entry in the configuration |
| Same server name in `.mcp.json` and the user config | The project's definition is used |
| Plugin installed, `enabledPlugins` has it `false` or absent | Not found |
| `.mcp.json` is not valid JSON and the server is in no other source | Failure line marks `project .mcp.json (unreadable)` |
| Worktree job whose branch's `.mcp.json` has the server but the project folder's does not | Found (the worktree's copy is read) |
| Worktree job, server not found | Lock released, worktree finished as a failed run without changes, report `claude_error: mcp server not found: …` |
| Work machine, mail job with an extra `mcp__fake__*` rule | The mail-job narrowing keeps only the mail rules (unchanged): no server, `--strict-mcp-config --disallowedTools mcp__*` |
| Work machine, job (not a mail job) with `mcp__fake__*` | Gets `fake`; the hook still carries `--work-mail` and refuses an outlook send, move or read in a shell call |
| Run ends by timeout or withdrawal | The configuration file is deleted |
| Node killed mid-run | The file is deleted at the node's next start |

## Diagrams

### What happens

```mermaid
sequenceDiagram
    actor Owner
    participant Central
    participant Bus as zyggy-bus
    participant Node as Node on home-laptop
    participant Claude as claude -p session
    Owner->>Central: run a browser check on project acme-site
    Central->>Bus: signed job, allowed_tools names mcp__plugin_playwright_playwright__*
    Node->>Bus: pull, verify, claim
    Node->>Node: check every MCP rule is understood
    Node->>Node: lock, prepare worktree, find each named server
    alt a rule not understood or a server found nowhere
        Node->>Node: finish worktree as failed, release lock
        Node->>Bus: report failed, claude_error with the line
    else all found
        Node->>Node: write per-job MCP config with only those servers
        Node->>Node: log the full claude command line
        Node->>Claude: strict MCP config plus that file, hook with the job rules
        Claude-->>Node: init line lists exactly the named servers
        Claude->>Node: each MCP call goes through the PreToolUse hook
        Node->>Node: delete the per-job MCP config
        Node->>Bus: report with the result
    end
    Bus-->>Central: report
```

### Finding a server

```mermaid
flowchart TD
    R[rule names server S] --> P{run directory .mcp.json has S}
    P -- yes --> USE[use that definition]
    P -- no --> U{user config has S}
    U -- yes --> USE
    U -- no --> G{S starts plugin_ and exactly one enabled user plugin declares it}
    G -- yes --> EXP[replace CLAUDE_PLUGIN_ROOT, use it]
    G -- no --> FAIL[job fails - mcp server not found]
```

## Acceptance criteria

| # | Criterion | Check |
|---|-----------|-------|
| AC-1 | Given any job run, the node's log has one Information line `claude: <path> <args>` in the job's scope whose arguments equal, in order, the argv `claude` received; it holds no environment value of the run and not the prompt | Integration test: a job through the listener with fake-claude capturing its argv and a recording logger; the line's arguments equal the capture; a marker value placed in the model environment and the prompt text appear in no log entry. Unit test: quoting and the `<N chars>` form for `--append-system-prompt` and `--json-schema` |
| AC-2 | The three forms of Behavior §2 name their server; the hook allows a call `mcp__<server>__<tool>` under `mcp__<server>` and `mcp__<server>__*`, and under `mcp__<server>__<tool>` only that tool; every not-understood example of §2 names no server and allows nothing | Unit test (theory over every form and example) on the rule and the hook policy |
| AC-3 | Given rules `Read` and `mcp__fake__*` and a project `.mcp.json` with servers `fake` and `other`, the session's init line lists `fake` only, connected, and its tools include `mcp__fake__echo` and no `mcp__other__` tool; the argv has `--strict-mcp-config`, `--mcp-config <file under <nodeDir>/runs/<tenant>/>`, no `--disallowedTools mcp__*`, and `--tools` as Behavior §4 says after Q1 | Integration test through the listener and runner, fake-claude in its MCP mode starting the fake MCP server named in the configuration |
| AC-4 | Given rule `mcp__fake__echo` only, the session gets server `fake`; the scripted call `mcp__fake__echo` passes the real hook and reaches the server (fake-claude logs the server's echo result), `mcp__fake__other` and `mcp__other__echo` are refused and counted in the report's `blocked:` line | Integration test (same harness, scripted tool calls through the real `zyggy hook pre-tool-use`) |
| AC-5 | Given an MCP rule not understood (theory over every example of §2), the report is `failed` / `claude_error` with `mcp rule not understood: <rule>`, the model never started (no argv captured), no lock file and no worktree exist afterwards, one Warning is logged | Integration test, project job and worktree job |
| AC-6 | The per-job MCP configuration holds exactly the named servers, verbatim, lies outside the run directory, has mode 0600 on Linux, and is gone after the run ends done, failed by the model, timed out and withdrawn | Integration test: fake-claude captures the file's content (and on Linux its mode) during the run; the file is absent after each outcome. The mode assertion runs on the Linux CI runner only |
| AC-7 | Given a server named in a rule and found nowhere — no `.mcp.json`; an unreadable `.mcp.json`; a project job and a worktree job — the report is `failed` / `claude_error` with `mcp server not found: <server> (looked in …)` and the source marks of §4, the model never started, the lock is released, the worktree job's worktree is gone and no branch `zyggy/<id>` was pushed, one Warning is logged | Integration test, the four cases |
| AC-8 | Given a `<job id>.mcp.json` in `<nodeDir>/runs/<tenant>/` for a job with no live run (a killed run, its job still in `jobs/claimed/`), the node's start removes it; a file of a run that is alive is kept by the clean-up after another run | Integration test through the Node host start and the listener's clean-up after a run |
| AC-9 | No MCP rule: the argv is as spec 62 AC-12 (`--strict-mcp-config --disallowedTools mcp__*`, no `--mcp-config`), and the init line lists no server although the project's `.mcp.json` declares one | Integration test (spec 62's AC-12 test kept, plus this case with fake-claude's MCP mode) |
| AC-10 | On a work machine, a mail job whose rules add `mcp__fake__*` gets no server and the mail-rule narrowing as today; a non-mail job with `mcp__fake__*` gets `fake` and its shell call naming an outlook send is still refused `outlook action in a job` | Integration test, both cases; the existing work-mail tests stay green |
| AC-11 | Given a server `fake` only in the user config's `mcpServers` (test user folder through `CLAUDE_CONFIG_DIR`), the session gets it; given `fake` in both `.mcp.json` and the user config with different commands, the project's is used | Integration test |
| AC-12 | Given a test plugin `fakeplugin@test` with one user install, enabled, whose `.mcp.json` declares server `srv` with `${CLAUDE_PLUGIN_ROOT}` in its command, a rule `mcp__plugin_fakeplugin_srv__*` gives the session server `plugin_fakeplugin_srv` with tool `mcp__plugin_fakeplugin_srv__echo` and the root replaced in the configuration; the same plugin disabled gives AC-7's failure; two user installs give the failure with `(ambiguous)`; the `.mcp.json` with and without the `mcpServers` wrapper both work | Integration test, all cases |
| AC-13 | On the home laptop with the real Claude Code, after the release: a job with rule `mcp__plugin_playwright_playwright__*` (project without `.mcp.json`) starts with `plugin_playwright_playwright` in the init line's `mcp_servers` and its browser tools in `tools`, a call to one of them succeeds, and the node log shows the `claude:` line | Owner-run at release, from the transcript `<nodeDir>/runs/<tenant>/<id>.jsonl` and the node log |

## Slices

| # | Slice | Criteria | Outer test | Human check | State |
|---|-------|----------|------------|-------------|-------|
| 1 | The node logs every run's full `claude` command line | AC-1 | Integration test: a job with rules `Read`, `Bash(git *)` through the listener; the recorded log has one `claude:` line in the job's scope equal to fake-claude's captured argv; the environment marker and the prompt text appear in no entry | `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --filter "FullyQualifiedName~JobCommandLineLogTests"` green; then run any job with `zyggy-node` against a local bare repo and read the `claude:` line in its console | todo |
| 2 | ⚠️ A job gets exactly the project `.mcp.json` servers its rules name, and calls them under the hook (gated on Q1's probe) | AC-2, AC-3, AC-4, AC-6, AC-8, AC-9, AC-10 | Integration tests: (a) rules `Read`, `mcp__fake__*`, `.mcp.json` with `fake` and `other`: init line lists `fake` only with `mcp__fake__echo`, argv as AC-3, file as AC-6 for the four outcomes; (b) rule `mcp__fake__echo`: scripted calls allowed, echoed or refused as AC-4; (c) AC-9 with a `.mcp.json` present; (d) the two AC-10 work-machine cases; (e) AC-8 leftover file removed at the node's start | `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --filter "FullyQualifiedName~JobMcpServersRoundTripTests"` green; read the README row | todo |
| 3 | ⚠️ A job with an MCP rule not understood or a server found nowhere fails at once with a line that says so | AC-5, AC-7 | Integration tests: every not-understood example of §2 fails before the lock (project and worktree job); a missing server fails with the source list for no `.mcp.json`, an unreadable one, a project job and a worktree job, the worktree finished and nothing pushed | `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --filter "FullyQualifiedName~JobMcpFailEarlyTests"` green; read the new README row | todo |
| 4 | ⚠️ A job gets a named server from the user's config or an enabled user plugin (gated on Q6's sample) | AC-11, AC-12 (AC-3, AC-6 re-asserted for these sources); AC-13 owner-run at release | Integration tests with a test user folder (`CLAUDE_CONFIG_DIR`): user-config server and project precedence; enabled plugin with `${CLAUDE_PLUGIN_ROOT}` replaced, both `.mcp.json` shapes; disabled plugin and two installs fail as AC-7 | `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --filter "FullyQualifiedName~JobMcpServerSourcesTests"` green; AC-13 on the home laptop after the release | todo |

Slice 2 carries the feature's security criteria for a loaded server (only named servers, the hook on MCP calls, the work-machine rules, the secret-holding file and its clean-up), because it is the slice that first loads a server into a job. Slice 4 re-asserts AC-3 and AC-6 for its two sources. Slice 3 depends only on slices 1–2.

## Scaffold

### Slice 1: The node logs every run's full `claude` command line

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Models/ClaudeCommandLine.cs` | create | `internal static` formatter: executable plus arguments, quoting and the `<N chars>` form of Behavior §1, culture-invariant |
| `src/Zyggy.Core/Models/ClaudeCodeCliRunner.cs` | modify | one `LoggerMessage` Information `claude: {CommandLine}` right after `ClaudeArguments.Build`, before the process starts |
| `tests/Zyggy.Core.Tests/Models/ClaudeCommandLineTests.cs` | create | plain, space, quote, empty, JSON `--settings`, long `--append-system-prompt` / `--json-schema` |
| `tests/Zyggy.Integration/Jobs/JobCommandLineLogTests.cs` | create | outer test (AC-1) through `TestHost` with `RecordingLoggerProvider` and the fake-claude argv capture |
| `src/Zyggy.Core/README.md` | modify | the "blocked tool calls" row points at the `claude:` line |

- **DI registrations and wiring**: none new; `ClaudeCodeCliRunner` already gets its `ILogger` through `AddClaudeCodeModelRunner`, and `JobRunner`'s log scope (job id) is ambient during the run.

### Slice 2: A job gets exactly the project `.mcp.json` servers its rules name

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Jobs/Hook/ToolRule.cs` | modify | MCP rules per Behavior §2: `mcp__<server>__*` is a server-wide rule; the named server of an MCP rule; whether an MCP rule is understood |
| `src/Zyggy.Core/Jobs/Hook/JobToolSet.cs` | modify | `NamedServers(rules)` (distinct, rule order) replaces the yes/no `NamesMcp`; `Offered` adds MCP rules only if Q1 says so |
| `src/Zyggy.Core/Jobs/Mcp/JobMcpServers.cs` | create | resolves each named server from the sources of Behavior §3 (this slice: project `.mcp.json`; the source list is built so slice 4 adds sources without changing callers); returns the definitions or the per-server failure text with source marks |
| `src/Zyggy.Core/Jobs/Mcp/JobMcpConfigFile.cs` | create | writes `<nodeDir>/runs/<tenant>/<id>.mcp.json` atomically (mode 0600 on Linux), deletes it (`IDisposable`, so every exit path removes it), and `DeleteLeftovers(nodeDir, tenant, busy)` for the listener's clean-up |
| `src/Zyggy.Core/Jobs/TranscriptPaths.cs` | modify | `McpConfigFor(nodeDir, tenant, id)` beside `BlockedFor` |
| `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | after the worktree is prepared: resolve the named servers, write the file, set `McpConfig` and `Isolation` (`NoMcp` only without an MCP rule), dispose the file after the run; `SweepTranscripts` also matches `*.mcp.json` |
| `src/Zyggy.Core/Bus/BusListener.cs` | modify | `CleanLeftoversAsync` (already called at start-up and after each run) calls `JobMcpConfigFile.DeleteLeftovers` before, and independent of, the worktree clean-up and its `Leftovers is null` return, with a narrower predicate than the worktrees': only a job with a live run on this node keeps its file (a killed run's job is still claimed on the bus, so the claimed and deferred sets must not keep it) |
| `tools/fake-claude/Program.cs` | modify | MCP mode (`ZYGGY_FAKE_CLAUDE_MCP=1`): reads `--mcp-config` and `--strict-mcp-config`; without strict also the cwd's `.mcp.json` (modelling the CLI, so a missing strict flag shows); starts each server over stdio (hand-written JSON-RPC: `initialize`, `tools/list`), and replaces the scenario's first init line with one whose `mcp_servers` (`name`, `status`) and `tools` (the `--tools` list plus `mcp__<server>__<tool>`) it built; scripted `mcp__…` calls that pass the hooks are sent as `tools/call` and the result appended to `ZYGGY_FAKE_CLAUDE_TOOL_LOG`; the `--mcp-config` file's content and Unix mode copied to `ZYGGY_FAKE_CLAUDE_MCP_CAPTURE` |
| `tools/fake-claude/Program.cs` | modify | server mode (`fake-claude mcp-server --tools echo,other`): a minimal hand-written stdio JSON-RPC server answering `initialize`, `tools/list`, `tools/call` (echo) |
| `tools/fake-claude/README.md` | modify | the two modes and their variables |
| `tests/Zyggy.Core.Tests/Jobs/Hook/ToolRuleTests.cs` | create | AC-2 theory over every form and example of §2 |
| `tests/Zyggy.Core.Tests/Jobs/Hook/JobHookPolicyTests.cs` | modify | AC-2 at the hook: MCP calls allowed and refused per form |
| `tests/Zyggy.Core.Tests/Jobs/Mcp/JobMcpServersTests.cs` | create | project source parsing, unreadable file, duplicate rules |
| `tests/Zyggy.Core.Tests/Models/ClaudeArgumentsMcpConfigTests.cs` | modify | a request with `McpConfig` never yields `--disallowedTools mcp__*` |
| `tests/Zyggy.Core.Tests/Jobs/JobRunnerInvocationTests.cs` | modify | request carries `McpConfig` and no `NoMcp` when a server is named; `NoMcp` and no file when none is |
| `tests/Zyggy.Integration/Jobs/JobMcpServersRoundTripTests.cs` | create | outer tests (a)–(e) of slice 2 |
| `tests/Zyggy.Integration/Jobs/JobToolSetRoundTripTests.cs` | modify | spec 62's AC-12 assertion kept; AC-9 case with a `.mcp.json` present |
| `src/Zyggy.Core/README.md` | modify | Behavior §7, "blocked tool calls" row |

- **DI registrations and wiring**: none new; `JobMcpServers` and `JobMcpConfigFile` are static helpers called by `JobRunner` (node directory and `ModelEnvironment` it already has) and by `BusListener`'s existing clean-up.

### Slice 3: A job with an MCP rule not understood or a server found nowhere fails at once

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | before the lock, beside the hook self-test: the not-understood check and its reply; after the worktree: a server not found replies `failed` / `claude_error` with the §4 lines and Warnings, and the worktree goes through `FinishAsync` as a failed run without changes |
| `src/Zyggy.Core/Jobs/Mcp/JobMcpServers.cs` | modify | the failure line text of Behavior §4, in rule order |
| `tests/Zyggy.Core.Tests/Jobs/Mcp/JobMcpServersTests.cs` | modify | failure line text and source marks |
| `tests/Zyggy.Integration/Jobs/JobMcpFailEarlyTests.cs` | create | outer tests of slice 3 (AC-5, AC-7) |
| `src/Zyggy.Core/README.md` | modify | Behavior §7, new row "Jobs: MCP rule or server" and the `PATH` sentence |

- **DI registrations and wiring**: none new.

### Slice 4: A job gets a named server from the user's config or an enabled user plugin

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Jobs/Mcp/JobMcpServers.cs` | modify | user-config and enabled-user-plugin sources in the order and with the formats of Behavior §3 (as confirmed by Q6); `${CLAUDE_PLUGIN_ROOT}` replaced; `(ambiguous)` mark |
| `src/Zyggy.Core/Supervision/MemoryRunContext.cs` | modify | the user Claude folder lookup made reusable for the user config path (no behavior change for memory runs) |
| `tools/fake-claude/Program.cs` | modify | MCP mode without strict also reads the user config and enabled user plugins of `CLAUDE_CONFIG_DIR` (so AC-9's "no server" holds against those sources too) |
| `tests/Zyggy.Core.Tests/Jobs/Mcp/JobMcpServersTests.cs` | modify | precedence, plugin name split, disabled, two installs, both `.mcp.json` shapes, root replacement |
| `tests/Zyggy.Integration/Infrastructure/TestUserClaudeFolder.cs` | create | builds a test `CLAUDE_CONFIG_DIR` with `.claude.json`, `settings.json`, `plugins/installed_plugins.json` and a plugin folder, in the shapes Q6 confirms |
| `tests/Zyggy.Integration/Jobs/JobMcpServerSourcesTests.cs` | create | outer tests of slice 4 |
| `src/Zyggy.Core/README.md` | modify | the sources of §3 in the "blocked tool calls" row |

- **DI registrations and wiring**: none new.

## Out of scope

- Local-scope servers (`projects.<path>.mcpServers` in `.claude.json`), servers declared in `.claude-plugin/plugin.json`, project-scope or local-scope plugin installs and `enabledPlugins` in project settings: a rule naming such a server fails as "not found". A later spec once their formats are confirmed.
- claude.ai connectors (`source: claudeai`): never loaded in a job; a rule naming one fails as "not found".
- Servers that need a browser sign-in: loaded if named, but an unattended run cannot sign in (the init line shows `needs-auth`).
- Any change to non-job runs' MCP handling (dream, brief, supervisor, m365).
- Putting `claude` on the job's `PATH` (Q3).
- `PROTOCOL.md` and the `bus` skill in `zyggy-core`: the job file's fields do not change; the §2 rule forms are added to the `bus` skill's `allowed_tools` text as a follow-up there.

## Open questions

- [ ] **Q1 — the MCP rules in `--tools` (blocks slice 2).** Spec 62 found that `--tools` limits built-in tools only; the TASK asks that `--tools` carry the named server. The builder cannot run the real `claude`, and fake-claude accepts anything, so the owner settles it with a probe on the home laptop (Claude Code 2.1.318, plugin `playwright@claude-plugins-official` enabled), in PowerShell from any folder without `.mcp.json`:
  1. `"list your tools" | claude -p --output-format stream-json --verbose --max-turns 1 --tools "Read" | Select-Object -First 1`
  2. `"list your tools" | claude -p --output-format stream-json --verbose --max-turns 1 --tools "Read,mcp__plugin_playwright_playwright__*" | Select-Object -First 1`

  Read `tools` and `mcp_servers` in each first line. Outcomes: (a) probe 1 already lists `mcp__plugin_playwright_playwright__…` tools → `--tools` does not filter MCP tools: leave MCP rules out of `--tools`; (b) probe 1 lists none and probe 2 lists them → `--tools` filters MCP tools: carry each MCP rule as written; (c) probe 2 fails or errors → the CLI rejects the name: leave them out. **Recommendation**: run it before approving; the outcome goes into Status and fixes Behavior §4 and AC-3. ⚠️ shared contract.
- [ ] **Q2 — the failure reason.** **Recommendation**: `failed` / `claude_error` with a body line (Behavior §4), as `hook unavailable` does: no new reason code, no protocol change. Alternative: `rejected` / `schema_unsupported` (the job asks for something this node cannot give). ⚠️ shared contract.
- [ ] **Q3 — `claude` on the job's `PATH`.** **Recommendation: not wanted.** A `claude` started from a job's shell would be a second session without the job's `--settings` hook, `--tools` and strict MCP configuration, i.e. outside the job's ceiling; a job that needs a sub-session has `Agent` (under the same hook). Keep the node's `PATH` as is and say so in the README (Behavior §7). If the owner wants it, a separate fix should also make the hook refuse a shell call that starts `claude` unless a rule names it.
- [ ] **Q4 — copying `env` values into the per-job file.** A server's definition may carry tokens in `env`. The copy sits in `<nodeDir>/runs/`, 0600 on Linux, deleted at the run's end and, after a crash, at the next start (the m365 runs already keep such a copy). **Recommendation**: accept. Alternative: pass the configuration inline as a JSON argument — rejected, because the command line is then logged (slice 1) and visible in the process list. ⚠️ secrets.
- [ ] **Q5 — the branch name.** The TASK names `spec/66-job-mcp-servers`; the project's convention is `feature/<NN>-<short-name>`. **Recommendation**: build the slices on this branch and keep the name.
- [ ] **Q6 — the plugin and user-config file shapes (blocks slice 4).** The code never reads `.claude.json` `mcpServers`, an install's `installPath`, or a plugin's `.mcp.json`. **Recommendation**: before slice 4, the owner pastes from the home laptop, with paths and names replaced by placeholders: the `playwright@claude-plugins-official` entry of `~/.claude/plugins/installed_plugins.json`, the plugin's `.mcp.json` from its install folder, and the key layout (no values) of `mcpServers` in `~/.claude.json` if it has any. Behavior §3 and `TestUserClaudeFolder` follow that sample; a difference is an amendment through `amend-spec`.
