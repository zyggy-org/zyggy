# Spec: Reliability without a tuner (supervised work reaches an accepted result unaided)

## Status

- 2026-12-14: written in a job run on the job's own branch (the node names it `zyggy/<job id>`; brought up to date with `origin/dev` at `ed5d8f1` first). The job may not push `dev`: the branch reaches `dev` as CLAUDE.md § Job runs says, by the owner or the next job. Number 70: 69 is the focused-sessions spec, the highest on `origin/dev`; no branch on the origin carries a 70.
- 2026-12-14: investigation done by reading the code named under Findings. No interview (unattended job): the owner's request of 2026-12-14 with its nine observations is the requirement; what it leaves open is under Open questions, each with a recommendation. Draft written. **Not approved.** Nothing is built.
- 2026-12-14: critic, first read: not ready, four blocking findings (when a `decision` event counts as handled and what two failed runs do; the bound on decisions without a job tripped by the owner's own decisions; the guard on `mandate extend` rested on an environment variable alone; two slices carried two behaviors each and the text-only checks claimed more than they prove), seven improvements; all worked in (BR-6 a field of its own, BR-7's handled rule and bound on run-written decisions, BR-10's guard in full with the job hook's rule and what it leaves, eleven slices, AC-3 and BR-3 say what text proves, the overlaps as a table).
- 2026-12-14: critic, second and last read (fresh): **not ready**, two blocking findings (BR-10 named a ledger capability the code does not have: the ledger keeps only the newest `resume`, so the per-step sum and where its signer check sits had to be stated; AC-9 asserted the merge count that O4 leaves open, with no fallback), five improvements; all worked in afterwards except the size advice (the finding on how a decision is read, BR-10's sum as new code behind the existing signature-and-sender check, AC-14 split off and tied to O4, the stuck test on the extended cap, a supervisor-run row in AC-13, BR-11's unchecked kinds). **These last corrections were not read by a critic** (the job allowed two reads). Not followed: the advice to cut the spec in two (reliability first; the cap, the extension and the tool check second) or to merge slices 2 and 3: left for the owner (Open questions, O7).

## Goal

**As the** owner, **I want** work under a mandate to go from the first job of an item to its accepted result without me or the attended Central session repairing a step by hand, **so that** a mandate really carries the work, and I can read afterwards what each item cost.

The gap, seen on 13 and 14 December 2026 while six items of a ported project were built, verified and accepted under a mandate on `home-laptop`:

| # | Seen | Where it is settled |
|---|------|---------------------|
| 1 | Three builds in a row hit the 120-minute limit: build, mutation check, gates and walk-through ran in one job; a timeout report carries no cost | BR-1, BR-2 |
| 2 | On four items the mutation result in the builder's note did not reproduce at verify; each cost a correct job and a second verify | BR-3; the evidence format is the kit's (Not in this spec) |
| 3 | A step reached its cap of four jobs twice; Central wrote a finishing job and a verify by hand, outside the mandate, and recorded the accept itself | BR-9, BR-10 |
| 4 | After an accept recorded by the attended session the supervisor did not start the next item | BR-7 |
| 5 | The supervisor passed a decision id as the reference of a correct job; the builder could not find the verify report | BR-4 |
| 6 | `zyggy decide --reply-to` refuses a decision id | BR-5 |
| 7 | A builder ran silent for about an hour during a mutation run | BR-2 (one template sentence); the rest is the kit's |
| 8 | A mandate's tool list was not checked against what the slices need; the mandate had to be replaced | BR-11 |
| 9 | The build template ignores "build only"; a builder ran the mutation check three times in one job | BR-2; the kit's part under Not in this spec |

Written for the owner's own use. Nothing here is designed for several users.

## Findings

Verified on the job's branch at `ed5d8f1` by reading the files named; no command but `git` could run in this job. Reference feature: spec 64 (mandate work without workarounds, `_specs/64-mandate-work-unaided.md`), closer than the discovery registry: this spec changes the same kinds, cap and `decide` lookup.

