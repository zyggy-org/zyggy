# Zyggy.Node

The always-running service on every machine, Central included: the only process that writes to the bus on a machine's behalf. Published as the single-file binary `zyggy-node`; installed as the systemd unit `zyggy-node.service` on Central and as the per-user logon task `zyggy-node` on a laptop (deliverable 10; `deploy/` in the release, procedure in `zyggy-core/runbooks/install-node.md`). Deliverable 07 built it; this file says what it does today.

## What it does

One loop (founding spec §5 and §6), the body of which is `Zyggy.Core.Bus.BusListener` — this project only hosts it:

1. **Start-up check**: the checkout must be a repository on the bus branch holding `tenants/<tenant>/`, with no rebase in progress and the signing key present; a dirty working copy is parked under a named stash with one warning. Only one listener per checkout.
2. **Resume**: the node's own `jobs/claimed/*.md` left behind by a previous run are verified and run again (no second claim); one that no longer verifies is left for the sweep.
3. **Poll** the bus host for the branch head with a conditional request every 10 s inside work hours and every 60 s outside (`workHours` in `node.json`; absent means always inside); Central polls every second (below). A `304` is silent.
4. **Safety fetch** every `poll.safetyFetchMinutes` regardless: `git fetch` and a comparison of `origin/<branch>` with `HEAD`; a head check that lied is caught with one warning, a pull and a pass.
5. **Pull** when the branch moved, then for every file in the inbox: verify, then ask the **dispatcher** (`Zyggy.Core.Jobs.JobDispatcher`, the §6 rules: work hours unless `priority: high`, a free slot under `maxConcurrentJobs`, the project not in flight here and its lock free). A deferred job stays in `jobs/` and is looked at again on the next pass; an admitted one is **claimed** (`git mv` into `jobs/claimed/`, one commit, push).
5b. **Pickup (Central only)**: after the job pass of every successful pull (the start-up pull, a changed head, a safety fetch that found the branch moved), the node reads every `context/` and `reports/` file the other machines of the tenant addressed `to: central`, checks tenant, signature and writer, and copies it into the memory inbox `inbox/bus-context-…` or `inbox/bus-report-…` (a context's lines unchanged minus any secret-shaped line; a report as one `[observed]` line; a `rejected` report not copied). It then moves the processed files to `archive/<YYYY-MM of created>/` in one commit `<tenant> archive <n> central→archive` and pushes. A file that fails a check stays where it is, with one warning. The pickup never calls a model; the nightly dream files the inbox (founding spec §7 step 1). From deliverable 41 the same pass also files the laptops' `items/` archive items into the memory repository (its only memory git; "Pickup: archive items" below).
6. **Run** the admitted job through the job runner and the fake or real `claude -p` as a tracked task, so the loop keeps polling while up to `maxConcurrentJobs` run.
7. **Report**: a signed `reports/<id>.md` (status, summary, cost, turns), the job's file deleted wherever it is (`jobs/claimed/`, or `jobs/` when Central re-queued it meanwhile; nothing when Central already answered it), one commit, push. The signed report is first kept in `<nodeDir>/work/<tenant>/kept-reports/` and leaves it only once its commit is on the remote; a failed write is retried after every pull and at start-up (spec 61). A model run's report carries `cost_usd`, `model`, `num_turns` (also when the run was cut by `error_max_turns`), `max_turns` (the limit the run had: the job's `max_turns` when lower than `claude.maxTurns`, else `claude.maxTurns`), and the token counts of Claude Code's result usage: `input_tokens`, `output_tokens`, `cache_write_tokens` (`cache_creation_input_tokens`) and `cache_read_tokens` (`cache_read_input_tokens`) (spec 60). A field the result did not carry is left out; an older reader ignores the three spec 60 fields (founding spec §4 unknown fields).
8. **Health**: `GET http://localhost:4711/health` on loopback only (below).
9. **Login probe**: `claude auth status` at start, hourly and after a run that failed with an authentication error, into the `claudeAuthOk` health field.

Not here yet: `policy.yaml` (18), the DLP filter (19). Discovery and the registry (14) are below.

## Running it

```text
zyggy-node --config <path-to-node.json>     # a console process; Ctrl+C stops it (exit 0)
zyggy-node                                    # node.json from ZYGGY_NODE_JSON, else the per-user default path (below)
zyggy-node --version                          # the informational version; nothing is read
zyggy-node --exit-with-parent --config <path> # stops when the process that started it ends (the laptop task's wrapper)
```

`--exit-with-parent` (spec 61, from 0.30.1; `install.ps1` passes it in the task's action): the node looks once a second at the process that started it — the scheduled task's `powershell.exe` wrapper — and when that process is gone (ended by `Stop-ScheduledTask`, or its pid now names a later process) it stops as on a normal stop: its runs are ended (their model processes with them), their claims stay in `jobs/claimed/` and resume at the next start, the listen lock is released, exit 0, one Information line `--exit-with-parent: the process that started the node (pid <n>, <name>) ended; stopping the node, …`. Started by a process that is already gone, it stops at once (`… is already gone; stopping`). Linux (systemd) does not pass it.

**Model processes left by a killed node** (spec 61): the node records each model process it starts (pid, start time, name, and the node itself) in `<nodeDir>/work/<tenant>/model-processes/` and removes the record when the run ends. At start-up — only once it holds the listen lock, before any claim is resumed — it ends every recorded process whose node is gone and that is provably still that run's process: the recorded pid **and** start time (1 s tolerance), this user, and the name of the configured `claude.path` executable (never the name written in the record); one Warning per process. The record file is not trusted for anything else: its node must be this checkout's previous listener as that listener recorded itself in `.git/zyggy-listen.owner` (found when the lock was taken), otherwise the record is removed with the Warning `model process record <file> names no run of this node's previous listener; removed, nothing ended`. Any other process under that pid — another program, another user's, or a `claude` of your own sessions — is never touched, and the record is cleared. Only `zyggy-node` records; a model run started by the `zyggy` CLI is never ended here.

**Leftover worktrees** (spec 61 slice 9): at start-up (before claims are resumed) and after each run, the node looks at every folder under `<nodeDir>/worktrees/<tenant>/` whose job id has no claim of this machine and no live run. Uncommitted work is committed on the job's own `zyggy/<id>`, commits the origin lacks are pushed to `origin/zyggy/<id>`, and only then are the folder and the local branch removed; whatever cannot be committed, pushed or removed is kept whole and written to `<nodeDir>/work/<tenant>/kept-worktrees.txt`, which `zyggy status` prints as `kept worktrees: <n>`. Nothing here pushes to a named branch, `base` or a default branch. Runbook: Core README "Jobs: stale worktree folder".

Under a service manager the same binary runs unchanged: the Windows-service and systemd lifetimes are no-ops outside one.

Two environment variables exist for the integration tests only (spec 61 slice 7), so a test can run `zyggy-node` as a process; neither is a `node.json` key, a credential or a production override, and neither can point anywhere but loopback: `ZYGGY_NODE_HEALTH_PORT` (a port number only: `/health` still binds loopback; a value that is not 1–65535 is ignored) and `ZYGGY_BUS_API_BASE` (the bus host's API request goes to that URL only when it is a loopback URL; any other value is ignored — the same rule the CLI applies). Do not set either on a machine.

## node.json

The single configuration file (§10). Path: `--config`, else `ZYGGY_NODE_JSON`, else `%LOCALAPPDATA%\zyggy\node.json` on Windows and `~/.config/zyggy/node.json` elsewhere. The full schema is in the Cli README; the keys the service reads:

| Key | Meaning | Default |
|-----|---------|---------|
| `tenant`, `machine` | required; there is no default tenant | — |
| `signWith` | the key id the node signs its reports with; **mandatory for the service** (exit 3 without it) | — |
| `bus.*` | the bus repository and the local checkout | — |
| `poll.activeSeconds`, `poll.idleSeconds`, `poll.safetyFetchMinutes` | the two intervals and the safety-fetch period | 10, 60, 15 (Central: `activeSeconds` 1) |
| `workHours` | `{ "timezone": "<IANA id>", "days": ["Mon", …], "from": "HH:mm", "to": "HH:mm" }`; **absent = always inside** | absent |
| `maxConcurrentJobs` | parallel runs on this machine | 2 |
| `claude.*` | the `claude` executable and the run defaults | `claude` on `PATH`, 60 turns, 30 min, `Read, Grep, Glob` |
| `nodeDir` | transcripts under `runs/<tenant>/`, the log under `logs/` | the per-OS data directory |
| `log.level` | `Debug`, `Information`, `Warning`, `Error` | `Information` |
| `secrets.root` | the file secret store's root | the per-OS default |
| `devRoots` | the folders scanned for projects to `discovery.depth` levels; a root inside another root is scanned too, with a notice; a job path must lie under one | `[]` (nothing found, every path refused) |
| `discovery.intervalMinutes`, `discovery.lastSeenHours`, `discovery.detail` | rescan period, the liveness stamp's maximum age, `full` or `names` | 60, 6, `full` |
| `discovery.depth`, `discovery.exclude`, `discovery.naming` | folder levels searched below each root (1–6; `1` = the roots' own children only), extra folder-name globs never descended into and never published as a project (deliverable 55; the built-in list only skips descending, so a project named `out` is still found), `leaf` or `path` names (Cli README, "node.json") | 2, `[]`, `leaf` |
| `sweep.intervalMinutes` | read only on Central: minutes between two sweep passes of the node service, 1–1440 (out of range: exit 3); ignored on every other machine | 60 |
| `supervision.enabled`, `supervision.detail`, `supervision.statusMinutes`, `supervision.workMachines` | deliverable 18: whether sessions publish a status and may ask Central, `full` or `fixed` status fields, the refresh period in minutes, the machines `zyggy work` shows with fixed fields only (Cli README, "node.json") | `true`, `fixed` when `discovery.detail` is `names` else `full`, 10, `[]` |
| `supervision.project`, `supervision.runsPerHour`, `supervision.outboundPaths` | read on Central (deliverable 18, the supervisor wake below): the registry name of Central's own project in which a supervisor run starts, the most runs started within 60 minutes (1–120), and the absolute folders a run may read while it answers a machine of `supervision.workMachines` (on Central, work machines without them refuse the start, exit 3) | none (no run starts), 20, `[]` |
| `projects.cloneFrom` | spec 62: the URL prefixes a `project_add` job may clone from on this machine (for example `https://github.com/<owner>/`, `git@github.com:<owner>/`), compared as text prefixes of the job's `clone_url`; end each with `/` so `…/alice/` does not also allow `…/alice-other/`; empty refuses every `project_add` | `[]` |
| `agentCore.path` | absolute path of this machine's `zyggy-core` checkout, whose commit `/health` reports as `agentCoreSha` | the checkout `zyggy setup` makes: `C:/agents/zyggy-core` on Windows, `~/agents/zyggy-core` elsewhere (Central: set it to its working directory) |

Secrets are never in it; any key named like a credential is refused.

On Central, `devRoots`, `discovery.exclude`, `supervision.project`, `supervision.workMachines` and `supervision.outboundPaths` are changed with `zyggy settings` (deliverable 55), never by a hand or model edit: only on Central, only in an attended session, one checked value at a time, backup first. `zyggy settings show` prints the five on any machine. Exit 0 changed or unchanged, 2 a refused value, 3 not Central or a file the reader refuses, 5 an unattended run; the runbook rows are the Cli README's "Troubleshooting — Settings".

## Settings applied while running

Deliverable 55. Every node — laptops too — looks at its `node.json` (size and time of last change) at most twice a minute and, when it changed, reads it with the same reader as at start:

- **Valid**: `devRoots`, `discovery.exclude`, `supervision.project`, `supervision.workMachines` and `supervision.outboundPaths` replace the values in use together, without a restart. One Information line `settings: applied <keys>` names the keys that changed, never a value. A change of `devRoots` or `discovery.exclude` runs a discovery scan right away, which publishes as usual. Job pre-flight checks a job against the roots in use when it checks it (a path under a removed root: `unknown_project: outside devRoots`). A supervisor run already started keeps the project and the read root it started with; the next run uses the new ones.
- **Another key changed too**: one Warning `settings: <keys> changed and need a restart of the node; they keep their old value`.
- **Refused by the reader**: one Warning `settings: node.json refused while running, the values in use stay: <reason>` for the streak, and one Information line `settings: node.json valid again` when a later change is valid. The node never stops because of a file changed while it runs; an invalid file at start still refuses the start (exit 3).

## Exit codes

| Code | Meaning | Where it is said |
|------|---------|------------------|
| 0 | a normal stop (Ctrl+C, SIGTERM, the service manager) | — |
| 3 | `node.json` refused: missing or invalid key, no `tenant`, no `signWith`, a secret-looking key, an unknown argument; on Central, the pickup configuration missing or wrong | stderr: `zyggy-node: configuration error: <key>: <detail>` (on Central: `pickup: <detail>`); nothing started |
| 6 | a start-up condition: `NotARepository`, `WrongBranch`, `NoTenantDirectory`, `RebaseInProgress`, `KeyMissing` (the line names the key, the store and the `zyggy secret set` command), `ListenerRunning` (from 0.30.1 the line reads `refusing to start: listener already running (pid <n> since <time>, zyggy-node <version>) — stop it with: zyggy node stop`), the log directory not creatable, the health port in use; or `StoreUnavailable` (deliverable 09: the secret store cannot be opened) | one `[ERR] refusing to start: <condition> — see README "Node: refused to start"` line in the log (the log directory case: stderr), or `… — see README "Secrets: store unavailable"` for the store (Core README "Troubleshooting — Secrets"); `/health` is never bound |
| 1 | an unexpected fault | one `[ERR] node faulted: <ExceptionType>` line |

The Core README's "Troubleshooting — Node" table says what to do for each.

## /health

`GET http://localhost:4711/health` → `200 application/json`, `Cache-Control: no-store`; any other path `404`, any other method `405`. Bound to loopback only; no authentication. Exactly the §11 fields, camelCase, nulls written, timestamps `YYYY-MM-DDTHH:MM:SSZ`:

| Field | Source |
|-------|--------|
| `version` | this binary's informational version (the same as `zyggy --version`) |
| `tenant`, `machine` | `node.json` |
| `lastPollUtc`, `lastEtag`, `lastPullUtc`, `busHeadSha`, `jobsRunning`, `jobsClaimedByMe`, `lastReportUtc`, `rateLimitRemaining`, `backoffUntilUtc` | the listener's status snapshot: the last head check and the ETag it will send next, the last successful pull and the checkout's `HEAD`, admitted runs in flight, files in this machine's `jobs/claimed/` after the last pull, the last report commit, the bus host's remaining request budget, the back-off instant if polling backs off |
| `claudeAuthOk` | the login probe: `true`, `false`, or `null` until the first probe answers |
| `agentCoreSha` | the `HEAD` commit of the `zyggy-core` checkout at `agentCore.path`, read at start and at every `discovery.intervalMinutes`; `null` when that folder is not a git checkout. Reported, never pinned; the health colour does not depend on it |
| `pid` | this node's process id (spec 61, from 0.30.1; absent from an older node's body, read as `null`). `zyggy node stop` stops a node only when this matches the listener's owner record |
| `startedUtc` | when this node's listener took the bus checkout (the owner record's `started`); `null` until it did |

There is **no verdict field**: `zyggy status` (deliverable 08) decides what "green" means from these fields.

| Situation | What you see | What to do |
|-----------|--------------|------------|
| zyggy-core commit unknown | `/health` `agentCoreSha: null`; `zyggy status` says `zyggy-core unknown`; one `[WRN] agent-core: <path> is not a git checkout` at start and again only after the folder was a checkout in between; jobs and the health colour are unaffected | Set `agentCore.path` in `node.json` to the `zyggy-core` checkout (on Central its working directory) and restart the node, or run `zyggy setup` on a laptop to clone it at the default path. A folder inside another repository does not count: it must hold its own `.git`. |

## Log

One rolling file per machine, `<nodeDir>/logs/zyggy-<yyyyMMdd>.log`, a new file every day, the last 14 kept; the same lines on the console (journald on Central). Every line:

```text
<UTC timestamp>Z [LEVEL] <tenant> <machine> <phase> <jobId> <category>: <message>
```

`phase` is one of `poll pull claim run report reject pickup sweep discover` and `jobId` is set inside a run; both are blank on host lines. One line per state change, nothing on a quiet tick; never the job body, the prompt, a key or a credential. `log.level: Debug` adds the host's diagnostics.

## Discovery

Deliverable 14. The node tells the bus what it can run and routes jobs by project name:

- **First scan before any job.** At start the node scans every `devRoots` entry to `discovery.depth` levels (default 2) for Claude Code projects (a `.claude/` folder), not descending into projects, hidden or excluded folders, or links (a folder matching `discovery.exclude` is never published as a project either), **before** its listener admits a single job, so a job by name that was already waiting resolves against a real scan.
- **First publish after the first poll.** The registry file `tenants/<tenant>/registry/<machine>.yaml` is committed once the listener is up and has polled (at most 60 s), so its `health` is not the "never polled" `red`. A refused start-up (exit 6) publishes nothing.
- **Then every `discovery.intervalMinutes`** (60): a rescan replaces the in-memory snapshot; a commit happens only when the content changed or `last_seen` is older than half of `discovery.lastSeenHours` (6, so a refresh every 3 h: a healthy machine is never called stale, deliverable 59). The file carries `version`, the `zyggy` this node runs; an upgrade publishes at once. Scans never overlap; a failing scan keeps the previous snapshot.
- **Routing.** A job's `project` that is a name resolves only through this node's own snapshot — never through the registry file on the bus, which anyone with push access could rewrite. This works on every node, `discovery.detail: names` included: the snapshot keeps each discovered project's folder in memory beside the published document, which on a `names` node still carries no path (spec 56). A name two folders derive at the same level is `rejected` with `unknown_project: ambiguous name`, never guessed. A path must lie under a `devRoots` entry. A name the snapshot lacks gets a second look (spec 62): the node scans its `devRoots` again, replacing the snapshot and publishing on change, and resolves once more — unless its last scan already started after the job was claimed. A scan already running is awaited, never doubled, so several such jobs share one scan; a project added under `devRoots` since the last scan therefore runs at once, without a restart. Anything else is `rejected` with `unknown_project: unknown name` (after that second look) or `outside devRoots`.
- **Central** publishes its own file too, with `projects: []` unless it has `devRoots`. Registry files of other machines or tenants are never read.

Descriptions of agents and skills and the `CLAUDE.md` summary are published only when the secret patterns are registered: set `ZYGGY_SECRET_PATTERNS` in **the service's** environment — the laptop's scheduled task, or the systemd drop-in on Central (`pickup.conf` already carries it). `zyggy setup` writes it into Claude Code's settings, not into the node's environment.

| Situation | What you see | What to do |
|-----------|--------------|------------|
| Secret patterns not registered on the node | `discovery: secret patterns not registered; publishing names only` once; the registry lists names and default branches without descriptions | Set `ZYGGY_SECRET_PATTERNS` on the node's scheduled task (laptop) or in the systemd drop-in (Central) and restart the node. |

The other discovery and registry failure modes are in the Core README, "Troubleshooting — Discovery and registry".

## Central

The same binary with `machine: central`. Central has no work hours and polls every second:

```json
{
  "tenant": "acme",
  "machine": "central",
  "signWith": "acme/1",
  "bus": { "owner": "acme-org", "repo": "acme-bus", "branch": "main", "localPath": "<bus.localPath>", "remote": "https://github.com/acme-org/acme-bus.git" },
  "poll": { "activeSeconds": 1, "idleSeconds": 60, "safetyFetchMinutes": 15 }
}
```

Its pickup needs the memory principal and the secret patterns from the environment: install `deploy/systemd/zyggy-node.service.d/pickup.conf.example` as `/etc/systemd/system/zyggy-node.service.d/pickup.conf` (`ZYGGY_MEMORY_ROOT`, `ZYGGY_TENANT`, `ZYGGY_USER`, `ZYGGY_TIMEZONE`, `ZYGGY_SECRET_PATTERNS`). Without it the node on Central exits 3; a laptop ignores these variables. The same drop-in carries, from deliverable 41, `Environment=ZYGGY_INSTANCE_DIR=<instance-dir>/instance` and `LoadCredential=m365-app-key:<zyggy-home>/.config/zyggy/m365-app.key` for the archive items below; without them the node starts, and the items wait.

## Pickup: archive items

Deliverable 41: a laptop's `zyggy archive` leaves a signed `item` envelope in its own `tenants/<tenant>/nodes/<machine>/items/<id>.md`, addressed `to: central`. Central's pickup files it into the project archive of the memory repository — the same writer, checks, sidecar, `[stated]` index line and memory commit as `zyggy memory archive add` in a Central session.

- **Order**: in every pass, every machine's `context/` and `reports/` files first (as above), then every machine's `items/` files, machines and files in ordinal order.
- **Per item**: signature, tenant and writer rule (`id` = file name, `type: item`, `from` = the folder's machine, `to: central`); then the bytes — decoded from the body (`via: bus`), or downloaded read-only from `<offload.root_folder>/<project>/<drive_name>` in the owner's OneDrive through the Graph application key (`via: onedrive`; at most one lookup a minute per item, `Retry-After` honoured, no Graph write ever); size and SHA-256 checked against the signed values; then the archive writer. Each memory commit is pushed before the bus commit that removes its item.
- **One bus commit per pass**: the processed `context/` and `reports/` files moved to `archive/<YYYY-MM>/`, each settled `items/` file removed, and one signed report per item written into `central`'s `reports/` — `status: done` (body: `archived:`, `sidecar:`, the index line, `commit: <sha> pushed | push deferred`, and for the OneDrive route `onedrive: <path> (adopted by the next offload)`), or `status: failed` with `reason: archive_refused` (body: `archive: refused: <reason> (<detail>)`, and for the OneDrive route a line saying the OneDrive copy stays). Subject `<tenant> archive <n> central→archive`; one body line `<items path> → filed archive/<project>/<slug>.<ext>` or `→ refused <reason>` per item. The pass's Information line ends `; items filed <f>, refused <r>` when an item was settled.
- **Waits**: an item that cannot be settled now (memory busy or not on a branch, the archive configuration missing, OneDrive not reachable or the file not there yet) stays in `items/` with no report and is tried again on the next pass; one log line per cause. A OneDrive-route item whose file is still missing `item_drive_wait_hours` (`archive.json`, default 24) after its `created` is refused `drive_missing`.
- **Never filed, never removed**: an item that does not verify or breaks the writer rule stays, with one warning (the row "Pickup: file left on the bus").
- The laptop side shows the outcome: `zyggy status --id <id>` says `queued at <machine> for central`, then `reported by central` with Central's report body as data.

Each item file stays in every clone's bus history (a bus-route item with its full content); see "Bus repository too large".

## Sweep

Deliverable 17. The node on Central sweeps the bus itself — no timer, no model run: once right after the start-up pull and pickup, then every `sweep.intervalMinutes` (60), each time right after a pull, a job pass and a pickup pass (one `sweep every <n> min` line at start, none per pass). No other machine sweeps. `zyggy sweep` runs one pass on demand, `zyggy sweep --dry-run` shows what a pass would do (Cli README).

- **Stale claims**: a file in any machine's `jobs/claimed/` whose claim commit is more than `timeout_minutes` + 15 min old (Central's `claude.defaultTimeoutMinutes` when the job names none). A claim at attempt 1 or 2 goes back to that machine's `jobs/` with `attempt` raised and signed again with Central's `signWith` (`<tenant> requeue <id> central→<machine>`); at attempt 3 it is removed and Central answers the job's sender with a `failed` report, `reason: attempts_exhausted`; a claim that does not verify moves unchanged to `jobs/rejected/`, with a `rejected` report when its `from` is readable. One commit per job.
- **Old files**: every `reports/` and `context/` file, and every file of Central's own `decisions/` folder (deliverable 18), whose `created` is more than 14 days ago (unreadable: added more than 14 days ago) moves to `archive/<YYYY-MM>/`, except files the pickup still takes; one commit per pass, the pickup's subject and body shape.
- A pass never throws to the loop: a failed pull skips it until the next interval, a failed git step restores that job's change and the pass goes on, the host keeps running and `/health` answers.

## Supervisor wake

Deliverable 18. On Central, unless `supervision.enabled` is `false`, the node wakes its supervisor after every pickup pass — after the start-up pull, every pull that brought something, and the pull of every sweep interval. No other machine does. One pass:

1. **Decisions without a model.** A mandate whose three newest reports are not `done` gets one `escalate` decision on the third report. A mandate that is revoked or expired, or exhausted with its last job reported, gets exactly one `stop` decision on the mandate id; its text lists the steps accepted with their evidence ids, the count of decisions per kind and what waits for the owner. Whether a decision is already written is read from the bus, so a restart writes nothing twice.
2. **One supervisor run.** For the oldest report of an active mandate's job, or question to Central, that no decision replies to yet, the node starts one `claude -p` run in `supervision.project`, in the background: the poll loop goes on and other events wait. The run has a fixed prompt naming the event by id, a fixed tool list (`Read`, `Grep`, `Glob`, `zyggy work`, `zyggy report`, `zyggy mandate show`, `zyggy decisions`, `zyggy decide`, `zyggy submit --mandate`, the Hub's `get_context`) behind the tool guard, `ZYGGY_HOOKS=off`, and `claude.defaultTimeoutMinutes`. At most `supervision.runsPerHour` runs start within 60 minutes.
3. **When the run ends** the node logs `supervisor run on <id> attempt <n> ended: <outcome>, blocked: <n>` and looks for the next event at once. An event two runs left without a decision gets a node-written `escalate`. The transcript and the blocked-calls file are `<nodeDir>/runs/<tenant>/<event id>.jsonl` and `.blocked`.

A run that answers a machine of `supervision.workMachines` reads only `supervision.outboundPaths` and the one question it answers (the guard's read root) and has no Hub tool. The retry count of an event and the hourly cap live in memory; a restart starts both at zero. The remedies are the Cli README's "Troubleshooting — Mandate and supervisor".

## The owner's view

Deliverable 18, on Central with an M365 instance (`ZYGGY_INSTANCE_DIR`). After every supervisor pass, and once a minute between pulls, the node:

- reads the waiting list (`zyggy work --waiting`) and mails the owner when it holds an item no mail has named yet and no mail went out in the last 30 minutes — subject `Zyggy: <n> item(s) wait for you`, one line per item (kind, machine, project, id, age; no project for a work machine), sent through Graph from the owner's mailbox to itself, never saved to Sent Items. What was named is kept in `<nodeDir>/owner-mail.json`. A failed send is one Error per streak and is tried again a minute later;
- writes Central's decisions of the last 14 days (time, kind, machine, project, id — never the text) to `decided.json` in the brief directory (`<ZYGGY_STATE_DIR or ~/.local/state/zyggy>/brief`); the morning brief lists those since the previous brief under "Decided for you".

A job with `deliver: session` is never claimed by the node service: it waits for a live session's turn end (`zyggy work --turn-end`, Cli README), and Central's sweep removes it with a `failed` / `no_session` report when none took it within its `timeout_minutes`.

`zyggy supervise stop` puts `supervision-stopped` in the node folder: Central starts no supervisor run (the node-written decisions and the mail go on), and on any machine a job under a mandate is rejected `mandate_invalid` (limit `supervision_stopped`) until `zyggy supervise start`.

## Polling every second

Central asks the bus host for the branch head with a conditional request every second, ±0.5 s (the jitter is at most half the interval; the laptops keep 10 s ±2 s and 60 s ±2 s). The budget:

- A conditional request answered `304` does not count against GitHub's primary limit when it carries an `Authorization` header; every `200` (a real push) costs 1 of the account's 5,000 requests per hour, shared by all of the owner's tokens.
- GitHub's secondary limit is 900 points per minute for REST, most `GET` requests costing 1 point: Central at 1 s is about 60 requests per minute, two laptops at 10 s add about 12, one request in flight per machine.
- The §5 back-off stays in force at 1 s: below 100 remaining requests, or on `403`/`429`, the node waits at least 120 s (logged once); an `x-poll-interval` header raises the interval.
- No webhook and no socket: Central has no inbound endpoint (founding spec §13); the conditional poll is the doorbell.

Latency: within seconds; measured value pending (deliverable 13, AC-24).

## Troubleshooting — Pickup

| Situation | What you see | What to do |
|-----------|--------------|------------|
| Pickup: configuration error | the node on Central exits 3: `zyggy-node: configuration error: pickup: <detail>` (a `ZYGGY_*` variable missing, `ZYGGY_TENANT` not `node.json`'s tenant, an unknown time zone, the secret patterns missing or malformed) | install or fix `/etc/systemd/system/zyggy-node.service.d/pickup.conf` from `deploy/`, then `systemctl daemon-reload && systemctl restart zyggy-node`; the files wait on the bus meanwhile |
| Pickup: file left on the bus | `[WRN] … pickup: left <path>: <reason> (<field>)`, once per file per run of the node; `zyggy verify` names the same file. Applies to `context/`, `reports/` and `items/` files alike | `unknown_key` / `invalid_signature`: the sender's key differs from Central's (`runbooks/rotate-hmac.md`); `writer_mismatch` / `tenant_mismatch`: a machine wrote where it may not (`runbooks/revoke-machine.md`); `wrong_recipient` (`to`): an item not addressed to `central`; an invalid field or body: the item was edited or written by hand. The file stays for the 14-day sweep; an item left like this is never filed and gets no report — archive the file again from the laptop |
| Archive from a laptop: refused on Central | `[WRN] … pickup: item <id> refused: <reason> (<detail>)` once per item; the item's `items/` file removed and a `status: failed`, `reason: archive_refused` report from `central`, body `archive: refused: <reason> (<detail>)`; on the laptop `zyggy status --id <id>` shows it | Central re-runs every archive check on the bytes it obtains: `type_refused`, `too_large`, `project_cap` / `total_cap`, `slug_taken` (another file already has that slug: pick another `--slug`), `secret_pattern` / `contact_detail` (never retry, rephrase or split it), `office_refused`, `drive_mismatch` (the OneDrive file's size or SHA-256 is not what the laptop signed: it changed after sending — archive it again). **`drive_missing`**: the file never reached OneDrive within `item_drive_wait_hours` (default 24) — check that the laptop's OneDrive client is running, signed in to the company account and not paused; compare the laptop's `node.json` `archive.oneDriveFolder` with Central's `offload.root_folder` (it must be that folder's synced copy, not the employer's OneDrive); then archive the file again. For a OneDrive-route item the copy in OneDrive stays: delete it there if wanted |
| Archive from a laptop: item waits on the bus | the item stays in `items/` with no report; `[WRN] … pickup: item <id> waits: memory <detail>` once (memory busy, `index.lock` held, not on a branch, an operation in progress, an I/O error) | the memory repository on Central needs a hand: `git -C <instance-dir>/memory status` as the service user; finish or abort the operation in progress, remove a stale `index.lock` once nothing else runs; the next pass files the item exactly once. A wait with no such line: the rows "Pickup: archive configuration missing" and "Pickup: OneDrive fetch …" |
| Pickup: OneDrive fetch failing | `[INF] … pickup: item <id> waits for OneDrive` (the file is not there yet: normal for a minute or two after sending), or `[WRN] … pickup: OneDrive fetch failing for item <id>: <cause> (<detail>)` (throttled, 5xx, network), `[WRN] … OneDrive fetch throttled: every OneDrive fetch held until <time>`, or `[ERR] … OneDrive fetch failing … — runbook "Pickup: OneDrive fetch failing"` for a `403` | the items wait and are retried on their own, at most once a minute each; a throttle holds every OneDrive fetch until `Retry-After`. A **403** means the application's grant on the `Zyggy/archive` folder is missing or was removed: check it as for the offload (spec 38's grant check, `zyggy memory archive offload` on Central shows the same 403) and restore the grant; none of these causes counts towards the `drive_missing` deadline |
| Pickup: OneDrive fetch not configured | `[ERR] … pickup: OneDrive fetch not configured: <detail> (OneDrive-route items wait)` once; bus-route items, contexts and reports carry on | the drop-in lacks the deliverable 41 lines, or `m365.json` / the Graph key cannot be read: add `Environment=ZYGGY_INSTANCE_DIR=<instance-dir>/instance` and `LoadCredential=m365-app-key:<zyggy-home>/.config/zyggy/m365-app.key` to `/etc/systemd/system/zyggy-node.service.d/pickup.conf` (from `deploy/`), then `systemctl daemon-reload && systemctl restart zyggy-node` |
| Pickup: archive configuration missing | `[ERR] … pickup: archive configuration missing: <detail>` once; every item waits; contexts and reports carry on | `archive configuration missing (ZYGGY_INSTANCE_DIR not set)`: add `Environment=ZYGGY_INSTANCE_DIR=<instance-dir>/instance` to the drop-in, `systemctl daemon-reload && systemctl restart zyggy-node`. Otherwise the detail names what is wrong in `<instance-dir>/instance/archive.json` (the same rules as `zyggy memory archive add`); fix it and restart |
| Pickup: memory push deferred / files not committed | `[WRN] … pickup: item <id> filed; memory push deferred` and the report ends `commit: <sha> push deferred`; or an item filed on disk whose commit failed (the item waits) | as the spec 37 rows "Archive push deferred" and "Archive files on disk but not committed": a deferred push goes out with the next memory writer (the next `archive` verb, pickup item or dream); an uncommitted item is recognised by its SHA-256 on the next pass, committed and pushed, with no second item or index line |
| Bus repository too large | clones and pulls of the bus get slow; the GitHub repository page warns about its size | every bus-route item adds about its size to the bus history for good (the protected `main` cannot be rewritten); GitHub recommends staying under about 1 GB — on the order of a hundred large items. Prefer the OneDrive route (`archive.oneDriveFolder`) on laptops that can reach it; ask before sending large files through the bus |
| Pickup: archive failed / deferred | `[ERR] … pickup: archive failed at <stage>: <detail>` once per failure streak, or `picked up … ; archive deferred` | the inbox file is already written and is never written twice; `pull`/`lock`: wait or check the network (`zyggy probe reach`); a push refused four times goes with the next bus write; a push that keeps failing: `runbooks/bus-conflict.md` |
| Pickup: secret-shaped line dropped | `[WRN] … pickup: <id>: dropped 1 line (pattern <name>)` or `pickup: <id>: report line refused (pattern <name>)` | nothing to undo: the line never reached memory and is archived with its envelope; tell the sender's owner which pattern matched |
| Pickup: slow (throttled) | `/health` `backoffUntilUtc` set, one throttle warning in the log | the 1 s poll waits at least 120 s after a `403`/`429` or below 100 remaining requests; it resumes on its own; check other tokens of the same account |

## Troubleshooting — Sweep

| Situation | What you see | What to do |
|-----------|--------------|------------|
| Job failed 3 times | `[ERR] … sweep: job <id> on <machine> failed after 3 attempts`; `zyggy status --id <id>` shows Central's report `failed attempts_exhausted` (body: machine, attempts, claim time); the claim is gone | the machine claimed the job three times and never answered: check that machine's node (`zyggy status` there, its log and `<nodeDir>/runs/<tenant>/<id>.jsonl`), fix the cause (asleep, crashing, a run longer than its timeout), then submit the job again — a new id, attempt 1 |
| Sweep: nothing happens | stale claims stay in `jobs/claimed/`; one of `[ERR] … sweep: failed at lock: …` (checkout busy for the whole wait; `zyggy sweep` exit 4), `[ERR] … sweep: failed at <mv/add/commit/pull>: <detail>` (exit 6; that job's change restored, `git status` clean), `[WRN] … sweep: claim time of <path> unreadable; claim left`; or no `sweep every <n> min` line at start | lock: wait, the next interval retries; a git step: `git -C <bus.localPath> status` as the service user, then `runbooks/bus-conflict.md`; claim time unreadable: the claim commit is missing from the checkout's history (a shallow clone) — reclone the bus; no start line: the machine is not named `central`, or the node is older than deliverable 17. A claim younger than `timeout_minutes` + 15 min is not stale yet: `zyggy sweep --dry-run` shows what a pass would do now |
| Sweep: cannot sign | `[ERR] … sweep: cannot sign: <detail>` once per streak; no claim is re-queued, ended or rejected with a report (nothing unsigned is written); old files are still archived | Central's signing key is missing or unusable: `zyggy secret set` for the key `node.json`'s `signWith` names (Core README "Troubleshooting — Secrets"), then wait for the next interval or run `zyggy sweep` |
| Sweep: a job ran twice | two reports for one job, or a node's `[WRN] … '<tenant> report <id> …' dropped: a remote commit changed the same file; checkout back on the bus branch, no rebase in progress` (or Central's own `requeue` commit dropped the same way, `zyggy sweep` exit 6) | the node was still running the job when Central re-queued it. Since 0.30.1 this no longer happens on a 0.30.1 node (spec 61): the late result is kept in the node folder and its report is written at the next pass, removing the re-queued file; a re-queued file that arrives while the run is alive is claimed again without a second run (`[INF] … job <id> is back in the inbox while its run is alive; claimed again without a second run`); a copy of a job this node finished `done` in the last 14 days is removed, not run (`[WRN] … job <id> was reported done by this node at <time>; removed as a duplicate, not run`, commit `<tenant> duplicate <id> <me>→<from>`; the ids are in `<nodeDir>/work/<tenant>/reported-done/`). Only the same job counts: a different envelope that reuses the id of a running or `done` job (another body, other tools, any changed field; Central's re-queue changes only `attempt` and the signature and still counts as the same job) is refused, never run — `[WRN] … rejected <id>.md: invalid_field (id): job <id>: envelope differs from the job this id belongs to`, the file in `jobs/rejected/`, a `rejected` report beside the job's own; find out who wrote it (`git log` on the file) before sending the job again under a new id. A signed job whose front-matter `id` differs from its file name (for example a copy of a job saved under a new file name) is refused the same way, never claimed or run — `[WRN] … rejected <file id>.md: invalid_field (id): the signed id differs from the file name`, the file in `jobs/rejected/`, a `rejected` report answering the file's id; every Zyggy writer keeps the file name equal to the `id`, so this is a hand-placed or replayed file. A `<store> record of job <id> is invalid (…); ignored and removed` Warning means a damaged file in the node folder, removed; nothing to repair. A report `rejected` / `invalid_field` beside a `done` report for one id is that refusal, not a second run. Two `done` reports now mean a node older than 0.30.1, or a node folder that was lost — nothing to repair, both checkouts are clean. A job that ended `failed` or `timeout` may still run again after a re-queue, by design. To prevent re-queues, give long jobs an explicit `timeout_minutes` (`zyggy submit --timeout <minutes>`): without one Central uses its own `claude.defaultTimeoutMinutes`, which may be shorter than the machine's. A job that must never run twice should not be sent as a job |
| Report: kept, not yet written | `[ERR] … report of job <id> failed at <stage>: <detail>` then `[WRN] … report of job <id> kept in the node folder; it is written at a later pass`; the job's report is not on the bus yet; a file `<nodeDir>/work/<tenant>/kept-reports/<id>.md` | nothing to repair: after every pull and at start-up the node writes the kept report (removing the job's file wherever it is — `jobs/claimed/`, `jobs/` after a re-queue, or nowhere after Central answered it) and logs `report of job <id> written from the node folder`; the kept file goes once the commit is on the remote. If it stays: the pull or push keeps failing (`zyggy probe reach`, `runbooks/bus-conflict.md`). Do not delete the file: it is the only copy of the run's result. `[WRN] … kept result of job <id> does not verify (…); moved to <path>, never written to the bus`: the file was damaged or is not this machine's report on that job; it is in `kept-reports/quarantined/` for inspection and the job is handled as if nothing were kept. `[WRN] … report of job <id> could not be signed (…)` then, after 10 passes, `[ERR] … could not be signed after 10 tries; it is given up and the claim stays for the sweep`: the signing key is missing or the key store is locked — `zyggy secret set` for the key `node.json`'s `signWith` names (Core README "Troubleshooting — Secrets"); a restart before that runs the claim again |

## Troubleshooting — Withdraw

| Situation | What you see | What to do |
|-----------|--------------|------------|
| Withdraw: the run was not stopped | `zyggy withdraw` printed `<machine> runs <version>: the run is not stopped before 0.30.1`; the job finishes and reports as usual; `zyggy status --id <id>` keeps the line `withdrawal requested … waiting for <machine>` and `zyggy verify` names the file in `nodes/<machine>/withdrawals/` as an unexpected path | the target node is older than 0.30.1 and never reads `withdrawals/`. Upgrade it; at its first pull the 0.30.1 node removes the withdrawal (`withdrawal of job <id> by <from>: nothing to stop; removed`, commit `<tenant> withdrawal <id> <me>→<from> nothing to stop`) when the job has reported meanwhile, or stops the run. To stop a run on an old node now: stop that node (`zyggy-node` and its `claude` processes); the claim stays and the sweep re-queues it, so withdraw again once the file is back in `jobs/` |
| Withdraw: not accepted | the node's `[WRN] … withdrawal <file> not accepted (<why>); left in place, zyggy verify names it`, once per file per process; the job runs on and reports; the file stays in `nodes/<machine>/withdrawals/` | `<why>` is the check that failed: a §4 rejection reason (the file does not verify: a hand-edited or foreign file, a key this machine lacks), `NotSender` (written by a machine that neither sent the job nor is Central — only those two may withdraw), `WrongRecipient` / `WrongPath` (addressed to or placed for another machine), `BeforeTheJob` (written more than 5 minutes before the job it names: a replay against a job re-submitted under the same id), `NotTheJob`. Nothing is stopped. Find the writer (`git log -- <path>`), withdraw again from the job's sender or Central, and remove the refused file by a commit on the bus |
| Withdraw: stopped run, where its work is | the report `failed` / `withdrawn`, body `withdrawn by <from> at <time>`, the `--why` line, then what the run had written and the branch lines | a worktree job's work is committed and pushed on `zyggy/<id>` of the project's `origin`, never on `base` or a named branch (`branch <name> not changed: run ended failed`); continue it with `zyggy submit --worktree --continue <id> …` or discard the branch |

## Troubleshooting — Project add

A `project_add` job (spec 62 §8) asks this machine to clone a repository into a `devRoots` entry as a new project. The node checks it before any process starts; nothing is cloned or created when a check refuses it.

| Situation | What you see | What to do |
|-----------|--------------|------------|
| Project add refused | the report `rejected` with body `schema_unsupported: clone_url` (the URL starts with no prefix of this machine's `projects.cloneFrom`, or the list is empty), `unknown_project: outside devRoots` (the job's `dev_root` is not one of this machine's `devRoots`, or the machine has none), `schema_unsupported: exists` (the name already routes to a project here, or a folder or file of that name is already in the root), or, when the job is read, `schema_unsupported` naming a field a clone cannot carry (`worktree`, `agent`, `allowed_tools`, `branch`, `base`, `continue`, `file_name`, `file_sha256`) | `clone_url`: add the source's prefix to `projects.cloneFrom` in this machine's `node.json` and restart the node, then send the job again — a job can never widen the list. `outside devRoots`: send it without `--root`, or with one of the roots `zyggy settings show` prints. `exists`: the project is already here — send the work as a normal job by its name — or pick another `--name`; a folder that is not a project is never written into: move it away first. A forbidden field: the sender wrote a field a clone has no use for; send the job again without it |

## Troubleshooting — A stray node

The listener writes, beside its listen lock in the bus checkout's `.git` folder, who holds it: `zyggy-listen.owner` (pid, process start time, version, started UTC; removed at a clean stop). A start that finds the lock held writes `zyggy-listen.refused` (when, and the holder's pid). Neither file is committed; both hold nothing but these values.

| Situation | What you see | What to do |
|-----------|--------------|------------|
| Node: refused to start | `[ERR] refusing to start: listener already running (pid <n> since <time>, zyggy-node <version>) — stop it with: zyggy node stop`, exit 6; `zyggy status` shows `listener pid <n> since <time>` and, amber, `stray listener: pid <n> since <time> (zyggy-node <version>) holds the bus checkout; a start was refused at <time>. Stop it with: zyggy node stop`; `listener runs <version>, installed <version>: restart the node` when that process is an older binary | an earlier `zyggy-node` still runs (on Windows `Stop-ScheduledTask` ends the task, not always its node). Run `zyggy node stop`: it checks that the recorded pid is this user's `zyggy-node` with the recorded start time and that the node answering on `/health` is that process, ends its process tree (its runs end; their claims stay in `jobs/claimed/` and resume at the next start, or the sweep re-queues them), waits until the lock is free and prints `stopped zyggy-node pid <n> (<k> run(s) interrupted; their claims resume at the next start)`. Then start the node (`Start-ScheduledTask zyggy-node`, `systemctl --user start zyggy-node`). It works the same when no task is installed. Exit 5 `pid <n> is not this user's zyggy-node …; nothing was touched` or `the listener on <url> is not zyggy-node pid <n> …; nothing was touched`: the pid now belongs to another program or another user, or another program answers on the health port — nothing was ended; find the holder yourself. Exit 6 `could not end zyggy-node pid <n> (…); end it with: Stop-Process -Id <n> -Force` (Linux: `kill <n>`): run that command. Exit 6 `the bus checkout is held by a listener that left no owner record (a zyggy-node before 0.30.1); end it with: Stop-Process -Name zyggy-node -Force` (Linux: `pkill -u "$(id -u)" -x zyggy-node`): the holder predates the owner record. `no listener is running` (exit 0): nothing holds the checkout. Inside a job `zyggy node stop` refuses (exit 5): a job never stops the node that runs it |
| Node: still running after the task was stopped | after `Stop-ScheduledTask zyggy-node`, a `zyggy-node` (and its `claude`) still runs; `zyggy status` shows the listener line, a new start is refused | the task was registered before 0.30.1 (no `--exit-with-parent` in its action): run `install.ps1` again to re-register it, and meanwhile `zyggy node stop`. With the option the node stops within a few seconds of the wrapper ending, its runs ended and their claims kept; look for `--exit-with-parent: … ended; stopping the node` in the log |
| Node: model processes of a killed node | at start `[WRN] model process <pid> (<name>, started <time>) of a run of a node that was killed was still running; ended`, or `… could not be ended (<why>)` | the previous node was killed from outside (Task Manager, `Stop-Process`, a crash) while a run was alive; nothing to do when it was ended — the claim resumes as usual. `could not be ended`: end that pid yourself (`Stop-Process -Id <pid> -Force`, Linux `kill <pid>`) after checking it is the run's `claude`. A `claude` of your own sessions is never ended: only the recorded pid with its recorded start time counts |
| Listener record is stale | `zyggy status` shows `listener record names pid <n>, which is not running` (only when that process is gone **and** the listen lock is free) | information only: a node ended without a clean stop; the next start replaces the record. A record whose process is gone while the lock is still held prints no listener line: the holder predates the record — `zyggy node stop` names the remedy (exit 6) |

## Structure

`NodeHost` (the entry point: arguments, `node.json`, the host), `PollLoop` (the one hosted service: start-up check → resume → the listener's loop; stop drains the runs and releases the listen lock), `HealthServer` (Kestrel on loopback), `ClaudeAuthProbe`, `NodeHealth` (the `/health` body). All logic lives in `Zyggy.Core`, composed through `AddNodeServices(node.json)` + `AddJobDispatcher()`; this project wires Serilog, the service lifetimes and the health endpoint around it.

Tests: `tests/Zyggy.Integration/Node/` runs the real host against a local bare git repository and `tools/fake-claude`; `tests/Zyggy.Integration/Gates/P1_WalkingSkeleton.cs` part 1 is the P1 gate scenario.
