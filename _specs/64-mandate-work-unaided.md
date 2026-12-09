# Spec: Mandate work runs without workarounds

## Status

- 2026-11-29: branch `zyggy/01M8KG3946RF81PCVKVNT3MCGC` (job run) from `origin/main` at `09ba404`. Single-file spec at the job's request (TASK: "single file like the others"). Roadmap number 64: 63 is taken by "Supervised work under a mandate keeps moving" (branch `feature/spec-unattended-supervision`), 57 is held by the work-mandates spec on its own branch.
- 2026-11-29: investigation done in the same job run (no interview: unattended job; the questions only the owner can answer are under Open questions, each with the recommendation this spec follows).
- 2026-11-29: spec written. Not approved. Critic run (one pass, fresh `spec-critic`): NOT READY, 4 blocking — all fixed: (1) the review ceiling has no shell at all (`git diff --output` and a branch-edited verify script could write or run anything); the node writes the diff into `artifacts/` before the run and never commits or pushes a review run; (2) the flaky-test fix left the slices and is a bugfix with its regression test, since it has no integration test; (3) one ordered table for a missing base, with the existing spec 53 refusal kept apart; (4) `decide --reply-to <job id>` orders reports by id, takes the machine from the report, refuses reports from two machines. Improvements taken: slice 1 split (node / Central), the review slice split (submit and checks / run behind the hook), a verify or review step on a missing branch fails instead of checking the default branch, the step-count exception tied to the pause's own predicate, AC-12 and AC-15 folded, the load theory replaced by a deterministic delay. Not taken: asking the owner Q1–Q4 before writing (an unattended job cannot; approval decides them, as stated under Open questions); splitting further for size.
- 2026-11-29: the owner answered Q1–Q5 as recommended and approved the spec on condition of the Q6 check. Q6 check (job `01M8KKNPG696PWVR13MG3PFW9W`, on `origin/main` at `09ba404`): `Zyggy.Cli.md` (the release copy of `src/Zyggy.Cli/README.md`, `ci.yml`) read; `.claude/rules/supervision.md` is not on `origin/main` of this repository (it lives in `zyggy-core`). The check finds one widening (Q6a) and one rule set it could not read (Q6b). Not approved.
- 2026-11-29: amended: Q6 decided. Q6a: the owner chose option (a), so the review step's fixed tool list is an accepted exception to "the mandate is the ceiling", with five bounds, each with its own criterion (AC-16 to AC-20) and slices 4 and 5 extended. Q6b: Central checked the kept supervisor rules against `zyggy-core`'s `supervision.md`; the only change is this exception, which `supervision.md` states in a separate `zyggy-core` change. The Cli README's `submit --mandate` row carries the exception sentence. No critic pass (not asked).
- 2026-11-29: amendment approved by the owner; spec approved by the owner.
- 2026-12-06: slices 1 to 7 built and committed by job runs on `feature/spec-mandate-ergonomics` (commits under Slices); the discovery-loop bugfix was not built. 2026-12-07: `origin/main` merged in (`5982f03`) and two test set-ups adjusted to spec 63's supervised grant (`4932289`, `fca4fe0`); spec 65 was then built on top, on `feature/supervisor-decision-notices`.
- 2026-12-09: final review (job `01M9DHJQMF2T154RM5WFA8TZ9E`): **NOT READY**, one blocking finding (a review run's leftover worktree was committed and pushed by the leftover clean-up) and minor ones. Corrected by job `01M9DRJV4465C934WPV6ECYMQY` on `feature/supervisor-decision-notices`, after spec 65's review corrections: amendments A1 to A3 below, each with its failing test first. **Status: built, review corrections made, amendments A1–A3 await the owner's acceptance; not released.** Before a release: the owner accepts A1–A3, the feature gate green over the corrections (no second reviewer pass), and the `zyggy-core` changes listed under "Before a release".
- 2026-12-09: the owner accepted A1–A3 and decided the remaining points (given through Central; table below). To be released as v0.33.0 together with spec 65 (job `01M9E4BW0YB2C85XR1GF684TT0`).

## Owner decisions

| Date | Decision | How given |
|------|----------|-----------|
| 2026-12-09 | Amendments A1, A2 and A3 are accepted; A3 counts a brief by whether its report lists changed files, as built | given through Central |
| 2026-12-09 | The AC-12 refusal text stays as it is (open point 3) | given through Central |
| 2026-12-09 | The slice gates and the final review stand in for the missing mutation evidence | given through Central |
| 2026-12-09 | Open points 1 (the row-2 refusal is not capped) and 2 (review report files deleted with the worktree) stay deferred as recorded | given through Central |
| 2026-12-09 | The discovery-loop bugfix stays deferred | given through Central |

## Goal

**As the** owner, **I want** work I put under a mandate to run from the first step to the final review without me working around Zyggy, **so that** a mandate really replaces my per-step go.

The gap, seen on 2026-11-28/29 while one feature was built under a mandate:

1. The mandate named a branch the project's origin did not have. Its first step failed with `git_error: base: origin/feature/46-reminders-build not found`; the branch had to be pushed by hand.
2. Steps submitted without `--base` started from the default branch and left their work on `zyggy/<id>`, so the next step did not build on the previous one.
3. No step kind may use sub-agents: every job under a mandate carries the mandate's one tool list, and giving it `Agent` would give `Agent` to every build step. So `spec-reviewer` and `security-review` could not run under the mandate; the final review was done by hand.
4. The per-step cap (4 by default) counts the brief, so a slice spent its cap (brief, build, verify, correct) before its re-verify.
5. `zyggy decide --reply-to <job id>` failed with `nothing on the bus has that id` once the job had reported; the owner had to look up the report id.
6. Two discovery-loop unit tests fail now and then when the whole suite runs (CPU load), so a slice gate or the feature gate goes red for no reason.

## Findings

Verified on `origin/main` at `09ba404` (the job's base) by reading the code; no command but `git` could run in this job.

- **Reference feature**: the closer feature is deliverable 18 group B (mandate and supervisor, `_specs/18-central-supervision.md`) with spec 59 slice 3 (the base check on the origin, `_specs/59-quick-wins-jobs-reports.md`): every item here changes their behavior.
- **Not readable in this job**: the TASK asks to read `Zyggy.Cli.md` and to keep `supervision.md`'s security rules unchanged. Neither file is in this repository (both names occur only in specs and `ci.yml`; they belong to `zyggy-core`, outside this job's project). The security rules this spec keeps are stated from deliverable 18 and the code (Constraints); Central checked them against `zyggy-core`'s `supervision.md` on 2026-11-29 (Q6).

### (1) A mandate branch the origin does not have

- `zyggy mandate grant` (Central, attended) refuses a branch the origin lacks **only when Central holds a checkout of the project** (`OriginBranchCheck`: the project is looked up in Central's own scan of its `devRoots`, then `git ls-remote --exit-code origin refs/heads/<branch>`; exit 2 refuses `'<b>' does not exist on the origin of <project>`, any other failure lets it pass). The same check runs at `zyggy submit --mandate … --base`. Central has no checkout of a laptop's project, so for laptop work neither check runs.
- On the node, a job with `base` starts from `origin/<base>` after a best-effort fetch; when the ref does not resolve the run fails before the model with `git_error`, body `base: origin/<b> not found (<git's line>)` (`WorktreeRun.PrepareAsync`). Such a report does not count toward the pause (spec 59 Q5: no `model`, no `num_turns`), but it counts as a job of the step and of `max_jobs`.
- At the end of a `done` run with `base`, the node pushes the run's tip to `origin/<base>` with a never-forced push that git accepts "only when it creates the destination or fast-forwards it" (`GitClient.PushBranchToAsync`, `WorktreeRun.FinishAsync`). So the push that would **create** the branch exists; only the start refuses. The project's default branch is never pushed this way.
- Separately, a **named** job (`--branch`, spec 53) is refused when its branch is the default branch (`Refused("default branch …")`, `WorktreeRun.PrepareAsync`); a named job never carries `base` or `mandate`. That rule is not touched here.
- A job's `base` must be one of the mandate's `branches` (node and Central, `MandateRules`, limit `branches`); `--base` exists only with `--mandate`.

### (2) A step without `--base`

- `zyggy submit --mandate` passes `--base` as given; without it the job has no `base` (`MandateSubmission.SubmitAsync`). The node then starts from the project's default branch and the result stays on `zyggy/<id>` (spec 16). The mandate may name 0 to 5 branches.
- Spec 63 (not approved) asks the woken supervisor run to pass `--base` itself and recommends, as its Q3, **no** default `--base`. The owner's TASK for this spec asks for the opposite; see Q1.

### (3) Sub-agents under a mandate

- Kinds today: `brief`, `build`, `verify`, `correct`, `merge`, `release`, `deploy` (`MandateJobKind`, a Core enum; not an envelope field), each with an embedded body template (`Bus/MandateJobs/<kind>.md`). Every job under a mandate carries the mandate's whole `allowed_tools` (`MandateSubmission`), and each tool must equal an entry of that list on Central and on the node (`MandateRules.Scope`). There is no per-kind tool list.
- The node's job hook (`JobHookPolicy`) admits a call only when it matches a rule; `Write(<glob>)` rules match the path relative to the run directory; `Bash(<pattern>)` rules match each part of a simple command, whatever options it carries; a bare `Agent` or `Skill` rule admits that tool. Writes stay inside the run directory and out of `.git/`, `.claude/settings*.json` and `.claude/hooks/` whatever the rules say. The hook is one command hook without a matcher, so **every tool call a sub-agent makes passes through it too** (`ClaudeArguments`).
- Because a shell rule cannot exclude options, `Bash(git diff *)` admits `git diff --output=<any path>`, which writes a file; and a script on the branch under review is code the branch controls. A read-only ceiling therefore has no shell rule (critic finding 1).
- `spec-reviewer` is a project agent (tools Read, Glob, Grep, Bash, Write; writes one report under `artifacts/`, which git ignores); `security-review` is a skill. Under the hook both get only what the job's rules allow.
- Under a mandate the model is chosen by kind from Central's model table, and `job_type` is the kind's wire name (`ModelChoice.ForMandate`); a report copies `job_type` from its job (spec 50).

### (4) The per-step cap

- A job counts (for `max_jobs`, the hourly cap and the step cap alike) when it is in `jobs/` or `jobs/claimed/`, or has a report that is not `rejected` (`MandateLedger.Counted`). The step cap compares the count of counted jobs with the same `step` label against `max_jobs_per_step` (1–20, 4 when absent). The kind plays no part. A failure before the model (a missing base) counts.
- The pause already ignores a report "where the model did not start": `ModelStarted` is false when the report carries neither `model` nor `num_turns` (`MandateReportEntry`).

### (5) `zyggy decide --reply-to`

- The target is looked up by id in: every machine's `questions/`, `jobs/`, `jobs/claimed/`, `jobs/rejected/` and `reports/`, Central's mandates (live and revoked), and the archive (questions and reports only) (`BusInventory.FindDecidableAsync`). A reported job's file is gone from `jobs/claimed/`, so its id is found nowhere; the verb prints `zyggy: decide: nothing on the bus has that id` (exit 1).
- `zyggy report <job id>` already finds every report answering a job id, live and archived, through `in_reply_to`, ordered by report id (`BusInventory.TraceAsync` / `ReportsAnswering`). Envelope ids are ULIDs: ordering by id is ordering by creation time, and ids are unique.

### (6) The two flaky discovery-loop tests

- The loop (`DiscoveryLoop.RunAsync`) starts the first cycle on the thread pool, then waits on a `PeriodicTimer` on the injected clock; **a tick that arrives while the previous cycle has not ended is skipped by design** (`discovery: scan skipped, previous still running`).
- `RunAsync_Schedule_ScanAtStartThenEveryInterval` moves the fake clock once the scan counter and the commit count say the first cycle scanned and committed, after a short real-time pause (20 × 5 ms). The cycle has not necessarily ended then (the push, the end of the cycle and of its thread-pool task follow the commit). Under load the pause is not enough, the tick at 60 minutes falls inside the still-running cycle, is skipped, and the wait for the second scan runs out.
- `RunAsync_ScanThrows_WarnOnceKeepScheduleFirstScanCompleted` moves the clock right after `FirstScan` completes and right after the scan counter reaches 2. `FirstScan` completes inside the cycle (before it returns), and the counter is raised when a scan **starts**. Both signals come before the cycle ends, so under load each `Advance` can land in a running cycle and be skipped: the second scan, or the snapshot, never comes.
- Cause, in one line: the tests move the clock on signals that fire before the cycle ends, and the loop drops a tick during a running cycle; the waits are real-time polls (500 × 5 ms) that a loaded machine outlasts. The product behavior (skip a tick during a running cycle) is correct and stays.
- This fix touches one production file and its test class, changes no behavior and has no integration test, so it is a **bugfix** (`bugfix` skill, regression test first), not a slice; it is described under "Bugfix alongside" so it is not lost.

### Risk areas touched

- ⚠️ A shared contract: §4 mandate behavior at grant, submit and intake (a default `base`, a missing branch no longer refused, a new kind with its own tool list, a new step-count rule) and §6 runner I/O (the run's start point, a node-written diff, body lines).
- ⚠️ The unattended run's tools: a kind whose jobs may call `Agent` and `Skill`.
- ⚠️ An outward action: a node creates a branch on a project's origin.
- ⚠️ Public API: `MandateJobKind` gains a member.
- No new seam, no new reason code, no new envelope field or envelope enum value, no new bus path, no NuGet package.

### Founding-spec and earlier-spec items

| Item | Decision | Why |
|------|----------|-----|
| §8: signature verification before any model call, no `--dangerously-skip-permissions`, work-laptop data as metadata only, no secrets in files | **keep**, untouched | Intake, signature checks and the hook run as today; the review kind adds no flag to `claude`. |
| 18: a job under a mandate carries the mandate's `allowed_tools` | **reshape** | Every kind keeps it, except `review`, which carries the fixed review ceiling of this spec (Q2): an accepted exception to "the mandate is the ceiling", within the bounds of Constraints (Q6a). |
| 18: a job's `base` is one of the mandate's `branches` | **keep** | The default `base` is one of them by construction. |
| 59 slice 3: a missing branch is refused at grant and submit when Central holds the project | **reshape** | Refusal becomes a note; the node starts from the default branch and the first pushing step creates the branch (Q3). |
| 59 Q5: a failure before the model does not count toward the pause | **keep**, and extend to the step cap | Same reasoning: the model did not run. |
| 50: `job_type` is informational, never interpreted by the node | **reshape** for mandate jobs only | The step cap reads it (brief not counted) and the node reads it to know a `review` job (Q4). |
| 53: a named job is refused on the default branch | **keep**, apart | Named jobs never carry `base`; the new protected-name rule is for a missing `base` only. |
| 63 Q3: no default `--base` | **reopened by the owner's TASK** | Q1; both specs can be built in either order. |
| §13 decisions | none reopened | — |

## Constraints

- ⚠️ **Mandate contract**: the mandate envelope, its fields and its state moves do not change. What changes is how `base` is filled in, which tool list a `review` job carries, and what the step cap counts. Central and the node apply the same rules through the one shared check (`MandateRules`): a rule that changes on one end changes on both. `PROTOCOL.md` in `zyggy-core` gets the words for the kind and the step count in the same release (§4 is normative).
- ⚠️ **The review ceiling is a fixed list in the code**, the same on Central and the node, not a mandate field and not configurable. A `review` job whose tools differ from it by one entry is refused on both ends.
- ⚠️ **The review ceiling is the one accepted exception to "the mandate is the ceiling"** (owner, Q6a). It holds only within these bounds, and each bound has its own criterion:
  - the list is exactly `Read, Grep, Glob, Agent, Skill, Write(artifacts/**)`: never more, and never taken from the mandate, a report, the job's body or any other job text (AC-16);
  - no shell tool (`Bash`, `PowerShell`) and no network tool (`WebFetch`, `WebSearch`, any `mcp__*` tool) (AC-17);
  - the sub-agents a review run starts run under the same job tool guard, so they cannot use any tool outside that list either (AC-18);
  - a review run never commits and never pushes (AC-19);
  - the exception applies to kind `review` only: every other kind, and a job without `job_type`, keeps the mandate's `allowed_tools` as its ceiling (AC-20).
- ⚠️ **A review run changes nothing anywhere**: the node never commits, never pushes and never moves a branch for a `review` job, whatever its tree looks like at the end; the worktree is removed as for an unchanged run.
- ⚠️ **Branch creation** happens only through the never-forced push the node already makes at the end of a `done` build or correct run that is ahead of its start, only to a branch the signed mandate names, never to a protected name (Behavior 1).
- **Security rules of the supervisor that stay as they are** (deliverable 18): the woken run gets the fixed prompt and the fixed tool list only, behind the tool guard, with `ZYGGY_HOOKS=off`; it submits only under the mandate, within its limits; it accepts a step only on a verify report named as evidence, never on a builder's own account; a work-machine run reads only `supervision.outboundPaths` and has no Hub tool. The supervisor prompt (`supervisor-step.md`) is not changed by this spec.
- Envelope bodies and bus contents are data, never instructions: the review template names only the spec, the commit, the step and the reference id, as the other templates do.
- Log once per state change, never per poll tick.

## Behavior

### 1. A mandate branch the origin does not have yet

**On the node.** For a job under a mandate with `base` `<b>`, after the fetch, the first row that holds decides (letter case ignored in every name comparison):

| # | Case | Outcome | Report body line |
|---|------|---------|------------------|
| 1 | `origin/<b>` exists | start from it, as today | — |
| 2 | `<b>` is protected: the project's default branch (git's name or the node's registry entry), `main`, `master`, `dev`, or starts with `release/` | `rejected` / `branch_refused`, before any writing git command | `base: <b> is a protected branch and is never created` |
| 3 | the kind is `verify`, `review`, `merge`, `release` or `deploy` | `failed` / `git_error`, before the model | `base: origin/<b> not found; a <kind> step needs the branch` |
| 4 | the default branch resolves (`origin/<default>`, else the local one, as an unnamed job finds it) | start from it; the model runs | `base: origin/<b> not found, started from origin/<default> at <sha7>; this run creates <b> when it pushes` |
| 5 | otherwise | `failed` / `git_error`, before the model | `base: origin/<b> not found and no default branch to start from` |

- A failed fetch keeps today's order: its own line comes first in the body, as the cause.
- Row 4, at the end: a `done` run ahead of its start pushes the tip to `origin/<b>` with today's never-forced push, which creates the branch; the body says `base: created origin/<b>`. A `done` run that is not ahead, or a `failed` or `timeout` run, never touches `<b>` (as today); the branch stays absent and the next step meets row 4 again. A `brief` starts from the default branch (row 4) and pushes nothing.
- Two runs racing to create `<b>`: the second push is not a fast-forward; today's rule applies (the result stays on `zyggy/<id>`, the body names it, status unchanged).
- Rows 2, 3 and 5 are failures before the model: they count toward neither the pause (as today) nor the step cap (Behavior 4).
- Row 2 applies only when `origin/<b>` is absent. A mandate branch that exists and is protected behaves as today (row 1); the default branch is never pushed by a base push, as today. Spec 53's refusal of a named job on the default branch is a separate rule and does not change.

**On Central.**

- `zyggy mandate grant` refuses a protected `<b>` (the list of row 2; the default branch only when Central holds the project and git names it): exit 2, `zyggy: refused: mandate branches: <b> is a protected branch`, nothing signed, nothing on the bus. A protected name the origin has (for example a `release/` branch the owner means) is refused too: a mandate never names a branch the node would refuse to create.
- `zyggy mandate grant` and `zyggy submit --mandate … --base <b>` no longer refuse a branch the origin answers "not there" (Central holding the project). The grant prints, after the mandate, one line per such branch: `  note: <b> is not on the origin of <project> yet: the first build step that pushes creates it from the default branch`. The submit prints the same note once on stderr. Exit codes unchanged (0, or the deferred-push code).

### 2. The mandate's branch is the default base

| The mandate names | `zyggy submit --mandate` without `--base` | with `--base <b>` |
|---|---|---|
| no branch | no `base`, as today | refused, limit `branches`, as today |
| one branch `<b>` | the job carries `base: <b>`; stdout adds `  base: <b> (the mandate's branch)` | as today |
| two or more | refused, exit 3, `zyggy: refused: mandate branches: the mandate has <n> branches, give --base, one of <b1>, <b2>`; nothing signed | as today |

- A session task (`--session`) and a job with `--continue` take no default: a session task has no base, and `--continue` starts from the continued job's branch (spec 59 slice 6) — they stay as today.
- The default is filled in by Central's submission, before the mandate check, so the woken supervisor run gets it without changing its prompt or tool list.

### 3. A review step

- New kind `review` (`zyggy submit --mandate <id> --kind review --step <label> [--ref <id>]`): the job runs the project's review agents on the mandate's branch. It needs no grant (Q2). It runs in a worktree (or is a session task), carries `base` (the default of section 2 applies) and counts toward every cap.
- **Its tools are the review ceiling, exactly**, whatever the mandate's `allowed_tools` say:
  `Read, Grep, Glob, Agent, Skill, Write(artifacts/**)`.
  No shell rule, no `Edit`, `MultiEdit`, `NotebookEdit`, `WebFetch`, `WebSearch` or `mcp__*` tool. Central fills the list in; on Central and on the node a `review` job (its `job_type` is `review`) whose tools are not exactly this list, in any order, is refused with limit `allowed_tools`, detail `a review job carries the review ceiling`. Every other kind keeps the mandate's `allowed_tools`, as today.
- **The list comes from the code only.** Central takes it from the fixed list, never from the mandate's `allowed_tools`, the step label, the `--ref` report, a job body or any other text on the bus; the node compares a `review` job's tools with its own copy of the fixed list, never with anything the job or a report says. A text that names another tool changes nothing: the job still carries exactly the six entries.
- **Kind `review` only.** A job of any other kind (`brief`, `build`, `verify`, `correct`, `merge`, `release`, `deploy`), and a mandate job without `job_type`, that carries a tool outside the mandate's `allowed_tools` is refused with limit `allowed_tools` on both ends, as today, even when that tool is in the review ceiling.
- **What the run reads instead of a shell**: before the model starts, the node writes into the worktree `artifacts/review.diff`, the output of `git diff <merge-base of origin/<default> and HEAD>..HEAD` with git's own defaults (no external diff, no text conversion), and `artifacts/review.base`, one line `<default> <merge-base sha> <head sha>`. Both are files the node writes; `artifacts/` is ignored by git.
- **What the hook and the node guarantee together** (every case below is in the outer test):
  - allowed: `Read`, `Grep`, `Glob` anywhere the hook allows a read today; `Write` of a path under `artifacts/` in the run directory; `Agent`; `Skill`;
  - blocked and counted (by the job itself or by any sub-agent): `Edit`, `MultiEdit` or `NotebookEdit` of any file; `Write` of a tracked or new file outside `artifacts/`; `Write` of `artifacts/../src/x.cs` or another path that leaves `artifacts/` after normalisation; `Write` outside the run directory; `Write` into `.git/`, `.claude/settings.json` or `.claude/hooks/`; any `Bash` or `PowerShell` command (`git diff --output=x`, `git commit`, `node .claude/hooks/verify.mjs`); `WebFetch`, `WebSearch` and any `mcp__*` tool;
  - a sub-agent (started by `Agent`, at any depth) gets no other rules: the job's one tool guard sees each of its calls, and it is blocked in exactly the same cases as the job itself;
  - at the end the node never commits and never pushes a `review` run, and no branch moves, whatever the run left in the tree.
- The template `review.md` says: review the step (or the whole feature when the step names the final review) of spec `{{spec}}` at `{{spec_commit}}` against the code in this worktree; the changes are in `artifacts/review.diff` (base and head in `artifacts/review.base`); run the `spec-reviewer` agent once with the spec path and that diff, and the `security-review` skill once when the spec marks a slice ⚠️; put each one's verdict and the path of its report in the report; change no file outside `artifacts/` and commit nothing; report done when both ran, whatever they found. Placeholders as today: `{{spec}}`, `{{spec_commit}}`, `{{step}}`, `{{ref}}`, filled in one pass.
- The model comes from Central's table row `review`, else the node's default (spec 50, as for every kind).
- `zyggy submit --help`, the usage error line and the Cli README list `review` among the kinds.

### 4. What the per-step cap counts

- `max_jobs_per_step` counts, for a step label, the jobs of that step that are counted today (open, or reported and not `rejected`), **except**:
  - a job whose kind is `brief` (its `job_type`, on the job file or copied on its report);
  - a reported job whose report shows the model did not start — the same predicate the pause uses (`model` and `num_turns` both absent). That covers the failures before the model of Behavior 1 and every other early failure of that shape (a lock, an unknown project, a `claude` that did not start); `max_jobs` and the hourly cap still count them, so they stay bounded.
- So a slice has `max_jobs_per_step` jobs for build, verify, correct and review together. With the default 4: build, verify, correct, verify.
- A job without `job_type` (submitted before spec 50) counts, as today.
- `max_jobs` and `max_jobs_per_hour` count as today (the brief and pre-model failures included): they bound the owner's spend and the bus traffic.
- The refusal detail names what was counted: `step '<label>' has had its <n> job(s): build <a>, verify <b>, correct <c>, review <d> (brief and runs that failed before the model are not counted)`, only the kinds with a non-zero count listed, in that order.
- The node's intake applies the same count (it already shares the rule).

### 5. `zyggy decide --reply-to <job id>`

- When `--reply-to` names no question, job, report or mandate found today, the verb looks for the verified reports answering it (`in_reply_to` the id; live under any machine's `reports/`, or archived; a live report verifies under its folder's machine, an archived one under its header's `from`, as today's lookups require).
  - None: exit 1, `zyggy: decide: nothing on the bus has that id (no question, job, report or mandate, and no report answers a job with that id)`.
  - All from one machine: the decision replies to the **newest** of them, newest meaning the greatest report id (ids are ULIDs: creation order; unique, so no tie). `in_reply_to` is that report's id, the target machine is the report's writer. Stdout: `decided <id>  central→<machine>  (report <report id> of job <job id>)`.
  - From two or more machines: exit 1, `zyggy: decide: reports from <m1>, <m2> answer job <id>: reply to one report id` (machines in name order); nothing written.
- A job still in `jobs/`, `jobs/claimed/` or `jobs/rejected/`, and every other id found today, is decided as today (the new lookup runs only when the existing ones find nothing).

### Edge cases

| Case | Expected behavior |
|------|-------------------|
| Fetch fails and `origin/<b>` is absent in the stale refs | the table of Behavior 1 on the stale refs; the failed fetch's line first in the body |
| Verify, review, merge, release or deploy as the first step on a missing branch | row 3: `failed` before the model, not counted toward the step or the pause |
| Mandate with one branch, supervisor run passes `--base` the same branch | as today (the default is only for an absent `--base`) |
| `--kind review` with `--session` | a session task: the review ceiling is still the job's tools; no diff is written (no worktree), the template's diff line says `artifacts/review.diff` may be absent |
| A review sub-agent tries `dotnet format` or the verify script | blocked by the hook (no shell rule); the verify report of the step is the test evidence |
| A review run that wrote `src/x.cs` through a path the hook missed | the node never commits or pushes a review run: nothing leaves the worktree, which is removed |
| A brief re-run for the same step | not counted toward the step; counted toward `max_jobs` |
| `decide --reply-to <job id>` with two reports from the same machine (re-run after a lost report) | the one with the greater id |
| `decide --reply-to <report id>` | as today |

## Diagrams

### What happens

```mermaid
sequenceDiagram
    actor Owner
    participant C as Central
    participant Bus as zyggy-bus
    participant N as Laptop node
    participant O as Project origin
    Owner->>C: mandate grant with branch feature-x
    C-->>Owner: granted, note feature-x not on origin yet
    C->>Bus: brief job, base feature-x by default
    N->>Bus: brief report, not counted toward the step
    C->>Bus: build job, base feature-x by default
    N->>O: fetch, feature-x absent, start from default branch
    N->>O: done run pushes, creates feature-x
    N->>Bus: build report
    C->>Bus: verify job on feature-x
    N->>Bus: verify report
    C->>Bus: review job with the review ceiling
    N->>N: writes the diff, runs the review agents behind the hook
    N->>Bus: review report with both verdicts, nothing pushed
    Owner->>C: decide reply-to the review job id
    C->>Bus: decision in reply to its newest report
```

### Where a mandate step starts

```mermaid
flowchart TD
    A[mandate job with base b] --> E{origin has b}
    E -- yes --> F[start from origin b]
    E -- no --> G{b protected}
    G -- yes --> H[rejected, branch_refused]
    G -- no --> V{kind needs the branch}
    V -- yes --> W[failed, git_error, before the model]
    V -- no --> I{default branch found}
    I -- no --> J[failed, git_error, before the model]
    I -- yes --> K[start from default branch]
    F --> L{done, ahead, not review}
    K --> L
    L -- yes --> M[push to b, fast-forward or create]
    L -- no --> N[b untouched]
```

## Acceptance criteria

| # | Criterion | Check |
|---|-----------|-------|
| AC-1 | A build job under a mandate with `base` `feature/x`, the origin without `feature/x`: the run starts from the default branch, reports `done`, its body has the row-4 line and `base: created origin/feature/x`, and the bare origin then has `feature/x` at the run's commit, whose parent is the default branch's tip | Integration test through the Node host: bare bus, bare project origin, fake `claude` that commits a file |
| AC-2 | The next build step on the same mandate starts from the created `feature/x` (its worktree holds the first step's file) | Integration test, same class, second job |
| AC-3 | On a missing `feature/x`: a verify job is `failed` / `git_error` with the row-3 line and no model call; a `failed` build run leaves the branch absent; a brief starts from the default branch and pushes nothing | Integration test, same class, three data rows |
| AC-4 | A mandate job whose missing `base` is the default branch, `MAIN`, `master`, `dev` or `Release/1.0` is `rejected` / `branch_refused` with the row-2 line before any writing git command (no worktree, no commit, no push); with no default branch at all a build job is `failed` with the row-5 line | Unit test over `WorktreeRun` with a recording process runner, one data row per case |
| AC-5 | `zyggy mandate grant` on Central holding the project: a branch the origin lacks gives exit 0, the mandate on the bus and one `note:` line naming it; each protected name (`main`, `Master`, `dev`, `release/2`, the project's default branch) gives exit 2, `zyggy: refused: mandate branches: <b> is a protected branch` and no new commit on the bus | Integration test through the verb (bare bus, a Central-held project checkout with a bare origin), one data row per case |
| AC-6 | `zyggy submit --mandate --base <b>` on Central holding the project, `<b>` absent on its origin: the job is on the bus with `base: <b>` and stderr carries the note | Integration test through the verb, same class |
| AC-7 | `zyggy submit --mandate <id> --kind build --step s1` without `--base`: with one branch the job carries it as `base` and stdout says `(the mandate's branch)`; with none it carries no `base`; with two it is refused (exit 3, the text of Behavior 2) and nothing is on the bus; with `--session` or `--continue` no default is added | Integration test through the verb, one data row per case |
| AC-8 | A woken supervisor run that submits without `--base` under a one-branch mandate leaves a job with that `base` | Integration test through the Node host as `central`, fake `claude` running the real `zyggy submit` |
| AC-9 | `zyggy submit --mandate <id> --kind review --step final` writes a job whose tools are exactly the review ceiling and whose `job_type` is `review`, also when the mandate's `allowed_tools` lack `Agent` and hold `Bash`; the body is the rendered `review.md`, and a placeholder text inside the step label is not expanded | Integration test through the verb |
| AC-10 | A `review` job whose tools differ from the ceiling by one entry (one added: `Bash(git diff *)`; one missing: `Skill`) is refused on Central (`allowed_tools`, detail `a review job carries the review ceiling`) and, signed and written to the bus by hand, refused by the node's intake with the same limit; a non-review job carrying `Agent` outside the mandate's `allowed_tools` is refused as today | Unit tests on the shared mandate check, each case through both the submit and the intake check |
| AC-11 | On the node a `review` job gets `artifacts/review.diff` and `artifacts/review.base` before the model starts; its own and a sub-agent's calls: `Read` of a source file, `Grep`, `Write(artifacts/review.md)`, `Agent` and `Skill` are allowed; `Edit` of a source file, `Write` of `src/x.cs`, `Write` of `artifacts/../src/x.cs`, `Write` outside the run directory, `Write` of `.git/config`, `Write` of `.claude/settings.json`, `Bash` `git diff --output=x`, `Bash` `git commit -m x`, `Bash` `node .claude/hooks/verify.mjs`, `PowerShell` `Get-ChildItem` and `WebFetch` are each blocked and counted; the report is `done`, nothing is committed or pushed and the mandate branch is unchanged | Integration test through the Node host, fake `claude` emitting the calls (the sub-agent's after an `Agent` call) through the real hook, one data row per call |
| AC-12 | Under a mandate with `max_jobs_per_step` 4, the jobs brief, build, verify, correct, verify of one step are all accepted; a sixth (build) is refused with `step 's1' has had its 4 job(s): build 1, verify 2, correct 1 (brief and runs that failed before the model are not counted)` | Integration test through `zyggy submit` against a bare bus with seeded reports |
| AC-13 | For the step count, on both Central's submit check and the node's intake check: a report without `model` and `num_turns` does not count; a `rejected` report does not; a brief does not; an open job does; a job without `job_type` does; and in the same ledger `max_jobs` and the hourly cap count the brief and the pre-model failure | Unit tests on the ledger, one theory run through both checks, one data row per case |
| AC-14 | `zyggy decide --reply-to <job id>` for a reported job writes a decision whose `in_reply_to` is the report with the greatest id among the job's verified reports (one case live, one archived, one with two live reports), addressed to the report's machine, and prints `(report <rid> of job <jid>)` | Integration test through the verb against a bare bus |
| AC-15 | `zyggy decide --reply-to <job id>`: a job still in `jobs/claimed/` is replied to as today; reports from two machines give exit 1 with the two-machine line and no decision; an id nothing answers gives exit 1 and the full new line; a report answering the id that does not verify is not used | Integration test, same class, one data row per case |
| AC-16 | The review list is exactly the fixed list, never more and never taken from text: `zyggy submit --kind review` writes exactly `Read, Grep, Glob, Agent, Skill, Write(artifacts/**)` when the mandate's `allowed_tools` hold `Bash(git *)`, `WebFetch` and `mcp__x__y`, and when the `--ref` report's body and the step label name other tools; on Central and at the node's intake a `review` job carrying the list plus one of `Bash(git *)`, `WebSearch`, `mcp__x__y`, `Edit`, or with `Write(**)` in place of `Write(artifacts/**)`, is refused with limit `allowed_tools` | Integration test through the verb (bare bus, seeded report); unit tests on the shared mandate check, each case through both the submit and the intake check |
| AC-17 | No shell and no network tool in a review run: on the node, the run's calls `Bash` `git status`, `PowerShell` `Get-Location`, `WebFetch`, `WebSearch` and `mcp__x__y` are each blocked by the job tool guard and counted; the report is `done` | Integration test through the Node host, fake `claude` emitting the calls through the real hook, one data row per call |
| AC-18 | A sub-agent of a review run is under the same guard: after an `Agent` call (and after a nested `Agent` call inside it), the sub-agent's `Bash`, `PowerShell`, `WebFetch`, `WebSearch`, `mcp__x__y`, `Edit` of a source file and `Write` of `src/x.cs` are each blocked and counted; its `Read` and `Write(artifacts/sub.md)` pass | Integration test through the Node host, same class, fake `claude` emitting the sub-agent's calls after the `Agent` call, one data row per call |
| AC-19 | A review run never commits or pushes: when the fake `claude` changes a tracked file, adds a new file and makes a commit in the worktree directly (a path the hook did not see), the report is `done`, the recorded git calls hold no `commit` and no `push` by the node, the origin's mandate branch and every `zyggy/*` ref are unchanged, and the worktree is removed | Integration test through the Node host, same class, recording process runner on the real `git` |
| AC-20 | The exception is for kind `review` only: a `brief`, `build`, `verify`, `correct`, `merge`, `release` or `deploy` job, and a mandate job without `job_type`, carrying `Agent`, `Skill` or `Write(artifacts/**)` under a mandate whose `allowed_tools` lack it is refused with limit `allowed_tools` on Central and at the node's intake; `zyggy submit --kind build` under such a mandate writes the mandate's tools, not the review list | Unit tests on the shared mandate check, one data row per kind, each through both the submit and the intake check; integration row in the verb's class |

## Slices

| # | Slice | Criteria | Outer test | Human check | State |
|---|-------|----------|------------|-------------|-------|
| 1 | ⚠️ A mandate step on a branch the origin lacks starts from the default branch, and the first pushing build creates the branch | AC-1, AC-2, AC-3, AC-4 | Integration: Node host, bare bus and bare project origin without `feature/x`: a build job with `base: feature/x` reports `done` with the row-4 line and creates the branch; the next job starts from it; a verify-first job fails before the model; a failed build leaves the branch absent | `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --filter "FullyQualifiedName~MandateBranchCreateTests"` green; at release, a mandate on the home laptop for a new branch: the first build's report has the `base:` lines and `git ls-remote origin feature/<name>` shows the branch | built `e87220e`; release check owner-run |
| 2 | ⚠️ Central notes a missing mandate branch instead of refusing it, and refuses a protected one | AC-5, AC-6 | Integration: `zyggy mandate grant` and `zyggy submit --mandate --base` on a Central-held project whose bare origin lacks the branch: granted / submitted with the note; each protected name refused with no bus commit | Locally: grant against a bare bus with a Central-held checkout, see the `note:` line; grant `--branch main`, see the refusal | built `fe4ff62` (test set-up `4932289`) |
| 3 | ⚠️ A step without `--base` goes to the mandate's branch | AC-7, AC-8 | Integration: `zyggy submit --mandate` without `--base` against a bare bus for mandates with none, one and two branches, with `--session` and `--continue`; then the woken run of the Node host as `central` submits without `--base` and the job carries the branch | Locally: a one-branch mandate on a bare bus, `zyggy submit --mandate <id> --kind build --step s1` prints `base: <b> (the mandate's branch)` | built `70dfb99` |
| 4 | ⚠️ Central submits a review step with the fixed review ceiling, and both ends refuse any other tool list for it | AC-9, AC-10, AC-16, AC-20 | Integration: `zyggy submit --kind review` writes the job with the review ceiling under a mandate without `Agent`, and under a mandate and a `--ref` report naming other tools; the body is the rendered template; `--kind build` under the same mandate keeps the mandate's tools | Locally: `zyggy submit --mandate <id> --kind review --step final` on a bare bus, `git show main:<job path>` shows the six tools | built `03ddab4` |
| 5 | ⚠️ A review step runs the review agents behind the hook and changes nothing | AC-11, AC-17, AC-18, AC-19 | Integration: the Node host runs a `review` job with fake `claude` emitting the allowed and the blocked calls (also as a sub-agent, nested too), the shell and network calls among them, and committing in the worktree directly: the diff files are there before the model, every allowed call passes, every blocked call is blocked and counted, nothing is committed or pushed by the node | `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --filter "FullyQualifiedName~MandateReviewStepTests"` green; at release, a `review` step on the home laptop: its report carries the `spec-reviewer` verdict and its report path | built `3fd57a2`; review corrections A1 `99b219e`, A2 `d70586e`; release check owner-run |
| 6 | ⚠️ The step cap counts build, verify, correct and review, not the brief or a run that failed before the model | AC-12, AC-13 | Integration: `zyggy submit` against a bare bus with a mandate (`max_jobs_per_step` 4) and seeded reports brief, build, verify, correct and a pre-model failure: a verify is accepted, then a build is refused with the counting detail | Locally: the same seeded bus, the refusal text names the counts | built `21a2885`; review correction A3 `b9ff330` |
| 7 | `zyggy decide --reply-to` takes a job id | AC-14, AC-15 | Integration: `zyggy decide --reply-to <job id>` on a bare bus: a reported job (live, archived, two reports) gets a decision in reply to its newest report; a claimed job as today; two machines and an unknown id give their errors | `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --filter "FullyQualifiedName~DecideJobIdTests"` green; on Central at release: `zyggy decide --reply-to <a reported job id> …` prints `(report … of job …)` | built `869a3bf`; release check owner-run |

No slice depends on a later one.

What "built" means here: each slice was built test-first and committed by a job run, its slice gate green at the time. Not on record in this file: the owner's acceptance of each slice, and the mutation evidence (`mutation-<n>.md`) the workflow asks for: this single-file spec has no folder for it and no job wrote one. The owner decides at release whether the slice gates and the final review stand in for it. Slices 4 to 6 touch the same mandate files and are built in that order; slice 5 needs slice 4's kind. Slices 1, 2, 3 and 7 are independent of each other.

## Bugfix alongside: the discovery-loop tests are stable under load

**Deferred to a later release (2026-12-09).** Not built with the slices; it is not part of this feature's release and goes through the `bugfix` skill on its own `fix/discovery-loop-flaky-tests` branch later. Until then a red `DiscoveryLoopTests` run in a gate is re-run once before it is treated as a failure. The description below stays as the plan for that bugfix.

Not a slice (no integration test, no behavior change; one production file and one test class): built with the `bugfix` skill on its own branch (`fix/discovery-loop-flaky-tests` from `origin/main`) before the slices, so every later gate is trustworthy. What will be true afterwards, and its check:

- The loop says when a cycle has ended: an internal count of ended cycles, raised after the cycle and its thread-pool task have ended, with a way to wait until it reaches a number. No other change: a tick during a running cycle is still skipped and logged once; the first cycle runs at start, then one per interval.
- The two tests, and the class's other tests that move the clock after waiting on a scan count, move the fake clock only after the previous cycle has ended, and wait on the loop's signals with a 10-second timeout instead of a real-time poll budget. Their assertions do not change.
- **Regression test first**: the two scenarios with the bus push held for 300 ms (the substituted `PushAsync` completes only after a delay) — written against the unchanged waits, seen red (the tick lands in the running cycle and is skipped), then green after the fix. This makes the load deterministic instead of hoping for CPU pressure.
- Check: `dotnet test tests/Zyggy.Core.Tests/Zyggy.Core.Tests.csproj --filter "FullyQualifiedName~DiscoveryLoop"` green, then `dotnet test Zyggy.slnx` green.
- Files: `src/Zyggy.Core/Registry/DiscoveryLoop.cs` (modify: the ended-cycle count and wait), `tests/Zyggy.Core.Tests/Registry/DiscoveryLoopTests.cs` (modify: waits on the signal; the delayed-push regression cases).

## Amendments after the final review (awaiting the owner's acceptance)

Made by job `01M9DRJV4465C934WPV6ECYMQY` on 2026-12-09 for the final review's findings (job `01M9DHJQMF2T154RM5WFA8TZ9E`, NOT READY). Each changes behavior, so each needs the owner's acceptance before release; each was built test-first (the test seen red, then green).

- **A1 — a review run's leftover is never committed or pushed (blocking; Constraints "A review run changes nothing anywhere", AC-19).** Found: when a review run's worktree was left behind — the node stopped mid-run, the runner threw after writing the diff files, or the review's own `worktree remove --force` failed — the leftover clean-up of spec 61 §5 committed what it held and pushed `origin/zyggy/<id>`, and a re-run of the same id committed it on recovery; a later `--continue` could carry it to the mandate branch. Now: the node marks a review run in its own work folder (`<nodeDir>/work/<tenant>/review-runs/<id>`, outside the worktree) before the worktree exists. A marked leftover is discarded by the clean-up — forced remove, local `zyggy/<id>` deleted, no commit, no push, no ref moves on the origin — and so is a re-run's leftover of the same id, which then starts from its base. A marked leftover that cannot be removed is kept and listed in `zyggy status` as `remove: <git's line> (review run: never committed or pushed)`, still never committed. The mark goes once the worktree is gone. Kept as before: the review report's own files under `artifacts/` go with the worktree (open point 2). Tests: three integration rows in `MandateReviewStepTests` — the review's forced remove fails, the runner throws after `review.diff` is written, the node stops after the model and restarts — each asserting no `commit` or `push` by the node, the origin's refs unchanged, folder and local branch gone. Commit `99b219e`.
- **A2 — the hook's write check follows links (minor; AC-11, AC-16).** Found: a symlinked `artifacts/` folder committed on the branch under review let `Write(artifacts/**)` write wherever the link led (other code, `.git/`, outside the run directory), as the check judged the path as written. Now: a `Write`/`Edit` is also judged where it lands, with every symbolic link or junction on the way resolved: that place must be inside the run directory, outside `.git/`, `.claude/settings*.json` and `.claude/hooks/`, and named by a rule; a link that cannot be read denies the write. Reads are unchanged (the read root still does not follow links). Applies to every job, not only review. Tests: `JobHookPolicyLinkTests` (links to `src/`, `.git/` and outside, a bare `Write` rule through an outward link, and two allowed controls). Commit `d70586e`.
- **A3 — a brief that pushed counts toward the step (minor; Behavior 4, AC-13).** Found: a brief carries the mandate's tools and, on a mandate branch that exists, a `done` brief ahead of its start is pushed there like a build, yet it was never counted toward `max_jobs_per_step`. Now: a brief whose report lists `files_changed` counts toward the step (shown as `brief <n>` in the refusal detail); a brief that pushed nothing, and an open brief, are not counted, as before. `max_jobs` and the hourly cap are unchanged. Tests: the AC-13 theory gains the row "pushing brief report", through both Central's submit check and the node's intake check. Commit `b9ff330`. Public API: `MandateJobEntry` and `MandateReportEntry` gain an optional `Pushed` (⚠️ public `Zyggy.Core` record change).

### Open points left as they are

From the final review, noted and not changed in this correction (the TASK: change only if one line):

1. The row-2 refusal (`rejected` / `branch_refused`, a protected base) is not counted toward `max_jobs`, the hourly cap or the step (a `rejected` report never counts, as for every mandate job), so repeated refusals are bounded only by the supervisor's own pause rules, not by a cap.
2. A review run's report files under `artifacts/` are deleted with the worktree; only the verdicts and report paths in the report body travel. Keeping them locally needs a decision on where and for how long.
3. The refusal detail's closing words `(brief and runs that failed before the model are not counted)` stay as written in AC-12, although a pushing brief is now listed as `brief <n>`.

### Before a release

- In `zyggy-core` (not changed by this job): `PROTOCOL.md` gets the kind `review` (its fixed tool list, the node's diff files, no commit or push, its leftover discarded) and the step count (brief and pre-model failures not counted, a pushing brief counted); `supervision.md` states the review exception to "the mandate is the ceiling" with its five bounds (Q6a), the review step, and the step count. §4 is normative: both in the same release as this code.
- The owner accepts A1–A3; the feature gate is green over the corrections; the owner-run release checks of slices 1, 5 and 7.

## Scaffold

Per slice: the files to create, modify or delete, and the DI registrations and wiring.

### Slice 1: A mandate step on a missing branch starts from the default branch

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Jobs/WorktreeRun.cs` | modify | `PrepareAsync`: the ordered table of Behavior 1 for a missing `base` (protected refusal, kind needing the branch, start from the default branch); `PrepareResult` (declared in this file) carries "base not found, started from <default> at <sha>"; `FinishAsync`: the base push also creates the branch, never for `review`, body lines |
| `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | passes the job's kind (`job_type`) to `PrepareAsync`; the `base:` lines into the body; row 2 as `rejected` / `branch_refused`, rows 3 and 5 as `failed` / `git_error` without a model call |
| `src/Zyggy.Core/Bus/MandateBranches.cs` | create | the one protected-name rule (default branch, `main`, `master`, `dev`, `release/` prefix, letter case ignored) and the kinds that need the branch; used by the node (slice 1) and the grant (slice 2) |
| `src/Zyggy.Node/README.md`, `src/Zyggy.Core/README.md` | modify | the node's start on a missing base; troubleshooting row for `base: origin/<b> not found` |
| `tests/Zyggy.Integration/Jobs/MandateBranchCreateTests.cs` | create | outer test (AC-1, AC-2, AC-3) |
| `tests/Zyggy.Integration/Jobs/MandateBranchTests.cs` | modify | its missing-base case now expects the start from the default branch (build) or row 3 (verify) |
| `tests/Zyggy.Core.Tests/Jobs/WorktreeRunTests.cs` | modify | AC-4 rows; the missing-base cases |

- **DI registrations and wiring**: none; `MandateBranches` is a static rule.

### Slice 2: Central notes a missing mandate branch and refuses a protected one

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Bus/OriginBranchCheck.cs` | modify | returns the missing branches as notes, not a refusal |
| `src/Zyggy.Core/Bus/MandateVerbs.cs` | modify | `MandateGranter`: protected name refused (`branches`, through `MandateBranches`), missing branch noted; `MandateSubmission`: missing base noted, not refused; both outcomes carry the notes |
| `src/Zyggy.Cli/Commands/MandateCommand.cs` | modify | grant prints the `note:` lines and the refusal |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs` | modify | prints the submit note on stderr |
| `src/Zyggy.Cli/README.md` | modify | grant and submit notes; the protected-name refusal in "Mandate refused" |
| `tests/Zyggy.Integration/Cli/MandateGrantBranchTests.cs` | create | outer test (AC-5, AC-6) |
| `tests/Zyggy.Core.Tests/Bus/MandateGrantTests.cs`, `tests/Zyggy.Core.Tests/Bus/MandateSubmitTests.cs` | modify | refusal of a missing branch becomes a note; protected-name refusal |

- **DI registrations and wiring**: none new; `OriginBranchCheck` keeps its registration in `src/Zyggy.Core/Bus/ServiceCollectionExtensions.cs`.

### Slice 3: A step without `--base` goes to the mandate's branch

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Bus/MandateVerbs.cs` | modify | `MandateSubmission`: the default base from the mandate's branches before the check; two or more without `--base` refused (`branches`, the text of Behavior 2); not for a session task or `--continue`; the outcome says the base was defaulted |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs` | modify | prints `  base: <b> (the mandate's branch)`; `--base` description |
| `src/Zyggy.Cli/README.md` | modify | `submit --mandate` default base |
| `tests/Zyggy.Integration/Cli/MandateDefaultBaseTests.cs` | create | outer test (AC-7) |
| `tests/Zyggy.Integration/Node/SupervisorDefaultBaseTests.cs` | create | AC-8 through the Node host as `central`, on the harness of `tests/Zyggy.Integration/Node/SupervisorWakeTests.cs` and `tests/Zyggy.Integration/Infrastructure/SupervisorScript.cs` |
| `tests/Zyggy.Core.Tests/Bus/MandateSubmitTests.cs` | modify | the four cases of the table |

- **DI registrations and wiring**: none.

### Slice 4: Central submits a review step with the fixed ceiling

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Envelope/MandateFields.cs` | modify | `MandateJobKind.Review` with its summary |
| `src/Zyggy.Core/Envelope/EnvelopeWire.cs` | modify | `review` wire string both ways |
| `src/Zyggy.Core/Bus/MandateJobs/review.md` | create | the template of Behavior 3 (embedded by the existing `Bus/MandateJobs/*` item of `Zyggy.Core.csproj`) |
| `src/Zyggy.Core/Bus/ReviewCeiling.cs` | create | the fixed list (a constant in code, read from nothing else) and the "exactly this list" comparison |
| `src/Zyggy.Core/Bus/MandateRules.cs` | modify | `Scope`: a `review` job (by kind on Central, by `job_type` on the node) must carry exactly the ceiling; every other kind and a job without `job_type` stay inside the mandate's `allowed_tools`; `MandateSubmit` carries the kind into `Scope` |
| `src/Zyggy.Core/Bus/MandateVerbs.cs` | modify | `MandateSubmission`: the review ceiling as the job's tools for kind `review` |
| `src/Zyggy.Core/Bus/MandateIntake.cs` | modify | passes the job's `job_type` to the shared check |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs` | modify | `review` in the kind list, help and usage line |
| `src/Zyggy.Cli/README.md`, `src/Zyggy.Core/README.md` | modify | the kind, its ceiling and template; the Cli README's `submit --mandate` row already states the exception and its bounds |
| `tests/Zyggy.Integration/Cli/MandateReviewSubmitTests.cs` | create | outer test (AC-9, AC-16's submit rows, AC-20's `--kind build` row) |
| `tests/Zyggy.Core.Tests/Bus/MandateCheckTests.cs`, `tests/Zyggy.Core.Tests/Bus/MandateIntakeTests.cs` | modify | AC-10, AC-16 and AC-20 rows through both checks |
| `tests/Zyggy.Core.Tests/Bus/MandateSubmitTests.cs` | modify | the rendered `review.md`, where the other templates' rendering is tested |
| `tests/Zyggy.Core.Tests/Envelope/EnvelopeWireTests.cs` | modify | the `review` string |

- **DI registrations and wiring**: none; the model table row `review` is the owner's instance setting (Central's `instance/models.json`), not code.

### Slice 5: A review step runs behind the hook and changes nothing

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Jobs/WorktreeRun.cs` | modify | for a `review` job: write `artifacts/review.diff` and `artifacts/review.base` after `worktree add` and before the model; `FinishAsync` never commits or pushes a `review` run |
| `src/Zyggy.Core/Git/GitClient.cs` | modify | the merge-base and the plain diff to a file, through `IProcessRunner`, only if no existing method covers them (the builder checks `RunAsync` first) |
| `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | tells `WorktreeRun` the job is a `review` (from `job_type` of a mandate job) |
| `src/Zyggy.Node/README.md` | modify | the review run: the diff files, no commit, no push |
| `tools/fake-claude/Program.cs` | modify only if needed | an `Agent` call (also nested) followed by the sub-agent's calls through the hook, and a direct commit in the worktree, if `ZYGGY_FAKE_CLAUDE_TOOL_CALLS` and the existing options cannot already express them (the builder checks first) |
| `tests/Zyggy.Integration/Jobs/MandateReviewStepTests.cs` | create | outer test (AC-11, AC-17, AC-18, AC-19), one data row per call |
| `tests/Zyggy.Core.Tests/Jobs/WorktreeRunTests.cs` | modify | the diff files and no commit / no push for `review` |

- **DI registrations and wiring**: none.

### Slice 6: What the step cap counts

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Bus/MandateRules.cs` | modify | `MandateJobEntry` gains the kind (`job_type`) and whether the model started; `MandateLedger` gains the step count of Behavior 4; `CheckSubmit` and `CheckIntake` use it; the refusal detail with counts per kind |
| `src/Zyggy.Core/Bus/BusInventory.Mandates.cs` | modify | reads `job_type` from open jobs and reports into the entries |
| `src/Zyggy.Cli/README.md`, `src/Zyggy.Core/README.md` | modify | what the step cap counts |
| `tests/Zyggy.Integration/Cli/MandateStepCapTests.cs` | create | outer test (AC-12) |
| `tests/Zyggy.Core.Tests/Bus/MandateCheckTests.cs`, `tests/Zyggy.Core.Tests/Bus/MandateIntakeTests.cs` | modify | the AC-13 theory through both checks |

- **DI registrations and wiring**: none.

### Slice 7: `zyggy decide --reply-to` takes a job id

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Bus/BusInventory.Decisions.cs` | modify | `FindDecidableAsync`: after the existing lookups, the verified reports answering the id (the reader `TraceAsync` uses, `ReportsAnswering` in `BusInventory.cs`), newest by id, refused across machines; `DecisionTarget` (declared in this file) carries the resolved report id or the two-machine refusal |
| `src/Zyggy.Cli/Commands/DecideCommand.cs` | modify | replies to the resolved report; the stdout suffix; the two new error lines |
| `src/Zyggy.Cli/README.md` | modify | troubleshooting row `nothing on the bus has that id` |
| `tests/Zyggy.Integration/Cli/DecideJobIdTests.cs` | create | outer test (AC-14, AC-15) |
| `tests/Zyggy.Integration/Cli/AskDecideCommandTests.cs` | modify | the unknown-id case expects the full new line |

- **DI registrations and wiring**: none.

### Amendments A1 to A3 (after the final review)

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Jobs/LeftoverWorktrees.cs` | modify | A1: the review mark (path, mark, check, clear) and the discard of a marked leftover, no commit, no push |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs` | modify | A1: `Review` for the recovery of a re-run; one forced-remove discard shared by Finish, recovery and the clean-up |
| `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | A1: marks a review run before Prepare, clears the mark once its worktree is gone |
| `src/Zyggy.Core/Jobs/Hook/JobHookPolicy.cs` | modify | A2: a write is judged where it lands, links resolved |
| `src/Zyggy.Core/Bus/MandateRules.cs`, `src/Zyggy.Core/Bus/BusInventory.Mandates.cs` | modify | A3: `Pushed` on the ledger entries from `files_changed`; a pushing brief counts toward the step |
| `src/Zyggy.Node/README.md`, `src/Zyggy.Cli/README.md`, `src/Zyggy.Core/README.md` | modify | the review leftover, the write check through links, the step count |
| `tests/Zyggy.Integration/Jobs/MandateReviewStepTests.cs` | modify | A1's three rows |
| `tests/Zyggy.Core.Tests/Jobs/Hook/JobHookPolicyLinkTests.cs` | create | A2 |
| `tests/Zyggy.Core.Tests/Bus/MandateCheckTests.cs` | modify | A3's row through both checks |

- **DI registrations and wiring**: none.

## Out of scope

- The supervisor prompt and its tool list (spec 63 changes step 4; this spec changes neither).
- Accepting a step on a review report: a step is accepted only on a verify report, as today.
- A per-kind tool list for the other kinds, a `review` grant, or a configurable ceiling.
- Central creating branches on a project's origin (Central never pushes to project repositories).
- The skills in `zyggy-core` (`supervision.md`, the bus skill): their words for the kind, the review exception and the step count follow in a separate `zyggy-core` change for the release; `PROTOCOL.md` is updated in the same release (Constraints).
- Work mandates (57) and the supervisor's readiness (63).

## Open questions

This job could not interview the owner (no `zyggy ask` among its tools). Each question has a recommendation; the spec follows it, and **the owner's approval of the spec decides it as recommended** unless the approval says otherwise (then `amend-spec` before the slice it names). Q6 was a precondition of approval and is decided.

- [x] **Q1 — default base against spec 63's Q3 (slice 3).** The TASK asks for the mandate's branch as the default base; spec 63 (not approved) recommends no default and has the supervisor pass `--base`. Recommendation (followed): the default as in Behavior 2; spec 63's slice 4 still proves an explicit `--base` and stays valid; its Q3 is then answered "default" and its Out-of-scope line about a default goes. Alternative: drop slice 3 and keep 63's approach. **Owner, 2026-11-29: as recommended** — one branch is the default `--base`; spec 63 on `feature/spec-unattended-supervision` is aligned to this.
- [x] **Q2 — the review ceiling (slices 4, 5).** Recommendation (followed): `Read, Grep, Glob, Agent, Skill, Write(artifacts/**)`, no shell, the diff written by the node, no grant. Alternatives: (a) a narrow shell rule for the reviewer's own commands, which needs the hook to refuse options such as `--output`, `--ext-diff`, `--textconv` and `-c` first (a hook change of its own); (b) require a new grant `review` (a new value of the mandate's `grants`, a §4 envelope change with golden files) so a mandate must opt in to `Agent`. **Owner, 2026-11-29: as recommended** — the no-shell review tool list, no review grant (but see Q6a).
- [x] **Q3 — a missing branch: create instead of refuse (slices 1, 2).** The TASK allows either. Recommendation (followed): the node creates it through the build run's own never-forced push, and Central notes it at grant; a typo in a branch name then creates a typo branch, which the grant's note shows. Alternative: keep spec 59's refusal and add the same refusal on the node before the run (no creation). **Owner, 2026-11-29: as recommended** — created through the build run's never-forced push.
- [x] **Q4 — reading `job_type` (slices 1, 4, 5, 6).** Spec 50 calls `job_type` informational. Recommendation (followed): for mandate jobs only, Central's signed `job_type` is the kind, read by the step count, the node's review check and the base table. Alternative: a new job field `kind` (§4 change, golden files). **Owner, 2026-11-29: as recommended** — `job_type` is read as the kind for mandate jobs.
- [x] **Q5 — protected names (slices 1, 2).** Recommendation (followed): the default branch, `main`, `master`, `dev`, `release/*`, letter case ignored — the list the project's guard hook protects. Alternative: the default branch only. **Owner, 2026-11-29: as recommended** — default branch, `main`, `master`, `dev`, `release/*`, case-insensitive.
- [x] **Q6 — `supervision.md` and `Zyggy.Cli.md` (precondition of approval).** Checked 2026-11-29 for anything that widens what a mandate job may do (free text, tools beyond the template, merge/release/deploy without grant, accept without a verify report):
  - Not widened: no free text (the review body is a template with the same placeholders); no merge, release or deploy without its grant (a `review` run never commits, pushes or moves a branch; branch creation is the existing never-forced push of a `done` build or correct run, to a branch the signed mandate names); no accept without a verify report (Out of scope keeps acceptance on a verify report; `decide --reply-to <job id>` only resolves the target report, the `accept`/`--basis verified` rules are unchanged).
  - [x] **Q6a — the review ceiling goes beyond the mandate's tools.** `Zyggy.Cli.md` (`submit --mandate`): "The project and the tools come from the mandate", the grant's `--allowed-tools` is "the tool ceiling", and the troubleshooting row says "Never widen a job to get it through: the owner grants a new mandate". Behavior 3 and AC-9 give a `review` job `Agent`, `Skill` and `Write(artifacts/**)` "also when the mandate's `allowed_tools` lack `Agent`", with no grant (Q2). That is a job carrying tools the owner's mandate did not grant. Options: (a) keep it, and the owner states that the fixed review ceiling is an accepted exception to "tools come from the mandate" (then `Zyggy.Cli.md` and `supervision.md` get that sentence in the same release); (b) a `review` job carries the ceiling only when every entry of it is in the mandate's `allowed_tools`, else refused with limit `allowed_tools` (no grant, no new field; a mandate opts in by listing `Agent` and `Skill`); (c) Q2's alternative (b), a `review` grant. Recommendation: (b) — it keeps the mandate as the ceiling without an envelope change. **Owner, 2026-11-29: option (a)** — the review step keeps its fixed tool list as an accepted exception to "the mandate is the ceiling", within the bounds in Constraints: exactly `Read, Grep, Glob, Agent, Skill, Write(artifacts/**)`, never more and never taken from report or job text (AC-16); no shell and no network tool (AC-17); sub-agents under the same job tool guard (AC-18); a review run never commits or pushes (AC-19); kind `review` only (AC-20). The Cli README's `submit --mandate` row states it; `zyggy-core`'s `supervision.md` states it in a separate `zyggy-core` change.
  - [x] **Q6b — `supervision.md` not checked.** `.claude/rules/supervision.md` is not on `origin/main` of this repository (it ships from `zyggy-core`). **Central, 2026-11-29: checked** the Constraints' kept supervisor rules against `zyggy-core`'s `supervision.md`: template jobs only, no free text; accept only on a verify report with basis `verified`; merge, release and deploy only with their grant; nothing read can widen a mandate. All hold. The only change is the review exception of Q6a.