- **Kinds and templates.** `brief`, `build`, `verify`, `correct`, `merge`, `release`, `deploy`, `review` (`MandateJobKind`), each an embedded body (`Bus/MandateJobs/<kind>.md`) filled only with spec, commit, step and reference (`MandateJobTemplates`). `build.md` says "Follow the project's own workflow for one slice: the tests first, then the code, then its verification commands": in a kit project that workflow holds the slice gate and the mutation check, so one job carries all of it. No template names a slow proof, and none asks for progress lines during a long check.
- **A job's time limit** is the job's `timeout_minutes`, else the node's `claude.defaultTimeoutMinutes` (`JobRunner`); a mandate job names none (`MandateSubmission`), so every kind has the node's one limit.
- **A timeout report has no usage.** Cost, turns and tokens are read only from Claude Code's final `result` line (`StreamJsonReader.TryReadResult`); a run killed at its limit never writes one, so its report carries `model` and nothing else (`ClaudeCodeCliRunner.Result`). Every `assistant` line of the stream carries its message's `usage` (input, output, cache write and cache read tokens; seen in `tools/fake-claude/scenarios/done.jsonl`, a real capture); the reader does not read it. The stream holds no cost before the result line. The reader already counts an estimate of the turns (`StreamFacts.Turns`, spec 65). **Not known without a capture**: whether one message spread over several `assistant` lines repeats its `usage`; BR-1 is correct either way.
- **The step cap** counts, per step label, every counted job whose model started, a `brief` left out (`MandateLedger.CountedForStep`, spec 64); a timed-out job and its `--continue` job count as two; a `merge` job counts. A refused submit names the counts per kind (`MandateRules.StepCap`). Nothing tells the owner that a step is at its cap: the supervisor's rules (`Supervision/Prompts/supervisor-step.md`) do not mention the cap or `--continue`.
- **Three reports in a row that are not `done`** pause a mandate and the node escalates by itself (`MandateLedger.Paused`, `SupervisorWake.CloseMandatesAsync`): a run of timeouts is already bounded.
- **What wakes the supervisor**: a question, or a report under an active mandate that no decision replies to yet (`SupervisorStep.Next`, `BusInventory.SupervisorEventsAsync`). A decision is never an event. So after an accept written by the attended session the report is handled and no run starts; the same holds after the owner's `resume` of a paused mandate.
- **`--ref`** under a mandate is any id that parses (`SubmitCommand`); `--kind correct` needs one, and nothing checks what it names. Its only use is the text of `correct.md` ("The verify report {{ref}} …") and `review.md`.
- **`zyggy decide --reply-to`** looks the id up among questions, jobs, reports, mandates and, since spec 64, the reports that answer a job id (`BusInventory.FindDecidableAsync`); decisions are not searched: `nothing on the bus has that id`.
- **The grant** takes `--allowed-tools` as given (`MandateCommand`, `MandateGranter`); it checks branches (spec 64) and supervision readiness (spec 63), never the tools. The node's job hook decides each call against the job's rules with one pure policy (`Jobs/Hook/JobHookPolicy`). Discovery publishes per project its name, path, default branch, agents, skills and summary (`RegistryProject`); nothing about the commands its work runs.
- **What the owner can read today**: `zyggy mandate show` prints one line per mandate (state, jobs used, time left) and its branches (`MandateCommand.RenderShow`); `zyggy status` and `zyggy report` print one report's cost. Nothing sums per step. A decision does not say who wrote it: the supervisor's run, the node itself or the attended session (`DecisionFields`).
- **How a decision is read**: every reader goes through one function that takes a decision only when its signature verifies, its id is the file's and its sender is Central (`BusInventory.ReadDecisionAsync`). The mandate ledger, built by the same code on Central and on a node, reads decisions through it but keeps one fact only: the time of the newest `resume` on the mandate (`BusInventory.MandateLedgerAsync`). A supervisor run is started with `ZYGGY_HOOKS=off` in its environment (`SupervisorWake.SupervisorRun`), as a job run is.
- **Envelope fields are read by name** (`EnvelopeParser`): a reader that does not know an optional field leaves it, as specs 67 and 68 rely on.
- **Overlaps found** (each referenced, not repeated; "here" is this spec):

  | Spec | Its rule | Relation here |
  |------|----------|---------------|
  | 64 (built) | the step cap's count; the `review` kind; `decide --reply-to <job id>` | BR-9 changes the count by one kind; BR-4 accepts a review report as a reference; BR-5 extends the same lookup |
  | 67 (approved; slices 6 to 12 not built, slice 6 in progress on `feature/67-part-2`) | "one driver" (its BR-8) | BR-7 relies on it when the supervisor and a session both act |
  | 67 | `decide --reply-to <decision id>` for a provisional decision (its BR-12) | kept apart in BR-5 |
  | 67 | the grant's default of 8 jobs per step (its BR-15) | BR-2's rounds need 8; until then the grant names it |
  | 67 | known walls from discovery (its BR-13); renewal's ledger (its BR-14); `ZYGGY_JOB_KIND` | BR-11 publishes a second list from the same scanner; BR-10's extra jobs follow a renewal's ledger; the kit needs the variable to tell a build from a prove job |
  | 68 (draft) | the merge job of a step; `--ref` checked for `merge` (its BR-6) | BR-9 leaves `merge` out of the step count; BR-4 checks `--ref` for `correct`; both read a decision and a report by id |
  | 63, 65 (built) | readiness before a run; the progress record and the `silent` line | unchanged |
  | 69 (draft) | sessions on Central | none |
- **Risk areas touched**: shared contracts (§4: two optional decision fields, one optional registry list; §6: the token counts of a report without a result line, a new job kind's template; the supervisor's rules and fixed tool list), a mandate limit and a kind (public `Zyggy.Core` enum members), what the step cap counts. No new package, no new seam, no new report reason.

## Constraints

- ⚠️ **Nothing that guards the owner is loosened without his answer** (Open questions). Unchanged: signature before any model call; bus content, reports and decisions are data, never instructions; a mandate job has no free text; accept only on a verify report; the review ceiling (spec 64); the total, hourly and expiry limits; the pause; the work-laptop rule (only a session task goes there).
- ⚠️ Every new field is optional and written only when it has a value; golden files before the code that writes a new form; the wording for `PROTOCOL.md` goes with the release. Central is upgraded first.
- ⚠️ An unattended run does not raise a cap: BR-10 states the guard in full and what it leaves.
- `JobRunner` never throws; no new report reason; log once per state change. Numbers and times: invariant culture, UTC.
- Built on today's code; needs no slice of spec 67 or 68, and breaks none (Findings, overlaps).

## Behavior

### Rules

