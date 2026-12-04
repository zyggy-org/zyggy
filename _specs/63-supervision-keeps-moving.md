# Spec: Supervised work under a mandate keeps moving

## Status

- 2026-11-29: branch `zyggy/01M8KG34HFZAQ1700YTS6EXA65` (job run) from `origin/main` at `09ba404`. Single-file spec at the job's request (TASK: "single file like the others"), roadmap number 63.
- 2026-11-29: investigation done in the same job run (no interview: unattended job; the questions only the owner can answer are under Open questions, each with a recommendation the spec already follows).
- 2026-11-29: spec written. Not approved. Critic run (one pass, fresh `spec-critic`): NOT READY, 3 blocking — fixed: AC-8 moved into slice 4's outer test class; Q1/Q3 marked decided at approval and Q4 made a precondition of the owner steps; the "waits" set, its restart behavior and the stop-marker order defined. Improvements taken: slice 2 split into the health line (2) and the grant guard (3); the edge cases put under AC-3; AC-2's reload driven by the `settings: applied` line; a failed verb scan defined; AC-12 tied to the feature gate. Not taken: trimming Findings and dropping the state diagram (the project's spec rules ask for a state diagram on a state move).
- 2026-11-29: approved by the owner, recorded with `amend-spec` (job run). Answers: Q1 as recommended (grant refused, no override flag); Q2 stays out of scope; Q3 aligned with spec 64 (`feature/spec-mandate-ergonomics`, its Q1): spec 64 delivers the mandate's branch as the default `--base`, this spec's slice 4 proves the explicit `--base` path; Q4 confirmed, the owner steps on Central done the same day.

## Goal

**As the** owner, **I want** work I put under a mandate to go on from step to step while no Central conversation is open, **so that** a mandate really replaces my per-step go instead of waiting for me to take each step by hand.

The gap, seen on 2026-11-28/29: mandate jobs reported, and Central's node never woke its supervisor. `supervision.project` was not set on Central and Central publishes no projects (`zyggy registry` shows `central (no projects)`), so every next step was taken by hand from an attended session. Nothing told the owner: the node said it once, as one Warning in the journal at start, and `zyggy mandate grant` granted a mandate that nothing would ever supervise.

## Findings

Verified on `origin/main` at `09ba404` (the job's base).

- **Reference feature**: the closer feature is spec 55 (Central self-maintenance, `_specs/55-central-self-maintenance.md`): it built `zyggy settings` and the Central-shaped tree test that makes the supervisor start. This spec builds on it and on deliverable 18 group B (mandate and supervisor).
- **What wakes the supervisor today** (`SupervisorWake`, `src/Zyggy.Node/README.md` "Supervisor wake"): on Central only, unless `supervision.enabled` is `false` (then the wake is not even registered, `NodeHost`), after every pickup pass. A run starts for the oldest unhandled report of an active mandate's job, or question, only when `supervision.project` is set **and** resolves in the node's own registry snapshot (the last discovery scan). Otherwise no run starts.
- **What the node says today**: `supervisor: no run starts, supervision.project is not set` once per process (first pass only, a flag that is never reset), and `… supervision.project <name> is not a project of this machine` once per name. Nothing when a mandate event then arrives and waits; nothing when the supervisor becomes able to run. The node-written decisions (`escalate` on a pause, `stop` on a closed mandate) go on regardless.
- **Why Central publishes no project**: discovery publishes what it finds under `devRoots`; Central has none set (`projects: []` unless it has `devRoots`, Node README "Discovery"). Spec 55 gave the fix as an owner step: `zyggy settings add devRoots <parent> --exclude <home folder name>` then `zyggy settings set supervision.project <name>` (Cli README "Troubleshooting — Mandate and supervisor", row "Supervisor does not start"). `zyggy settings` changes settings on Central, attended only (exit 5 unattended), and refuses a `supervision.project` a scan with the file's settings does not find. A running node applies both within a minute.
- **`zyggy mandate grant`** (Central, attended only) checks the flags, the machine, `signWith` and the checkout, then signs and publishes. It does not look at supervision at all.
- **`zyggy mandate show`** prints one line per mandate: id, machine, project, state, jobs used, time left, goal. It does **not** print the mandate's `branches`.
- **`zyggy work`** prints the board and the waiting list; nothing about Central's supervisor.
- **The woken run and `--base`**: the fixed prompt (`supervisor-step.md`, step 4) says `zyggy submit --to <machine> --mandate <id> --kind <kind> --step <label> [--ref <id>] [--base <branch>]`. The fixed tool list admits `Bash(zyggy submit *--mandate *)` and `Bash(zyggy mandate show)`. A job's `base` must be one of the mandate's `branches` (`MandateRules`, limit `branches`); a job without `base` starts from the project's default branch and its result stays on `zyggy/<id>`, so the next step does not build on the previous one. The run's only source for the branch names is `zyggy mandate show` (the prompt carries ids and names only, never agent text), and that verb does not print them. The integration test of the woken run (`SupervisorWakeTests`, AC-21 of 18) submits without `--base`; no test proves a woken run can submit with `--base`.
- **Health**: `/health` carries `claudeAuthOk`; `zyggy status` reads it through the Core health client, with `ZYGGY_HEALTH_URL` as the loopback stand-in for tests. A run with an expired login fails and, after two attempts, is escalated by the node.
- **Security rules that stay as they are** (deliverable 18, prompt and wake): the run gets the fixed prompt (template) and the fixed tool list only, behind the tool guard, with `ZYGGY_HOOKS=off`; it submits only under the mandate, within the mandate's limits; it accepts a step only on a verify report named as evidence, never on a builder's own account; a work-machine run reads only `supervision.outboundPaths` and has no Hub tool.
- **Risk areas touched**: a shared contract (§4 mandate behavior at grant, the supervisor prompt), a new public `Zyggy.Core` type (not a seam), Central's settings (owner step only).

### What is configuration and what is code

| Part | Kind | Who |
|------|------|-----|
| Central publishes its own project and `supervision.project` names it | configuration (`devRoots`, `discovery.exclude`, `supervision.project`) | the owner, on Central, attended — see Owner steps |
| Claude login of the node's user on Central is valid | operations (`claude auth login`) | the owner / VM administrator |
| The node says when the supervisor cannot run, and when it can again, and names each mandate event that waits | code | slice 1 |
| `zyggy mandate show` and `zyggy work` on Central show one supervisor health line | code | slice 2 |
| `zyggy mandate grant` refuses a mandate nothing would supervise | code | slice 3 |
| A woken run can learn the mandate's branches and submit the next step with `--base` | code (verb output, prompt wording, the proof) | slice 4 |

### Founding-spec and earlier-spec items

| Item | Decision | Why |
|------|----------|-----|
| §8: signature before any model call, no `--dangerously-skip-permissions`, work-laptop data as metadata only, no secrets in files | **keep**, untouched | Nothing here starts a model differently; the run's tool list, guard and read roots do not change. |
| 18: the fixed prompt carries ids and names only | **keep** | The branches reach the run through `zyggy mandate show` (signed mandate fields), not through the prompt. |
| 18: `supervision.project` absent → one Warning at start | **reshape** | Once per change of state instead of once per process, plus a line per waiting event and a ready line. |
| 55: `supervision.project` stays a registry name; settings change only in an attended session on Central | **keep** | The owner step uses `zyggy settings` as built. |
| §13 decisions | none reopened | — |

## Constraints

- ⚠️ **Shared contract — the mandate**: `zyggy mandate grant` gains a refusal. A grant refused leaves nothing on the bus. The mandate envelope, its fields and its state moves do not change.
- ⚠️ **Shared contract — the supervisor prompt**: one sentence of step 4 changes (where the branch comes from). The rules block, the decision classes, "a step is accepted only on a verify report", the tool list and the placeholders do not change.
- ⚠️ **New public `Zyggy.Core` type**: the readiness check is used by Node and Cli, so it is public (a record and a pure function, no new seam, no new interface).
- ⚠️ **Central's settings**: only the owner changes them, attended, through `zyggy settings`. No code here writes `node.json`; no unattended run (job, supervisor run) may set them.
- No new reason code, no new envelope field, no new bus path, no `/health` field, no NuGet package.
- Log once per state change, never per poll tick.

## Behavior

### Supervisor readiness

One check, the same in the node and in the verbs, answers whether Central's supervisor can start a run now. It looks at the causes in this order and returns the first that holds, or ready:

| Order | Cause | Reported as | Remedy shown by the verbs |
|-------|-------|-------------|---------------------------|
| 1 | `supervision.enabled` is `false` | `supervision.enabled is false` | `set supervision.enabled to true in node.json and restart the node` |
| 2 | `supervision.project` is absent | `supervision.project is not set` | `zyggy settings set supervision.project <name> (first zyggy settings add devRoots <parent> --exclude <home folder> when no project is found)` |
| 3 | `supervision.project` names no project found on this machine | `supervision.project <name> is not a project of this machine (projects: <names, or none>)` | the same as 2 |
| 4 | the owner's stop marker is in the node folder | `stopped by the owner` | `zyggy supervise start` |
| 5 | (verbs only) the node does not answer on its health URL | `node not answering` | `start the node service` |
| 6 | (verbs only) `/health` says `claudeAuthOk: false` | `claude login expired` | `claude auth login as the node's user` |

- Ready reads `ready in <project>`.
- "Found on this machine": in the node, the project resolves in its registry snapshot (as the wake resolves it today); in a verb, a discovery scan with the file's settings finds it (as `zyggy settings` checks it). `claudeAuthOk: null` (not probed yet) is not a cause. A scan that fails in a verb counts as cause 3 with `(projects: scan failed)`.
- Causes 1–4 are **settings causes**; 5–6 are **runtime causes**.
- Text is ASCII except the em dash in the verbs' line; names are printed as found; no culture-dependent formatting.

### The node (Central)

- On the first pass and on every change of readiness, one line: Warning `supervisor: no run starts, <cause>` (causes 2–4; cause 2 and 3 keep today's exact wording `supervisor: no run starts, supervision.project is not set` and `supervisor: no run starts, supervision.project <name> is not a project of this machine`; cause 4 keeps today's `supervisor: stopped by the owner; no run starts until zyggy supervise start`), or Information `supervisor: ready in <project>`. Nothing more while the readiness stays the same.
- When `supervision.enabled` is `false` the wake is not registered (as today); Central's node logs one Warning at start: `supervisor: off, supervision.enabled is false`.
- While not ready, each **waiting event** gets one Warning: `supervisor: <report|question> <id> waits, no run starts: <cause>`. Event ids only; no text an agent wrote. A waiting event is one the pass would otherwise have offered to the run's event choice: no decision replies to it yet, it is a question or a report of an **active** mandate's job, it has had fewer than two runs, and it is not a work machine's event while `supervision.outboundPaths` is empty (that event never starts a run, so it gets no line, as today). The set is taken from the events the pass reads anyway, before the pass returns on the owner's stop marker, so cause 4 names its waiting events too.
- "Once per event" holds per node process: the node remembers the ids of events it has named while they are waiting and forgets an id once the event is handled or gone, so the memory is bounded by the open events. After a node restart each still-waiting event is named once more; that is accepted.
- The node-written decisions (`escalate` on a pause, `stop` on a closed mandate) go on whatever the readiness, as today.
- When readiness turns to ready (the owner's `zyggy settings` change applied within a minute, or `zyggy supervise start`), the oldest waiting event starts a run at the next pass, as today; no restart.

### The verbs (Central)

- `zyggy mandate show` on Central prints, before the mandates, one line: `supervisor: ready in <project>` or `supervisor: cannot run: <cause> — <remedy>`. On any other machine it prints no such line (Central's settings are not visible there).
- `zyggy mandate show` prints, for each mandate with fields, a second line, indented two spaces: `branches: <b1>, <b2>` or `branches: (none)`, in the mandate's order. On every machine.
- `zyggy work` on Central prints the same supervisor line as its first line; on any other machine, no such line. `zyggy work --waiting` and `--hook`/`--watch` forms are unchanged.
- `zyggy mandate grant` on Central, after its existing checks and before it signs:
  - a settings cause: exit 3, one stderr line `zyggy: refused: supervision cannot run: <cause> — <remedy>`, nothing signed, nothing written to the bus;
  - a runtime cause: the mandate is granted as today (exit 0, or the deferred-push exit), and one stderr line `zyggy: warning: the supervisor cannot run now: <cause> — <remedy>`;
  - ready: granted as today, no extra line.
- The exit codes, the unattended refusal (exit 3 on `ZYGGY_HOOKS=off`) and every other grant check are unchanged and come first.

### The woken run

- Prompt step 4 reads: `Submit at most one job, only under the mandate: zyggy submit --to {{machine}} --mandate {{mandate}} --kind <kind> --step <label> [--ref <id>] [--base <branch>]. When zyggy mandate show lists branches for the mandate, --base is one of them: the branch the previous step pushed to. A question never starts a job.` Every other line of the template is unchanged.
- The fixed tool list is unchanged; `zyggy mandate show` is already on it. A submit with `--base` is admitted by the existing rule in either argument order (`--base` before or after `--mandate`), and refused by the mandate's own rule when the branch is not one of the mandate's `branches` (limit `branches`, as today).

### Owner steps on Central (configuration, not code)

Only the owner changes Central's settings, in an attended conversation on Central. Placeholders: `<parent>` is the folder that holds Central's working directory (the instance checkout), `<home>` the service user's home folder name below it, `<project>` the registry name the scan gives the instance checkout.

1. `zyggy registry --machine central` — today: `(no projects)`.
2. `zyggy settings add devRoots <parent> --exclude <home>` — one write; its output lists `publishes:` with the instance project and without `<home>`.
3. `zyggy settings set supervision.project <project>` — refused with the names found when the name is wrong.
4. `zyggy settings show` — the five keys; `zyggy registry --machine central` lists `<project>` within a minute.
5. `zyggy status` — `claude auth ok`; when `expired`, `claude auth login` as the node's user.
6. After slice 1: the journal has `supervisor: ready in <project>`. After slice 2: `zyggy mandate show` starts with `supervisor: ready in <project>`.

### Edge cases

| Case | Expected behavior |
|------|-------------------|
| `supervision.project` set, its root removed by hand in `node.json` | the node's next scan no longer finds it: Warning (cause 3) once; events wait with their own line (AC-3) |
| Readiness flips not ready → ready → not ready | one line per flip, never per pass (AC-3) |
| A mandate event arrives while ready but the hourly cap is reached | today's cap line; no "waits" line (readiness is ready) (AC-3) |
| A work machine's question while `supervision.outboundPaths` is empty | no run and no "waits" line, as today (AC-3) |
| `zyggy mandate show` on Central with the node down | the line says `node not answering`; the mandates are listed from the checkout as today |
| `zyggy mandate grant` while `zyggy supervise stop` holds | refused (cause 4) — a mandate granted now would be revoked by nothing but supervised by nothing either |
| A mandate with no branches | `branches: (none)`; the run submits without `--base`, as today |
| The run passes `--base` a branch outside the mandate | `zyggy: refused: mandate branches: …`, no job; the run ends; the existing two-attempts rule escalates if no decision was written |

## Diagrams

### What happens

```mermaid
sequenceDiagram
    actor Owner
    participant CN as Central node
    participant Bus as zyggy-bus
    participant LN as Laptop node
    participant Run as Supervisor run
    Owner->>CN: zyggy settings add devRoots and set supervision.project
    CN-->>Owner: journal says supervisor ready in project
    Owner->>CN: zyggy mandate grant with branch feature-x
    CN->>Bus: signed mandate, only when supervision can run
    CN->>Bus: step 1 job with base feature-x
    LN->>Bus: report of step 1
    CN->>Run: wake on the report, no conversation open
    Run->>CN: zyggy mandate show lists branches
    Run->>Bus: decide accept on the verify report
    Run->>Bus: submit step 2 with base feature-x
    LN->>Bus: report of step 2
    CN->>Run: wake again, the work keeps moving
```

### Readiness on Central's node

```mermaid
stateDiagram-v2
    [*] --> NotReady: first pass, a cause holds
    [*] --> Ready: first pass, project found
    NotReady --> Ready: owner sets project or supervise start
    Ready --> NotReady: project lost or supervise stop
    NotReady --> NotReady: event arrives, one waits line per event
    Ready --> Ready: event arrives, one run starts
```

## Acceptance criteria

| # | Criterion | Check |
|---|-----------|-------|
| AC-1 | Central's node with `supervision.project` absent and a report of an active mandate's job on the bus: no model run; the log has exactly one `supervisor: no run starts, supervision.project is not set` and exactly one `supervisor: report <id> waits, no run starts: supervision.project is not set` after several passes; a pause's node-written `escalate` is still written | Integration test through the Node host as `central`, bare repo, fake `claude` (model call count 0, log line counts, decision on `main`) |
| AC-2 | With the node of AC-1 still running, a valid change of `node.json` that adds the parent to `devRoots`, excludes the home folder and sets `supervision.project` to the found instance project leads, without a restart, to exactly one `supervisor: ready in <project>` and to one supervisor run on the waiting report | Integration test through the Node host (same scenario continued; the change written as `zyggy settings` writes it, and picked up by the node's own settings check driven as `SettingsAppliedTests` drives it, by waiting on the `settings: applied` line, never a fixed sleep) |
| AC-3 | Readiness returns the first cause in the order 1–6 of the table, `ready in <project>` otherwise, `claudeAuthOk: null` is not a cause; in the wake, a flip ready → not ready → ready logs one line per flip and none per pass; cause 4 keeps today's stop wording and names its waiting events; no "waits" line for an event already decided, already run twice, of a non-active mandate, or of a work machine without `outboundPaths`, nor while ready with the hourly cap reached; an event named once is not named again in the same process and is forgotten once decided | Unit tests: readiness as a theory over every cause and their combinations; the wake with a substituted model runner and a fake clock over many passes, a data row per case |
| AC-4 | `zyggy mandate show` on Central prints `supervisor: ready in <project>` or `supervisor: cannot run: <cause> — <remedy>` as its first line for each of the six causes; on a laptop configuration it prints no supervisor line | Integration test through the verb against a bare repo on a Central-shaped tree, the health URL pointed at a loopback stand-in (answering ok, `claudeAuthOk: false`, or not answering) |
| AC-5 | `zyggy work` on Central prints the same line as AC-4 as its first line; on a laptop, no supervisor line; `zyggy work --waiting` output is unchanged | Integration test through the verb |
| AC-6 | `zyggy mandate grant` on Central with each settings cause (enabled false, project not set, project not found, stopped) exits 3 with `zyggy: refused: supervision cannot run: <cause> — <remedy>` and the bare repo's `main` has no new commit and no mandate file; ready, it grants exactly as today | Integration test through the verb, every settings cause as a data row plus the ready row |
| AC-7 | `zyggy mandate grant` on Central with settings ready and the node not answering, or `claudeAuthOk: false`, grants the mandate (exit 0, mandate file on `main`) and prints one stderr line `zyggy: warning: the supervisor cannot run now: <cause> — <remedy>` | Integration test through the verb, both runtime causes |
| AC-8 | `zyggy mandate show` prints under each mandate `  branches: <b1>, <b2>` in the mandate's order, or `  branches: (none)` | Integration test through the real verb against the slice 4 Node-host bus (a mandate with two branches, one with none), in slice 4's outer test class |
| AC-9 | The prompt's step 4 says `--base` is one of the branches `zyggy mandate show` lists; every other template line, the placeholders and the fixed tool list are byte-for-byte as before | Unit test on the shipped template (the changed sentence, the unchanged lines, the tool list equal to today's) |
| AC-10 | A woken run that calls `zyggy submit --to <laptop> --mandate <id> --kind build --step "slice 2" --base <mandate branch>` — once with `--base` after `--mandate`, once before — is allowed by the guard and leaves a job on `main` carrying that `base`, the mandate and the step; with `--base` a branch outside the mandate, no job is written and the guard still allowed the call (the refusal is the mandate's) | Integration test through the Node host as `central` on a Central-shaped tree, fake `claude` running the real `zyggy` verbs |
| AC-11 | Two steps keep moving with no attended session: the report of step 1 (verify `done`) wakes a run that writes `accept` in reply to it with the report as evidence and submits step 2 with `--base`; the report of step 2, written to the bus as a laptop writes it, wakes a second run without any verb called by the test in between; each report has exactly one decision in reply | Integration test through the Node host (the away-run shape of deliverable 18, Central side) |
| AC-12 | The supervisor's security rules are unchanged: the run's tool list and guard, `ZYGGY_HOOKS=off`, the work-machine read root and no Hub tool, a tool outside the list blocked and counted, two runs without a decision escalated | Carried by the feature gate, not by a slice gate: the existing integration tests of the wake and the read root, unchanged and green, plus AC-9 in slice 4 |

## Slices

| # | Slice | Criteria | Outer test | Human check | State |
|---|-------|----------|------------|-------------|-------|
| 1 | ⚠️ Central's node says when its supervisor cannot run, names each mandate event that waits, and says when it is ready again | AC-1, AC-2, AC-3 | Integration: Node host as `central` on a Central-shaped tree without `supervision.project`, a mandate and a report of its job seeded: no run, the two Warnings once each over several passes; then `node.json` changed as `zyggy settings` changes it: `ready in <project>` once and one run on the report | `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --filter "FullyQualifiedName~SupervisorReadinessNodeTests"` green; on Central after release, the journal shows `supervisor: ready in <project>` after the owner steps | todo |
| 2 | The owner sees the supervisor's health in `zyggy mandate show` and `zyggy work` on Central | AC-4, AC-5 | Integration: the verbs on a Central-shaped bare-repo setup with the health stand-in: each of the six causes and ready gives its line first; on a laptop configuration no line; `zyggy work --waiting` unchanged | Locally: a Central `node.json` without `supervision.project` against a bare repo, `zyggy mandate show` and `zyggy work` print `supervisor: cannot run: supervision.project is not set — …` | todo |
| 3 | ⚠️ A mandate nothing would supervise is refused at grant | AC-6, AC-7 | Integration: `zyggy mandate grant` on the same setup: refused (exit 3) on each settings cause with no new commit on `main`, granted with one warning on each runtime cause, granted silently when ready; the existing grant tests still grant | Locally: the same `node.json`, `zyggy mandate grant …` prints the refusal and exit 3, nothing on the bare repo | todo |
| 4 | ⚠️ A woken supervisor run moves the work on to the next step on the mandate's branch, with no conversation open | AC-8, AC-9, AC-10, AC-11, AC-12 | Integration: Node host as `central`, mandate with branch `feature/shop-x`: `zyggy mandate show` prints its branches; the report of step 1 wakes a run that reads `zyggy mandate show`, accepts on the verify report and submits step 2 with `--base feature/shop-x` (both orders); a branch outside the mandate leaves no job; the report of step 2 wakes a second run | `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --filter "FullyQualifiedName~SupervisorKeepsMovingTests"` green; owner-run at release: a two-step mandate on the home laptop moves from step 1 to step 2 with no Central conversation open | todo |

## Scaffold

Per slice: the files to create, modify or delete, and the DI registrations and wiring.

### Slice 1: Central's node says when its supervisor cannot run

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Supervision/SupervisionReadiness.cs` | create | public record of the outcome (ready with project, or the cause with its kind settings/runtime) and the pure check over enabled, project, the names found, the stop marker and an optional health answer; the cause texts and remedies of Behavior; used by the wake and (slice 2) the verbs |
| `src/Zyggy.Core/Supervision/SupervisorWake.cs` | modify | replace the once-per-process project warning with the readiness check per pass, one line per change (Warning cause, Information ready), and one `waits` Warning per event that would have started a run while not ready; today's wording kept for causes 2–4 |
| `src/Zyggy.Node/NodeHost.cs` | modify | on Central with `supervision.enabled: false`, one Warning `supervisor: off, supervision.enabled is false` at start |
| `src/Zyggy.Core/README.md` | modify | the readiness type in "Central supervision" |
| `src/Zyggy.Node/README.md` | modify | "Supervisor wake": the ready, cause and waits lines |
| `src/Zyggy.Cli/README.md` | modify | "Troubleshooting — Mandate and supervisor", row "Supervisor does not start": the new lines and the owner steps |
| `tests/Zyggy.Core.Tests/Supervision/SupervisionReadinessTests.cs` | create | the cause order theory, `claudeAuthOk: null`, the ready text |
| `tests/Zyggy.Core.Tests/Supervision/SupervisorWakeTests.cs` | modify | flip logging once per change, waits line once per event, node-written decisions unaffected |
| `tests/Zyggy.Core.Tests/Configuration/SupervisorWakeConfigurationTests.cs` | modify | the project-not-set expectation moves from once per process to once per change |
| `tests/Zyggy.Integration/Node/SupervisorReadinessNodeTests.cs` | create | outer test (AC-1, AC-2) on the Central-shaped tree of `CentralOwnProjectTests`, through `NodeHostHarness` |

- **DI registrations and wiring**: none new; the readiness check is a pure function the wake calls with the settings in use (`SettingsInUse`), the registry snapshot and the node folder it already has.

### Slice 2: The owner sees the supervisor's health

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Cli/Commands/SupervisionLine.cs` | create | builds the readiness on Central for a verb: the file's settings, a scan with the real `DiscoveryScanner` built for those settings (as `SettingsCommand` does), the stop marker, and `/health` through `HealthClient` (`ZYGGY_HEALTH_URL` honoured); renders the line |
| `src/Zyggy.Cli/Commands/MandateCommand.cs` | modify | `show`: the supervisor line first on Central |
| `src/Zyggy.Cli/Commands/WorkCommand.cs` | modify | the supervisor line first on Central (board view only) |
| `src/Zyggy.Cli/README.md` | modify | `mandate show` and `work` output; troubleshooting row "Supervisor does not start" |
| `tests/Zyggy.Integration/Cli/CliHarness.cs` | modify | a helper that gives a Central configuration a found instance project and `supervision.project`, and one that points the health URL at a loopback stand-in |
| `tests/Zyggy.Integration/Cli/SupervisionHealthCommandTests.cs` | create | outer test (AC-4, AC-5) |

- **DI registrations and wiring**: none new; `SupervisionLine` uses the services `BusHost.BuildServices` already registers (`DiscoveryScanner`, `TimeProvider`) and creates `HealthClient` as `StatusCommand` does.

### Slice 3: A mandate nothing would supervise is refused at grant

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Cli/Commands/SupervisionLine.cs` | modify | the grant's refusal and warning texts |
| `src/Zyggy.Cli/Commands/MandateCommand.cs` | modify | `grant`: refusal on a settings cause, warning on a runtime cause, after the existing checks and before signing |
| `src/Zyggy.Cli/README.md` | modify | `mandate grant`; troubleshooting row "Mandate refused" (the new refusal) |
| `tests/Zyggy.Integration/Cli/MandateGrantSupervisionTests.cs` | create | outer test (AC-6, AC-7) |
| `tests/Zyggy.Integration/Cli/MandateGrantCommandTests.cs` | modify | its Central setup gets a found project and `supervision.project` (the slice 2 helper), so the existing cases still grant |
| `tests/Zyggy.Integration/Cli/OwnerViewSuperviseCommandTests.cs`, `tests/Zyggy.Integration/Cli/SessionTaskCommandTests.cs`, `tests/Zyggy.Integration/Jobs/SessionTaskListenerTests.cs`, `tests/Zyggy.Integration/Jobs/OwnerViewLaptopStopTests.cs`, `tests/Zyggy.Integration/Jobs/MandateIntakeTests.cs`, `tests/Zyggy.Integration/Jobs/MandateBranchTests.cs` | modify | each grants through the verb: its Central `node.json` names a found `supervision.project` (a stop-marker case that grants after `supervise stop` grants before the stop) |

- **DI registrations and wiring**: none.

### Slice 4: A woken supervisor run moves the work on

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Supervision/Prompts/supervisor-step.md` | modify | step 4: the sentence on `--base` and `zyggy mandate show`; nothing else |
| `src/Zyggy.Cli/Commands/MandateCommand.cs` | modify | `RenderShow`: the `branches:` line under each mandate with fields |
| `src/Zyggy.Cli/README.md` | modify | `mandate show` output with branches |
| `src/Zyggy.Node/README.md` | modify | "Supervisor wake" step 2: the run takes the branch from `zyggy mandate show` |
| `tests/Zyggy.Core.Tests/Supervision/SupervisorStepTests.cs` | modify | AC-9: the changed sentence, the unchanged lines, the tool list equal to today's |
| `tests/Zyggy.Integration/Node/SupervisorKeepsMovingTests.cs` | create | outer test (AC-8, AC-10, AC-11) on a Central-shaped tree through `NodeHostHarness`, the fake `claude` running the real verbs with `ZYGGY_FAKE_CLAUDE_TOOL_CALLS`; AC-8 runs the real `zyggy mandate show` against the same bus (two branches, none) |

- **DI registrations and wiring**: none.

## Out of scope

- Publishing Central's supervisor readiness on the bus so `zyggy work` on a laptop shows it (Q2).
- The default `--base` (Q3): spec 64 delivers it in `zyggy submit --mandate`. This spec proves the explicit `--base` path (slice 4), which stays valid with the default.
- The durable fix for the Claude login on Central (`claude setup-token` and `CLAUDE_CODE_OAUTH_TOKEN` through the systemd credential): an operations change of its own; this spec only shows the expired login as a cause.
- Deliverable 18's away-run gate across two real nodes (`Gates/`), and 57's work mandates.
- Any change to who may change Central's settings, to the mandate's limits or to the supervisor's tool list.

## Open questions

This job could not interview the owner. Q1 and Q3 change behavior: the spec follows the recommendation for each, and **the owner's approval of the spec decides them as recommended** unless the approval says otherwise (then `amend-spec` before slice 3 or 4). Q2 is out of scope as written. Q4 is a precondition of the owner steps, not of any slice: every slice is built and proven on a test tree.

- [x] **Q1 — grant refusal without an override (decided at approval).** A mandate granted while supervision cannot run is useful only when the owner means to drive every step by hand. Recommendation (followed in this spec): refuse on a settings cause, no override flag; the fix is two `zyggy settings` commands. Alternative: a `--unsupervised` flag that grants with the warning. **Owner, 2026-11-29: as recommended — the grant is refused, no override flag.**
- [x] **Q2 — the line on a laptop.** The owner often works from a laptop. Recommendation: not now — it needs a new field in Central's registry file (§4 contract) — and `zyggy mandate grant` runs on Central anyway. Alternative: Central publishes `supervisor: ready | cannot run: <cause>` in its registry file and `zyggy work` shows it everywhere. **Owner, 2026-11-29: stays out of scope.**
- [x] **Q3 — `--base` by default (decided at approval).** The run reads the branches from `zyggy mandate show` and may pass `--base`, proven by AC-10/AC-11. **Owner, 2026-11-29: aligned with spec 64 (branch `feature/spec-mandate-ergonomics`, its Q1): when a mandate has exactly one branch, that branch is the default `--base`; with several, `--base` is required.** Spec 64 delivers the default in `zyggy submit --mandate`; this spec does not build it. Slice 4's explicit `--base` path stays valid with the default and is still proven here.
- [x] **Q4 — Central's project folder (precondition of the owner steps).** The owner steps assume spec 55's tree: the instance checkout (with its `.claude/` folder) and the service user's home folder below one parent. **Owner, 2026-11-29: confirmed — Central's instance checkout has a `.claude/` folder. The owner steps were done on 2026-11-29: `zyggy settings add devRoots /srv/agent --exclude home` (Central now publishes `central`) and `zyggy settings set supervision.project central`.**