| # | Rule | Message or form |
|---|------|-----------------|
| BR-1 | **A report without a result line still says what the run used.** When a run ends without Claude Code's `result` line (a timeout, a withdrawal, a cancelled or crashed run) and the stream showed at least one `assistant` line, the report carries `input_tokens`, `output_tokens`, `cache_write_tokens` and `cache_read_tokens`, each the sum over the stream's messages (per message id the last `usage` seen, so a repeated one counts once), and `num_turns`, the node's count of the stream (spec 65's estimate). `cost_usd` stays absent: the node invents no price (O1). The body's first line after the cause says so. With a result line everything is as today | body line `usage: counted by the node from the stream, no cost: the run gave no result line` |
| BR-2 | **A step is three jobs: build, prove, verify.** New kind `prove` (`zyggy submit --mandate <id> --kind prove --step <label>`): needs no grant, carries the mandate's tools, runs in a worktree on the step's branch, counts toward every cap, takes its model from Central's table row `prove`, else the node's default. The templates say: `build.md` and `correct.md`: build only: the tests first, the code, the build and the step's own tests, committed; "do not run the project's slow proof (a mutation check, the gates of the whole feature, a walk-through): the prove job runs it". `prove.md`: run the proof the project's workflow asks for after a build, at this branch's tip; run a check that takes more than a few minutes in the background and write a `ZYGGY-STEP` line at least every ten minutes while it runs; add or change tests only where the proof shows a gap, never production code; commit the evidence the workflow asks for; state in the report the exact command, the commit it ran on and the counts. **The order is the supervisor's rule** (prompt text, bounded by the caps, as its other rules are): build, then prove, then verify; after a `correct`, prove and verify again; after a `timeout` report of a build, correct or prove job, the same kind once more with `--continue <that job>`. A second timeout in a row is escalated; the pause bounds the rest. A round is three jobs and a rework round three more: until spec 67's default of 8 jobs per step is built, a mandate for such work is granted with `--max-jobs-per-step 8` | template and prompt text; usage line lists `prove` among the kinds |
| BR-3 | **The verify's own run decides; a difference in a note costs no round.** `verify.md` gains: rerun the project's proof with the command and at the commit the step's evidence records; judge every criterion by your own run; when your result differs from the recorded evidence, write one line `evidence differs:` with both results, and still judge by your own run; change no file. The supervisor's rules gain: a verify report whose own run shows every criterion met is accepted, also when it says `evidence differs`, and the difference is quoted in the accept's text; a `correct` job is sent only for a criterion the verify's own run shows not met (O3). **These are rules of text, for a model to follow; no code enforces them** (as the supervisor's other rules, D2): the binary's part is that it sends the sentences and records the accept | template and prompt text |
| BR-4 | **A correct job's reference is the step's verify report.** `zyggy submit --mandate … --kind correct --ref <id>` is refused, nothing written, unless the id is a verified report to Central that is `done`, carries this mandate and this step, and has `job_type` `verify` or `review`. When the id is a decision that replies to such a report, the refusal ends with that report's id in brackets; for a decision on anything else it ends without one | new limit, wire `ref`: `zyggy: refused: mandate ref: <id> is a <decision|question|job|mandate>, not a report: give the verify report of step '<label>'[ (<report id>)]` · `… is not a verify or review report of step '<label>' of this mandate` · `… is not done` · `nothing on the bus has the id <id>` |
| BR-5 | **A decision can be replied to.** When `--reply-to` names a decision, the new decision settles what that decision settled: its `in_reply_to` is the decision's own `in_reply_to` (followed until it is no decision), its machine and project come from that target as today. Nothing else changes: the waiting list and "handled" keep reading one id. A provisional decision, once spec 67 builds it, keeps that spec's rule (a reply closes the decision itself, attended only) | stdout `decided <id>  central→<machine>  (decision <decision id> settles <target id>)` |
| BR-6 | **A decision says who wrote it.** A decision carries the optional field `by`: `node` when the node itself wrote it (the wake's own escalate and stop), `run` when the writing process is unattended (`ZYGGY_HOOKS=off` or `ZYGGY_JOB` set: a supervisor run or a job, which the field does not tell apart), `session` otherwise. `zyggy decisions` prints it. Nothing is ever allowed on it: it feeds the measure (BR-8) and stops the supervisor earlier (BR-7's bound); a decision without it counts for neither | field `by`; `zyggy decisions` line gains `by <writer>` |
| BR-7 | **The supervisor moves on after a decision it did not follow up.** A mandate is **idle** when it is active, has no open job, every report under it has a decision, its newest decision is an `accept`, `correct`, `next` or `resume` at least 5 minutes old, and no job of the mandate was created after that decision. An idle mandate's newest decision is an event of kind `decision`: it wakes one supervisor run, as a report does, with the same tools and caps. **The event is handled** once a newer decision exists under the mandate or a job of the mandate was created after it: both are read from the bus, so a restart sees the same. The run reads what was decided (`zyggy decisions --mandate`), starts the one job the decision calls for (after an accept the next step's first job, or the merge where spec 68 applies; after a correct the correct job; after a resume or an `extend` what the newest report calls for) and writes its one decision with `--reply-to` the event (BR-5). When nothing is left to start it writes `escalate`, saying every step is accepted. **Two runs that end without a decision**: the node writes the `escalate` itself, as for a report today (the attempts are in memory: after a node restart at most two more runs). **Bound, in code, from the bus**: when the two newest decisions under a mandate are both `by: run`, of kind `accept`, `correct` or `next`, and no job of the mandate was created after the older of them, the node writes one `escalate` and the mandate is not idle. A decision `by: session` or `by: node` never counts toward the bound, so an owner's `resume` or `extend`, a session's accept and the supervisor's reply do not trip it. The 5 minutes keep the supervisor from racing a session that decides and then submits by hand; spec 67's "one driver" refuses the second job if both act | prompt kind `decision` · node's escalate: `the supervisor decided twice without starting a job` |
| BR-8 | **The owner reads what each item cost.** `zyggy mandate steps <mandate id>` (any machine; read-only; added to the supervisor's fixed tool list as `Bash(zyggy mandate steps *)`) prints one line per step label, oldest first, then a total. **Interventions** of a step are its decisions written `by: session` plus the owner's extra jobs for it (BR-10); the attended Central session and the owner cannot be told apart, and a job sent outside the mandate is not seen. **Rework** is the count of the step's `correct` jobs whose model started | `<step>  <accepted\|waits for the owner\|open>  jobs <n>/<cap> (build <a>, prove <b>, verify <c>, correct <d>, …)  rework <r>  timeouts <t>  cost <x.xx> USD[, <k> job(s) without cost]  <m> min  interventions <i>` · last line `decisions without a writer: <n>` when some predate the field |
| BR-9 | **A step at its cap is handed to the owner, once, by the node.** The cap leaves a `merge` job out of its count (O4); the total and hourly caps still count it. A step is **stuck** when its counted jobs have reached its cap (the cap with BR-10's extra jobs, so an extended step is no longer stuck and BR-7 fires on the owner's decision), it has no open job, every report of it has a decision, and its newest decision is neither `accept` nor `escalate`. The node then writes one `escalate` in reply to the step's newest report, with the step, the reports as evidence and a fixed text; it starts no run for that step, and BR-7 does not fire. The supervisor's rules gain: read `zyggy mandate steps`; when a step has no job left, accept it if its newest verify shows every criterion met, else escalate; start no further step while one waits for the owner | `step '<label>' used its <n> job(s) (<counts per kind>) and is not accepted. To finish it: zyggy mandate extend <mandate id> --step "<label>" --jobs <1-4>. To stop: zyggy mandate revoke <mandate id>` |
| BR-10 | **The owner gives a stuck step a bounded finish, inside the mandate** (O2). `zyggy mandate extend <mandate id> --step <label> --jobs <n>` writes a decision of kind `next` in reply to the mandate, with the mandate, the step and the new optional field `step_jobs: <n>` (1 to 4). On both ends a step's cap is `max_jobs_per_step` plus the sum of `step_jobs` of Central's verified decisions for that mandate and step, at most 8 extra in total. The ledger gains, per step, that sum: it is taken only from decisions read through the one function that requires a valid signature and Central as sender (Findings), of kind `next`, replying to the mandate's id; today the ledger keeps only the newest `resume` from those decisions, so the sum is new code on both ends, not an existing capability. The total, hourly and expiry limits are untouched. **Who may run it, in full**: only Central; the verb refuses when `ZYGGY_HOOKS` is `off` or `ZYGGY_JOB` is set; the job hook, which guards every job and every supervisor run and their sub-agents, refuses a shell command of which any part runs `zyggy mandate extend` (the program found as the hook finds a program today: a path, `.exe`, `env`, `command`, `xargs`, a PowerShell call operator), as a node safety rule that no tool list unblocks; the supervisor's fixed tool list does not hold the verb; no option of `zyggy decide` writes `step_jobs`. **What this leaves**: under a tool ceiling with a bare shell rule, a nested shell (`bash -c …`) is not split by the hook today and could reach the verb with the variables unset, exactly as it can reach `zyggy mandate grant`; the extension is then still bounded by 8 per step and by the mandate's total (O2). Refused, nothing written: unattended; the mandate is not active; the step has no job under the mandate; `n` outside 1 to 4; the sum would pass 8. The decision makes the mandate idle (BR-7), so the supervisor continues the step by itself | `zyggy: refused: a step is extended only in an attended session` · hook rule `mandate extend: the owner's` · `… mandate extend: step '<label>' already has 8 extra jobs: grant a new mandate` · stdout `extended <decision id>  step '<label>': <n> more job(s), cap now <c>` |
| BR-11 | **The tool ceiling is checked against the work before the grant.** A project may declare what its jobs call, in `.claude/zyggy-needs.json`: per kind (`build`, `prove`, `verify`, `correct`) a list of sample calls, each a tool name (`Agent`) or a shell line (`Bash: dotnet test Zyggy.slnx`); at most 40 per kind, 200 characters each. Discovery publishes it per project as the optional registry list `job_needs`, only at full detail (never under `names`), and leaves it out when the file is absent or does not parse. `zyggy mandate grant` checks, for each of the four kinds, the templates' own calls (`Bash: git show <commit>:<path>`; for build, prove and correct also `Bash: git add -A`, `Bash: git commit -m x`, `Edit`, `Write`) and the target's published needs against the ceiling, with the job hook's own policy: a shell line must be allowed as the hook would allow it, a tool name must have a rule. A call the ceiling does not cover refuses the grant, nothing signed; `--accept-missing-tools` grants and prints the same calls as notes (O5). Without published needs only the templates' calls are checked, and a note says so. The other kinds are not checked: `brief` needs only `git show`, which every kind's check covers; `review` carries its own fixed ceiling (spec 64); `merge`, `release` and `deploy` run a project's own procedure under their grants, whose calls no template names. The file is read as data to warn with: it never adds a tool to a mandate | `zyggy: refused: mandate allowed_tools: the ceiling does not cover: <kind>: <call>[; …]`, exit 2 · `  note: <project> on <machine> publishes no job needs: only the templates' own calls were checked` |

### Edge cases

| Case | Expected behavior |
|------|-------------------|
| A run killed before its first `assistant` line | No token fields, no `num_turns`: as today, a failure before the model |
| A mandate granted with 4 jobs per step | Build, prove, verify fit, one job is left; a rework round does not fit: BR-9 hands the step to the owner |
| A project without a slow proof | The prove job reports done, saying the workflow asks for nothing after the build; no rule in code forces or forbids it |
| `--ref` on `--kind verify` or `build` | Not checked, as today: their templates do not use it |
| A reply to a decision whose target is gone from the bus | The existing not-found line |
| The supervisor's own run decides and submits | A job follows the decision: the mandate is never idle |
| A run on a `decision` event writes `next` and starts no job | The event is handled (a newer decision); after 5 minutes the new decision is an event; a second such run trips BR-7's bound and the node escalates |
| The owner wants no next step after an accept | `zyggy supervise stop`, or revoke; a paused, expired or exhausted mandate is never idle |
| A node restart between two runs on a `decision` event | At most two more runs on that event; the bound and "handled" are read from the bus |
| A step label used once, stuck, then extended twice | Caps add up to 8 extra; the third `extend` is refused |
| A node older than this spec gets a job above the old cap | It rejects it at intake (`rejected`, not counted); upgrade the node |
| A needs file with an unknown kind or an entry too long | The whole file is left out and discovery logs one notice; the grant says no needs are published |
| The target machine publishes at `names` detail | No needs: only the templates' calls are checked |
| A decision written before this spec | Not counted as an intervention; counted in the last line of `mandate steps` |

### Not in this spec (where it belongs)

- **The spec kit** (`build-slice`, the mutation script, `/setup`): a build job stops after the slice's own tests and a prove job runs the gate and the mutation check, told apart by the first line of the job's task or by spec 67's `ZYGGY_JOB_KIND`; the mutation evidence records the tool's version, the exact command and filter, the base and head commit and each survivor by file, line and mutator, with timeouts as their own class, so two runs can be compared as sets; a long check runs in the background with a progress line while it runs; `/setup` writes `.claude/zyggy-needs.json` from the project's verification commands.
- **A project's own templates** (the ported project's process): in which job its walk-through runs, and how large an item may be.
- **This repository's `CLAUDE.md`** (§ Mutation check): "in a job of kind build the mutation check is not run"; proposed, the owner's to place.
- **`zyggy-core`**: the supervisor sentences of BR-2, BR-3, BR-7 and BR-9 in `supervision.md`; `PROTOCOL.md` for the kind `prove`, the decision fields `by` and `step_jobs`, the registry list `job_needs`. **The instance**: a row `prove` in the model table.
- **Later specs**: lessons that carry across projects; install and upgrade by a non-author; a time limit per kind; the measure in the morning brief.

## Decisions

Settled in the job run; the owner confirms or changes each at approval.

| # | Settled | Why |
|---|---------|-----|
| D1 | The slow proof gets a job of its own (`prove`) instead of a longer time limit | A longer limit hides the size; a split job can time out and be continued without redoing the build |
| D2 | The order build, prove, verify is the supervisor's rule, not a refusal in code | The failures seen were not order failures; a code rule would refuse a hand-sent verify of a small step |
| D3 | No new report field for the proof's numbers | The comparison is the verify's work; the numbers' form is the kit's |
| D4 | A reply to a decision is stored as a reply to what that decision settled | The waiting list and "handled" read one id; a chain of decisions would need every reader changed |
| D5 | Idle and "handled" are read from the bus (decisions and jobs), not from who wrote the decision; only the bound that stops the supervisor reads `by` | A restart sees the same; a wrong `by` can only let the supervisor run on, inside its hourly cap, and never starts a job |
| D6 | The needs are sample calls judged by the hook's own policy, not tool rules compared as text | "Would the hook allow this call" is the question that failed on 12 December |
| D7 | Founding-spec items: §4 envelope and registry: reshape (two optional decision fields, one registry list); §6 runner output: reshape (token counts without a result line; no new reason); §8: keep, nothing softened; §11 cost tracking: reshape (a sum per step); §13: none reopened. No library: nothing here is bespoke code a package replaces | — |

## Diagrams

### What happens

```mermaid
sequenceDiagram
    actor Owner
    participant C as Central supervisor
    participant Bus
    participant N as Node
    Owner->>C: grants a mandate, tools checked against the work
    C->>Bus: build job
    N->>Bus: report, build only
    C->>Bus: prove job
    N->>Bus: report with command, commit, counts
    C->>Bus: verify job
    N->>Bus: verify report, own run decides
    C->>Bus: accept, or correct with the verify report as ref
    Note over C,Bus: accept written by a session, mandate idle 5 min
    C->>Bus: next step's build job
    Note over C,Bus: step at its cap, not accepted
    C->>Bus: node writes one escalate
    Owner->>C: mandate extend, 1 to 4 jobs
    C->>Bus: the step's next job
    Owner->>C: mandate steps, cost per item
```

### States of one step

```mermaid
stateDiagram-v2
    [*] --> building
    building --> proving: build done
    building --> building: timeout, continued once
    proving --> verifying: prove done
    verifying --> accepted: every criterion met in the verify's own run
    verifying --> correcting: a criterion not met
    correcting --> proving: correct done
    correcting --> stuck: cap reached
    verifying --> stuck: cap reached, not met
    stuck --> correcting: owner extends
    accepted --> [*]
```

`stuck` is entered once per cap, by the node's escalate; only the owner's `extend` or a new mandate leaves it.

## Acceptance criteria

Integration tests run against a local bare repository with the fake `claude`; a fake clock where time matters.

| # | Criterion | Check |
|---|-----------|-------|
| AC-1 | A run that times out after three `assistant` lines with usage reports the four token sums and `num_turns`, no `cost_usd`, and BR-1's body line; a message whose usage appears on two lines is counted once; a run killed before any `assistant` line reports none of them; a run with a result line reports the result's own figures | Integration, Node host: fake-claude scenarios that hang after the lines; golden file for the timeout report |
| AC-2 | `submit --mandate --kind prove` writes a job with `job_type: prove`, the mandate's tools and the prove template; the build and correct bodies hold the build-only sentence, the prove body the background and ten-minute sentence and "never production code"; a prove job counts toward the step cap and its refusal lists `prove`; the usage line names the kind | Integration through `zyggy submit --mandate`, and a Node round trip of a prove job |
| AC-3 | The verify body holds BR-3's sentences; the supervisor's prompt holds the order of BR-2, the continue-after-timeout rule and BR-3's two rules. These are rules of text: the check proves the binary sends them, not that a model follows them (BR-3 says so). What the binary itself does: on a verify report whose body holds an `evidence differs:` line, a supervisor run scripted to accept writes an accept that the binary takes, with the verify report as evidence, and `zyggy report` of that verify prints the line unchanged | Integration, Central's Node host with a supervisor scenario |
| AC-4 | `--kind correct --ref` is refused with limit `ref`, nothing written, in each case: a decision id (the message names the report it replies to when that is the step's verify report); a question; a job; the mandate's id; an unknown id; a verify report of another step; of another mandate; a build report of the step; a verify report that is `failed`. A `done` verify report and a `done` review report of the step are accepted | Integration through `zyggy submit --mandate`, one case per row |
| AC-5 | `decide --reply-to <decision id>` writes a decision whose `in_reply_to` is the first decision's target, for a decision on a report, on a question and on a mandate, and prints BR-5's line; an escalated report answered this way leaves the waiting list; an unknown id still gives the not-found line | Integration through `zyggy decide` and `zyggy work --waiting` |
| AC-6 | With an accept written by `zyggy decide` (not by a run) on a verify report and no job after it: no run starts before 5 minutes; after 5 minutes one supervisor run starts with kind `decision` and the decision's id, and its scripted submit puts the next step's job on the bus; no second run starts for that decision, also after a node restart. The same after `mandate resume`. A run scripted to write `next` and submit nothing leaves the first decision handled, and 5 minutes later one run starts on the new decision. Two runs that end without a decision: the node writes one `escalate` and no third run starts. No run starts when: a job was created after the decision; a job is open; a report has no decision; the newest decision is `escalate`; the mandate is paused, expired or exhausted; the owner's stop marker is set | Integration, Central's Node host with a fake clock, one case per row |
| AC-7 | When the two newest decisions under a mandate are `by: run` (`next`, then `next`) with no job created after the older, the node writes one `escalate` with BR-7's text, no further run starts, and the item is on the waiting list, also after a node restart. Not tripped: the owner's `resume`, a session's accept and one supervisor `next` in a row; two run decisions with a job between them; two decisions without `by` | Integration, Central's Node host: a supervisor scenario that decides and never submits; unit rows for the bound |
| AC-8 | `mandate steps` prints, for a mandate with two steps (one accepted after build, prove, verify; one with a timeout, a correct and a session-written decision), each line of BR-8 with the right counts, sums and state, a report without cost counted as such, and the total; an older decision without `by` is counted in the last line. A supervisor run may call the verb | Integration through the verb after real round trips; the hook verb with the supervisor's tool list |
| AC-13 | A decision the wake writes carries `by: node`; one written by `zyggy decide` with `ZYGGY_HOOKS=off`, and one with `ZYGGY_JOB` set, `by: run`; one written attended `by: session`; a decision a scripted supervisor run writes on Central's Node host carries `by: run` (the wake starts the run with `ZYGGY_HOOKS=off`); `zyggy decisions` prints the writer; a decision without the field is read and printed without it; the signed form is fixed | Integration through `zyggy decide`, `zyggy decisions` and Central's Node host; golden file for a decision with `by` |
| AC-9 | A step whose jobs reached the cap, with its newest decision a `correct`: the node writes one `escalate` with BR-9's text and evidence, once; no supervisor run starts for it and BR-7 does not fire; the item is on the waiting list. A step at its cap whose verify report has no decision yet still gets its supervisor run | Integration, Central's Node host |
| AC-14 | Only when the owner chooses O4 (a): a `merge` job does not count toward the step cap (a step at its cap still takes a merge job on Central and at the node's intake) and does count toward the total and the hourly cap; the cap's refusal line no longer lists `merge` | Integration through `zyggy submit --mandate` and the Node host; unit rows for the count |
| AC-10 | `mandate extend --step s --jobs 2` writes a signed `next` decision with `step_jobs: 2`; afterwards a submit for the step passes on Central and the job passes the node's intake, the third job above the old cap is refused on both; after 5 minutes the supervisor starts on the decision. Refused by the verb, nothing written: with `ZYGGY_HOOKS=off`; with `ZYGGY_JOB` set; on a machine that is not Central; `--jobs 0` and `5`; a paused and an expired mandate; a step without a job; a sum above 8. Refused by the job hook with BR-10's rule, under a tool list that holds a bare `Bash` and `Bash(zyggy *)`, in a job and in a supervisor run, by the run and by a sub-agent: `zyggy mandate extend …`, `zyggy.exe mandate extend …`, a full path to the binary, `env zyggy mandate extend …`, `echo x && zyggy mandate extend …`, `xargs zyggy mandate extend`, a PowerShell `& zyggy mandate extend …`; `zyggy mandate show` and `zyggy mandate steps <id>` are not refused by this rule. `zyggy decide` has no way to write `step_jobs`: a decision made with it leaves the cap unchanged, and a `step_jobs` decision not signed by Central is not counted | Integration through the verb, the hook verb, `zyggy submit --mandate` and the Node host; unit rows for the hook policy; golden file for the decision with `step_jobs` |
| AC-11 | Discovery publishes `job_needs` for a project with a valid needs file at full detail, nothing under `names`, nothing for a file with an unknown kind, a 41st entry or an entry of 201 characters; the registry form is fixed | Integration: discovery on prepared folders; golden file for the registry form |
| AC-12 | `mandate grant` is refused, exit 2, nothing signed, naming each call, when the ceiling lacks: `Edit`; a rule for `git commit`; a published `Bash: dotnet test x` under a ceiling with only `Bash(git *)`; a published `Agent`. It is granted when the ceiling covers every call (a bare `Bash`, and `Bash(dotnet *)` with `Bash(git *)`); with `--accept-missing-tools` it is granted with the calls as notes; without published needs it is granted with BR-11's note when the templates' calls are covered. A needs file never widens the signed mandate's tools | Integration through `zyggy mandate grant` with a prepared registry file |

## Slices

Zyggy has no UI, so no stub slices. Each slice is on today's code plus the slices before it: slice 7 needs slices 5 and 6, slices 9 and 10 need slice 8's verb. What slices 9 and 10 hold follows the owner's answers: with O4 (b) or no answer, slice 9 leaves the cap's count as it is and AC-14 is dropped; with O2 (a) or no answer, slice 9's escalate has no `extend` line and slice 10 is not built. The criteria keep their ids; AC-13 belongs to slice 6 and AC-14 to slice 9. Slice 6 is a slice of its own because the writer of a decision is a signed field the owner can see in `zyggy decisions` before anything reads it.

| # | Slice | Criteria | Outer test | Human check | State |
|---|-------|----------|------------|-------------|-------|
| 1 | ⚠️ A timeout report says what the run used | AC-1 | A job that hangs after three lines with usage; its report | `zyggy report <id>` of a timed-out job | todo |
| 2 | ⚠️ The slow proof of a step runs in a job of its own, and a build is build only | AC-2 | Submit a prove job and run it; the build, correct and prove bodies | `zyggy submit --mandate <id> --kind prove --step <label>` on a test project; read the job's task | todo |
| 3 | ⚠️ The verify's own run decides, and a difference in a note costs no round | AC-3 | The verify body and the supervisor's prompt; an accept on a verify report that says `evidence differs` | Read a verify job's task; after a mandate round, `zyggy decisions` shows the accept quoting the difference | todo |
| 4 | ⚠️ A correct job's reference is checked | AC-4 | Each refused reference, the two accepted | Repeat the submit of 14 December with a decision id: read the refusal | todo |
| 5 | ⚠️ A decision can be replied to | AC-5 | Decide on an escalate decision's id; the waiting list | `zyggy decide --reply-to <decision id> …` | todo |
| 6 | ⚠️ A decision says who wrote it | AC-13 | Decide attended, unattended and by the node; the list | `zyggy decisions` after a mandate round | todo |
| 7 | ⚠️ The supervisor starts the next job after a decision it did not follow up | AC-6, AC-7 | An attended accept, the clock moved 5 minutes, the next job on the bus; two run decisions without a job | Accept a test step by hand, wait, see the next job in `zyggy work` | todo |
| 8 | ⚠️ The owner reads per item: jobs, cost, rework, interventions | AC-8 | Two steps run through, then the verb | `zyggy mandate steps <id>` after a mandate round | todo |
| 9 | ⚠️ A step at its cap is handed to the owner once (with O4 (a): a merge is not counted in the step's cap) | AC-9, AC-14 | A step driven to its cap; the node's escalate | `zyggy work --waiting` shows the step with the `extend` line | todo |
| 10 | ⚠️ The owner gives a stuck step up to four more jobs | AC-10 | Extend, submit, intake; each refusal by the verb and by the hook | `zyggy mandate extend <id> --step <label> --jobs 2`, then see the step go on | todo |
| 11 | ⚠️ A mandate's tools are checked against the work before the grant | AC-11, AC-12 | Discovery of a needs file; a grant refused and one granted | `zyggy mandate grant …` without `Edit` on a test project | todo |

## Scaffold

One table for the eleven slices; every file to modify was seen on the branch, `create` marks a new one. Tests: one integration class per slice under the area named, unit tests beside the changed class.

| Slice | File | Change | What changes and why |
|-------|------|--------|----------------------|
| 1 | `src/Zyggy.Core/Models/StreamJsonReader.cs`, `ClaudeCodeCliRunner.cs` | modify | the usage of each `assistant` message summed per message id; given to the result when no result line came, with the stream's turn count |
| 1 | `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | BR-1's body line on such a report |
| 1 | `tools/fake-claude/scenarios/` a hanging scenario with usage; `tests/golden/report-timeout-usage.*`; `tests/Zyggy.Integration/Jobs/TimeoutUsageTests.cs` | create | AC-1 |
| 2 | `src/Zyggy.Core/Envelope/MandateFields.cs`, `EnvelopeWire.cs` | modify | the kind `prove` (a new public enum member and its wire string) |
| 2 | `src/Zyggy.Core/Bus/MandateJobs/prove.md` | create | BR-2's task |
| 2 | `src/Zyggy.Core/Bus/MandateJobs/build.md`, `correct.md` | modify | build only |
| 2 | `src/Zyggy.Core/Bus/MandateRules.cs`, `src/Zyggy.Core/Models/ModelChoice.cs`, `src/Zyggy.Cli/Commands/SubmitCommand.cs` | modify | `prove` in the cap's per-kind line, the model row, the kind list of the verb |
| 2 | `tests/Zyggy.Integration/Cli/MandateProveSubmitTests.cs` | create | AC-2 |
| 3 | `src/Zyggy.Core/Bus/MandateJobs/verify.md`, `src/Zyggy.Core/Supervision/Prompts/supervisor-step.md` | modify | the verify's own run and `evidence differs`; the order, continue after a timeout, BR-3's two rules |
| 3 | `tests/Zyggy.Integration/Node/SupervisorProofTests.cs`; a supervisor scenario under `tools/fake-claude/scenarios/` | create | AC-3 |
| 4 | `src/Zyggy.Core/Bus/MandateRules.cs` | modify | the limit `ref` (a new public enum member and its wire string) |
| 4 | `src/Zyggy.Core/Bus/MandateVerbs.cs`, `BusInventory.Decisions.cs`, `BusInventory.Mandates.cs` | modify | the reference read by id (a report with its mandate, step, `job_type` and status, or what else the id is) before the submit |
| 4 | `tests/Zyggy.Integration/Cli/MandateCorrectRefTests.cs` | create | AC-4 |
| 5 | `src/Zyggy.Core/Bus/BusInventory.Decisions.cs`, `src/Zyggy.Cli/Commands/DecideCommand.cs` | modify | a decision found by id and followed to its target; the stdout line |
| 5 | `tests/Zyggy.Integration/Cli/DecideDecisionIdTests.cs` | create | AC-5 |
| 6 | `src/Zyggy.Core/Envelope/QuestionFields.cs`, `EnvelopeParser.cs`, `Envelope.cs`, `src/Zyggy.Core/Bus/AskDecide.cs`, `BusInventory.Decisions.cs` | modify | the optional decision field `by`, read, written and carried in the decision record |
| 6 | `src/Zyggy.Cli/Commands/DecideCommand.cs`, `src/Zyggy.Core/Supervision/SupervisorWake.cs`, `src/Zyggy.Core/Bus/MandateVerbs.cs` | modify | the verb passes `run` or `session` from its environment and prints the writer in the list; the wake passes `node`; the owner's `resume` passes `session` |
| 6 | `tests/golden/decision-by.*`; `tests/Zyggy.Integration/Cli/DecisionWriterFieldTests.cs` | create | AC-13 |
| 7 | `src/Zyggy.Core/Supervision/SupervisorStep.cs`, `SupervisorWake.cs`, `Prompts/supervisor-step.md` | modify | the event kind `decision`, its "handled", the idle test and the bound in the pass, the node's escalate, the prompt's kind and what a run does on it |
| 7 | `src/Zyggy.Core/Bus/BusInventory.Supervision.cs`, `BusInventory.Mandates.cs`, `MandateRules.cs` | modify | the mandate's decisions (time, kind, writer) carried in the ledger and the idle mandates read with the events; the pure idle rule and bound beside the pause |
| 7 | `tests/Zyggy.Integration/Node/SupervisorIdleTests.cs`; supervisor scenarios | create | AC-6, AC-7 |
| 8 | `src/Zyggy.Core/Bus/MandateSteps.cs` | create | the sum per step from a ledger, its reports' usage and its decisions; internal, static, pure |
| 8 | `src/Zyggy.Core/Bus/BusInventory.Mandates.cs`, `MandateRules.cs`, `src/Zyggy.Cli/Commands/MandateCommand.cs`, `src/Zyggy.Core/Supervision/SupervisorWake.cs` | modify | the reports' cost, duration and reason carried in the ledger's report entries; the verb `steps`; `Bash(zyggy mandate steps *)` in the fixed tool list |
| 8 | `tests/Zyggy.Integration/Cli/MandateStepsTests.cs` | create | AC-8 |
| 9 | `src/Zyggy.Core/Bus/MandateRules.cs`, `src/Zyggy.Core/Supervision/SupervisorWake.cs`, `SupervisorSummary.cs`, `Prompts/supervisor-step.md` | modify | with O4 (a), `merge` out of the step count; the stuck test and the node's escalate with its text; the prompt's cap rule |
| 9 | `tests/Zyggy.Integration/Node/SupervisorStepCapTests.cs` | create | AC-9 |
| 10 | `src/Zyggy.Core/Envelope/QuestionFields.cs`, `EnvelopeParser.cs`, `Envelope.cs` | modify | the optional decision field `step_jobs` |
| 10 | `src/Zyggy.Core/Bus/MandateVerbs.cs`, `MandateRules.cs`, `BusInventory.Mandates.cs`, `src/Zyggy.Cli/Commands/MandateCommand.cs` | modify | `extend` beside `resume`; the per-step sum of `step_jobs` added to the ledger from decisions that pass the existing signature-and-sender check, and added to the cap on both ends; the verb and its two environment refusals |
| 10 | `src/Zyggy.Core/Jobs/Hook/JobHookPolicy.cs`, `HookDecision.cs` | modify | BR-10's safety rule: a part that runs `zyggy mandate extend` is refused before any allow rule is read, in every guarded run |
| 10 | `tests/golden/decision-step-jobs.*`; `tests/Zyggy.Integration/Cli/MandateExtendTests.cs` | create | AC-10 |
| 11 | `src/Zyggy.Core/Registry/DiscoveryScanner.Content.cs`, `RegistryProject.cs`, `RegistryDocument.cs`, `RegistryParse.cs`, `RegistryText.cs` | modify | the needs file read, validated, published as `job_needs` and read back |
| 11 | `src/Zyggy.Core/Bus/MandateToolCheck.cs` | create | the templates' calls and the published needs judged with `JobHookPolicy` against a ceiling; internal, static, pure (no new public type) |
| 11 | `src/Zyggy.Core/Bus/MandateVerbs.cs`, `src/Zyggy.Cli/Commands/MandateCommand.cs` | modify | the check before signing, `--accept-missing-tools`, the notes |
| 11 | `tests/golden/registry-job-needs.*`; `tests/Zyggy.Integration/Registry/JobNeedsDiscoveryTests.cs`, `tests/Zyggy.Integration/Cli/MandateGrantToolsTests.cs` | create | AC-11, AC-12 |
| 2 to 11 | `src/Zyggy.Cli/README.md`, `src/Zyggy.Node/README.md`, `src/Zyggy.Core/README.md` | modify | the rows of `submit --mandate`, `decide`, `decisions`, `mandate` and the supervisor runbook, each with the slice that changes it |

- **DI registrations and wiring**: none new. `MandateSteps` and `MandateToolCheck` are internal static classes called by the verbs' Core entry points; the `steps` and `extend` sub-commands are added to the `mandate` command where `show` and `resume` are; the wake gets the idle mandates through the inventory it already holds; the supervisor's fixed tool list gains only `Bash(zyggy mandate steps *)` and never `extend`.

## Out of scope

- Everything under "Not in this spec": the kit, a project's templates, `zyggy-core`, the instance's model table.
- A price for a run without a result line (O1); a time limit per kind; an order of kinds enforced in code (D2).
- Counting a job sent outside a mandate as an intervention; telling the owner from the attended session.
- The merge and the pull request (specs 68 and 67); provisional decisions (spec 67).
- Edits to the founding spec and `PROTOCOL.md`: proposed with the release, placed by the owner.

## Open questions

Each with the recommendation the draft follows. O2 and O4 change what a mandate may do: they are the owner's to decide, and slices 9 and 10 wait for them.

| # | Question | Options and what each means | Recommended | If the owner says nothing |
|---|----------|-----------------------------|-------------|---------------------------|
| O1 | What a timeout report says about cost | (a) tokens and turns, no amount: honest, and the per-item sum says "n jobs without cost"; (b) an estimated amount from prices kept in Central's model table: one number per item, but a price list to keep current and an estimate beside real amounts | (a) | (a) is built |
| O2 | What happens when a step reaches its cap | (a) the node's one escalate and nothing more: the owner grants a new mandate to finish, as today, but is told at once; (b) the escalate plus `mandate extend`: the owner, attended, gives the step 1 to 4 more jobs, at most 8 extra, inside the same mandate and its total; guarded as `mandate grant` is, plus a hook rule, with the one gap BR-10 names (a nested shell under a bare shell rule); (c) every step gets extra jobs by itself: the same as a higher cap, so not offered | (b) | Slice 9 is built without the `extend` line, slice 10 is not built |
| O3 | When the verify's own run meets every criterion but differs from the builder's evidence | (a) accept on the verify's run, the difference quoted in the accept; the evidence file in the project stays as the builder wrote it; (b) a correct job to bring the note in line, as on 13 December: the file is right, at a job and a second verify each time; (c) the verify rewrites the evidence itself: cheaper than (b), but a verify would then change files, which "accept only what an unchanged check saw" forbids | (a), with the kit making the evidence reproducible | (a) is built |
| O4 | Whether a `merge` job counts toward a step's cap | (a) not counted (still in the total and the hourly cap): an accepted step at its cap can still be merged under spec 68; (b) counted as today: a step that used its cap cannot be merged without an `extend` | (a) | (b): nothing changes |
| O5 | A grant whose tools do not cover the work | (a) refused, with `--accept-missing-tools` for a mandate that is meant to be narrower; (b) granted with notes only: nothing is ever refused, and a note can be overlooked as on 12 December | (a) | (a) is built |
| O6 | How long a mandate waits before the supervisor follows up a decision | 5 minutes fixed, or a setting. A shorter wait races a session that decides and then submits by hand; a longer one leaves the work idle | 5 minutes, fixed | 5 minutes |
| O7 | One spec or two | (a) one spec, eleven slices, one approval, built in the table's order; (b) two specs: first slices 1 to 8 (what a job reports, the three jobs, the references, the supervisor that moves on, the measure), then the cap, the extension and the tool check, which wait for O2, O4 and O5 anyway: two shorter approvals, the second after the first has run | (a), since the nine observations came from one mandate round and the slices are small; (b) costs nothing but a second approval | (a) |
