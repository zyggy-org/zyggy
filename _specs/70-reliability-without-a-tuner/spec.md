# Spec: Reliability without a tuner (supervised work reaches an accepted result unaided)

## Status

- 2026-12-14: the spec is on `dev` (no feature branch yet; merged from `feature/reliability-without-a-tuner`, where it was written in a job run from `origin/dev` at `ed5d8f1`). Investigation by reading the code named under Findings; no interview: the owner's request of 2026-12-14 with its nine observations is the requirement. Number 70: 69 is the focused-sessions spec.
- 2026-12-14: critic, two reads of the first draft, both not ready (four, then two blocking findings: when a `decision` event is handled; the bound tripped by the owner's own decisions; the guard on `mandate extend`; slices with two behaviors; a ledger sum the code does not have; a merge count asserted while still open), all worked in. The advice to cut the spec in two was the owner's to decide: not followed (A7).
- 2026-12-14: the owner's seven answers worked in (Decisions, A1 to A7; BR-11, AC-12 and slice 11 rewritten for A5); the overlaps re-read against `origin/feature/67-part-2` at `130fa2f`. Critic, third read (fresh), verdict "NOT READY (1 blocking)": which decisions belong to a step was not defined (BR-8, BR-9); worked in with its improvements (an older node and a `prove` job, `num_turns` and the caps, the diagram's escalate), not read again; no finding reopened an answer. **Draft with the owner's answers, ready for approval. Not approved.** Nothing is built.
- 2026-12-17: amended on the owner's request for spec 71's answer A3 (after an accept, Central's node starts the next step itself, without a supervisor run; spec 71 BR-11, slice 11). BR-7 hands the `accept` case over to spec 71 from that slice on: until it is built, an accept wakes the supervisor as written; from it on, an accept is no `decision` event unless spec 68's merge is due for the step. Changed with it: BR-7's text, the edge case of an accept, the What happens diagram, AC-6 and slice 7's human check. No rule of this spec is loosened; the right the node gains is spec 71's.
- 2026-12-21: **Shipped.** Approved, all eleven slices done (each accepted on its verify report), built on `feature/70-reliability-without-a-tuner` and merged into `dev` on the owner's go of 2026-12-21. Final review: the re-verify met all 14 acceptance criteria; the security review (with the response-file fix `3298fe2`) and the feature mutation check (green, `9b4e13b`) are in `security-review.md` and `mutation-feature.md`. From now on the code is the truth.
- 2026-12-22: **released in v0.35.1** (pull request #96, merge commit `82e6b85`, tag CI run 51008234349 green on Windows and Linux, GitHub release published). v0.35.0 was tagged on 2026-12-22 but never released: its Windows publish failed on the YamlDotNet advisory GHSA-r5w3-c3gf-w53h, fixed in v0.35.1 with YamlDotNet 18.1.2. Not done in that release job, on the owner's instruction: the instance pin and the upgrade of Central and the laptops, so no live check has run yet. Left for the owner: those, the wording in `zyggy-core` (`PROTOCOL.md`, `supervision.md`) and the optional `prove` row in the instance's model table.

### Follow-ups

- 17 surviving mutants that point to missing tests (`mutation-feature.md`).
- The three low security findings, and the open part of the medium one: the node-side attended marker (`security-review.md`).
- Test gaps on the supervisor starting the next job after a decision it did not follow up (AC-6) and on the mandate's recorded missing needs (AC-12).
- The flaky `StopDuringHangRun` test.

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

Verified at `ed5d8f1` by reading the files named, and where spec 67's second part changes them, in its diff on `origin/feature/67-part-2` at `130fa2f`; no command but `git` could run. Reference feature: spec 64 (mandate work without workarounds, `_specs/64-mandate-work-unaided.md`), closer than the discovery registry: this spec changes the same kinds, cap and `decide` lookup.

- **Kinds and templates.** `brief`, `build`, `verify`, `correct`, `merge`, `release`, `deploy`, `review` (`MandateJobKind`), each an embedded body (`Bus/MandateJobs/<kind>.md`) filled only with spec, commit, step and reference (`MandateJobTemplates`). `build.md` says "Follow the project's own workflow for one slice: the tests first, then the code, then its verification commands": in a kit project that workflow holds the slice gate and the mutation check, so one job carries all of it. No template names a slow proof, and none asks for progress lines during a long check.
- **A job's time limit** is the job's `timeout_minutes`, else the node's `claude.defaultTimeoutMinutes` (`JobRunner`); a mandate job names none (`MandateSubmission`), so every kind has the node's one limit.
- **A timeout report has no usage.** Cost, turns and tokens are read only from Claude Code's final `result` line (`StreamJsonReader.TryReadResult`); a run killed at its limit never writes one, so its report carries `model` and nothing else (`ClaudeCodeCliRunner.Result`). Every `assistant` line of the stream carries its message's `usage` (input, output, cache write and cache read tokens; seen in `tools/fake-claude/scenarios/done.jsonl`, a real capture); the reader does not read it. The stream holds no cost before the result line. The reader already counts an estimate of the turns (`StreamFacts.Turns`, spec 65). **Not known without a capture**: whether one message spread over several `assistant` lines repeats its `usage`; BR-1 is correct either way.
- **The step cap** counts, per step label, every counted job whose model started, a `brief` left out (`MandateLedger.CountedForStep`, spec 64); a timed-out job and its `--continue` job count as two; a `merge` job counts. A refused submit names the counts per kind (`MandateRules.StepCap`). Nothing tells the owner that a step is at its cap: the supervisor's rules (`Supervision/Prompts/supervisor-step.md`) do not mention the cap or `--continue`.
- **Three reports in a row that are not `done`** pause a mandate and the node escalates by itself (`MandateLedger.Paused`, `SupervisorWake.CloseMandatesAsync`): a run of timeouts is already bounded.
- **What wakes the supervisor**: a question, or a report under an active mandate that no decision replies to yet (`SupervisorStep.Next`, `BusInventory.SupervisorEventsAsync`). A decision is never an event. So after an accept written by the attended session the report is handled and no run starts; the same holds after the owner's `resume` of a paused mandate.
- **`--ref`** under a mandate is any id that parses (`SubmitCommand`); `--kind correct` needs one, and nothing checks what it names. Its only use is the text of `correct.md` ("The verify report {{ref}} …") and `review.md`.
- **`zyggy decide --reply-to`** looks the id up among questions, jobs, reports, mandates and, since spec 64, the reports that answer a job id (`BusInventory.FindDecidableAsync`); decisions are not searched: `nothing on the bus has that id`. Spec 67's slice 9 (on its branch) adds one case: a decision that is `provisional: true` is found, and only an attended `accept` or `correct` may reply to it; every other decision id is still not found.
- **The grant** takes `--allowed-tools` as given (`MandateCommand`, `MandateGranter`); it checks branches (spec 64) and supervision readiness (spec 63), never the tools. The node's job hook decides each call against the job's rules with one pure policy (`Jobs/Hook/JobHookPolicy`). Discovery publishes per project its name, path, default branch, agents, skills and summary (`RegistryProject`); nothing about the commands its work runs.
- **What the owner can read today**: `zyggy mandate show` prints one line per mandate (state, jobs used, time left) and its branches (`MandateCommand.RenderShow`); `zyggy status` and `zyggy report` print one report's cost. Nothing sums per step. A decision does not say who wrote it: the supervisor's run, the node itself or the attended session (`DecisionFields`).
- **How a decision is read**: every reader goes through one function that takes a decision only when its signature verifies, its id is the file's and its sender is Central (`BusInventory.ReadDecisionAsync`). The mandate ledger, built by the same code on Central and on a node, reads decisions through it but keeps one fact only: the time of the newest `resume` on the mandate (`BusInventory.MandateLedgerAsync`); spec 67's slice 9 adds the mandate's open provisional decisions and the time of the newest revert, still no sum and no writer. A supervisor run is started with `ZYGGY_HOOKS=off` in its environment (`SupervisorWake.SupervisorRun`), as a job run is.
- **Envelope fields are read by name** (`EnvelopeParser`): a reader that does not know an optional field leaves it, as specs 67 and 68 rely on.
- **Overlaps found** (each referenced, not repeated; "here" is this spec):

  | Spec | Its rule | Relation here |
  |------|----------|---------------|
  | 64 (built) | the step cap's count; the `review` kind; `decide --reply-to <job id>` | BR-9 changes the count by one kind; BR-4 accepts a review report as a reference; BR-5 extends the same lookup |
  | 67, slice 6 (built and accepted on `feature/67-part-2`, not yet on `dev`) | "one driver": a second open job of the same mandate, step and kind is refused, limit `step_open` (its BR-8) | BR-7 relies on it when the supervisor and a session both act |
  | 67, slice 7 (built and accepted there) | a job's branch is named `zyggy/<title>-<id>` | none: a prove job runs on the step's mandate branch |
  | 67, slice 9 (being built there) | provisional decisions: `decide --reply-to <provisional decision id>`, attended only; a revert pauses the mandate; the ledger carries the open ones (its BR-12) | kept apart in BR-5; a mandate paused by a revert is never idle (BR-7); a provisional decision counts in BR-7 and BR-8 as any decision of its kind and writer |
  | 67, slices 10 to 12 (not built) | known walls from discovery (its BR-13); renewal's ledger (its BR-14); the grant's default of 8 jobs per step (its BR-15) | BR-11 publishes a second list from the same scanner; BR-10's extra jobs follow a renewal's ledger; BR-2's rounds need 8: until then the grant names it |
  | 68 (draft; holds spec 67's former slice 8 by the owner's decision of 2026-12-14: the merge into `dev`, the kind `promote`, `ZYGGY_JOB_KIND`) | the merge job of a step; `--ref` checked for `merge` (its BR-6); a run's kind in its environment | BR-9 leaves `merge` out of the step count; BR-4 checks `--ref` for `correct`, and both read a decision and a report by id; the kit needs the variable to tell a build from a prove job |
  | 63, 65 (built) | readiness before a run; the progress record and the `silent` line | unchanged |
  | 69 (draft) | sessions on Central | none |
- **Risk areas touched**: shared contracts (§4: two optional decision fields, one optional mandate list, one optional registry list; §6: the token counts of a report without a result line, a new job kind's template; the supervisor's rules and fixed tool list), a mandate limit and a kind (public `Zyggy.Core` enum members), what the step cap counts. No new package, no new seam, no new report reason.

## Constraints

- ⚠️ **Nothing that guards the owner is loosened beyond his answers of 2026-12-14** (Decisions, A1 to A7). Unchanged: signature before any model call; bus content, reports and decisions are data, never instructions; a mandate job has no free text; accept only on a verify report; the review ceiling (spec 64); the total, hourly and expiry limits; the pause; the work-laptop rule (only a session task goes there).
- ⚠️ Every new field is optional and written only when it has a value; golden files before the code that writes a new form; the wording for `PROTOCOL.md` goes with the release. Central is upgraded first.
- ⚠️ An unattended run does not raise a cap: BR-10 states the guard in full and what it leaves.
- `JobRunner` never throws; no new report reason; log once per state change. Numbers and times: invariant culture, UTC.
- Needs no behavior of spec 67 or 68 and breaks none (Findings, overlaps). Built on `dev` once spec 67's slices 6, 7 and 9 are merged there: they change files this spec changes too (`MandateRules`, `BusInventory.Decisions`, `BusInventory.Mandates`, `DecideCommand`, `QuestionFields`, `SupervisorWake`, the supervisor's prompt).

## Behavior

### Rules

| # | Rule | Message or form |
|---|------|-----------------|
| BR-1 | **A report without a result line still says what the run used.** When a run ends without Claude Code's `result` line (a timeout, a withdrawal, a cancelled or crashed run) and the stream showed at least one `assistant` line, the report carries `input_tokens`, `output_tokens`, `cache_write_tokens` and `cache_read_tokens`, each the sum over the stream's messages (per message id the last `usage` seen, so a repeated one counts once), and `num_turns`, the node's count of the stream (spec 65's estimate). `cost_usd` stays absent: the node invents no price (A1). The body's first line after the cause says so. With a result line everything is as today | body line `usage: counted by the node from the stream, no cost: the run gave no result line` |
| BR-2 | **A step is three jobs: build, prove, verify.** New kind `prove` (`zyggy submit --mandate <id> --kind prove --step <label>`): needs no grant, carries the mandate's tools, runs in a worktree on the step's branch, counts toward every cap, takes its model from Central's table row `prove`, else the node's default. The templates say: `build.md` and `correct.md`: build only: the tests first, the code, the build and the step's own tests, committed; "do not run the project's slow proof (a mutation check, the gates of the whole feature, a walk-through): the prove job runs it". `prove.md`: run the proof the project's workflow asks for after a build, at this branch's tip; run a check that takes more than a few minutes in the background and write a `ZYGGY-STEP` line at least every ten minutes while it runs; add or change tests only where the proof shows a gap, never production code; commit the evidence the workflow asks for; state in the report the exact command, the commit it ran on and the counts. **The order is the supervisor's rule** (prompt text, bounded by the caps, as its other rules are): build, then prove, then verify; after a `correct`, prove and verify again; after a `timeout` report of a build, correct or prove job, the same kind once more with `--continue <that job>`. A second timeout in a row is escalated; the pause bounds the rest. A round is three jobs and a rework round three more: until spec 67's default of 8 jobs per step is built, a mandate for such work is granted with `--max-jobs-per-step 8` | template and prompt text; usage line lists `prove` among the kinds |
| BR-3 | **The verify's own run decides; a difference in a note costs no round.** `verify.md` gains: rerun the project's proof with the command and at the commit the step's evidence records; judge every criterion by your own run; when your result differs from the recorded evidence, write one line `evidence differs:` with both results, and still judge by your own run; change no file. The supervisor's rules gain: a verify report whose own run shows every criterion met is accepted, also when it says `evidence differs`, and the difference is quoted in the accept's text; a `correct` job is sent only for a criterion the verify's own run shows not met; the evidence file stays as the builder wrote it (A3). **These are rules of text, for a model to follow; no code enforces them** (as the supervisor's other rules, D2): the binary's part is that it sends the sentences and records the accept | template and prompt text |
| BR-4 | **A correct job's reference is the step's verify report.** `zyggy submit --mandate … --kind correct --ref <id>` is refused, nothing written, unless the id is a verified report to Central that is `done`, carries this mandate and this step, and has `job_type` `verify` or `review`. When the id is a decision that replies to such a report, the refusal ends with that report's id in brackets; for a decision on anything else it ends without one | new limit, wire `ref`: `zyggy: refused: mandate ref: <id> is a <decision|question|job|mandate>, not a report: give the verify report of step '<label>'[ (<report id>)]` · `… is not a verify or review report of step '<label>' of this mandate` · `… is not done` · `nothing on the bus has the id <id>` |
| BR-5 | **A decision can be replied to.** When `--reply-to` names a decision, the new decision settles what that decision settled: its `in_reply_to` is the decision's own `in_reply_to` (followed until it is no decision), its machine and project come from that target as today. Nothing else changes: the waiting list and "handled" keep reading one id. A provisional decision (spec 67's slice 9) keeps that spec's rule: a reply closes the decision itself, attended only, and is not followed to a target | stdout `decided <id>  central→<machine>  (decision <decision id> settles <target id>)` |
| BR-6 | **A decision says who wrote it.** A decision carries the optional field `by`: `node` when the node itself wrote it (the wake's own escalate and stop), `run` when the writing process is unattended (`ZYGGY_HOOKS=off` or `ZYGGY_JOB` set: a supervisor run or a job, which the field does not tell apart), `session` otherwise. `zyggy decisions` prints it. Nothing is ever allowed on it: it feeds the measure (BR-8) and stops the supervisor earlier (BR-7's bound); a decision without it counts for neither | field `by`; `zyggy decisions` line gains `by <writer>` |
| BR-7 | **The supervisor moves on after a decision it did not follow up.** A mandate is **idle** when it is active, has no open job, every report under it has a decision, its newest decision is an `accept`, `correct`, `next` or `resume` at least 5 minutes old (fixed, no setting: A6), and no job of the mandate was created after that decision. An idle mandate's newest decision is an event of kind `decision`: it wakes one supervisor run, as a report does, with the same tools and caps. **The event is handled** once a newer decision exists under the mandate or a job of the mandate was created after it: both are read from the bus, so a restart sees the same. The run reads what was decided (`zyggy decisions --mandate`), starts the one job the decision calls for (after an accept the next step's first job, or the merge where spec 68 applies; after a correct the correct job; after a resume or an `extend` what the newest report calls for) and writes its one decision with `--reply-to` the event (BR-5). When nothing is left to start it writes `escalate`, saying every step is accepted. **Two runs that end without a decision**: the node writes the `escalate` itself, as for a report today (the attempts are in memory: after a node restart at most two more runs). **Bound, in code, from the bus**: when the two newest decisions under a mandate are both `by: run`, of kind `accept`, `correct` or `next`, and no job of the mandate was created after the older of them, the node writes one `escalate` and the mandate is not idle. A decision `by: session` or `by: node` never counts toward the bound, so an owner's `resume` or `extend`, a session's accept and the supervisor's reply do not trip it. The 5 minutes keep the supervisor from racing a session that decides and then submits by hand; spec 67's "one driver" refuses the second job if both act. **The next-step start after an accept is handed over to spec 71 (its BR-11, the owner's answer A3 of 2026-12-17).** Until spec 71's slice 11 is built, everything above holds for an `accept`. From that slice on, an idle mandate whose newest decision is an `accept` is **no `decision` event**: Central's node starts the next step's build itself, or writes the escalate that every step is accepted, or records why it cannot (spec 71 BR-2, BR-11), and no supervisor run starts. Exception: when spec 68's merge is due for the accepted step (the mandate holds the grant `merge` and no `merge` job of that step has reported `done`), the accept stays an event and the run starts the merge, as above; spec 71's start follows the merge's `done` report. `correct`, `next` and `resume` stay events as written. The bound is unchanged: a job started by the node is a job created after the decision | prompt kind `decision` · node's escalate: `the supervisor decided twice without starting a job` |
| BR-8 | **The owner reads what each item cost.** `zyggy mandate steps <mandate id>` (any machine; read-only; added to the supervisor's fixed tool list as `Bash(zyggy mandate steps *)`) prints one line per step label, oldest first, then a total. **A step's decisions**, here and in BR-9, are the mandate's decisions that carry the step in their own `step` field, else those that reply to a report of the step; a decision with neither belongs to no step. **Interventions** of a step are its decisions written `by: session` plus the owner's extra jobs for it (BR-10); the attended Central session and the owner cannot be told apart, and a job sent outside the mandate is not seen. **Rework** is the count of the step's `correct` jobs whose model started | `<step>  <accepted\|waits for the owner\|open>  jobs <n>/<cap> (build <a>, prove <b>, verify <c>, correct <d>, …)  rework <r>  timeouts <t>  cost <x.xx> USD[, <k> job(s) without cost]  <m> min  interventions <i>` · last line `decisions without a writer: <n>` when some predate the field |
| BR-9 | **A step at its cap is handed to the owner, once, by the node.** The step's cap leaves a `merge` job out of its count; the mandate's total and hourly caps still count it (A4). A step is **stuck** when its counted jobs have reached its cap (the cap with BR-10's extra jobs, so an extended step is no longer stuck and BR-7 fires on the owner's decision), it has no open job, every report of it has a decision, and the newest of the step's decisions (BR-8's definition, so an `extend` counts as the step's) is neither `accept` nor `escalate`. The node then writes one `escalate` in reply to the step's newest report, with the step, the reports as evidence and a fixed text; it starts no run for that step, and BR-7 does not fire. The supervisor's rules gain: read `zyggy mandate steps`; when a step has no job left, accept it if its newest verify shows every criterion met, else escalate; start no further step while one waits for the owner | `step '<label>' used its <n> job(s) (<counts per kind>) and is not accepted. To finish it: zyggy mandate extend <mandate id> --step "<label>" --jobs <1-4>. To stop: zyggy mandate revoke <mandate id>` |
| BR-10 | **The owner gives a stuck step a bounded finish, inside the mandate** (A2). `zyggy mandate extend <mandate id> --step <label> --jobs <n>` writes a decision of kind `next` in reply to the mandate, with the mandate, the step and the new optional field `step_jobs: <n>` (1 to 4). On both ends a step's cap is `max_jobs_per_step` plus the sum of `step_jobs` of Central's verified decisions for that mandate and step, at most 8 extra in total. The ledger gains, per step, that sum: it is taken only from decisions read through the one function that requires a valid signature and Central as sender (Findings), of kind `next`, replying to the mandate's id; the ledger keeps no sum from those decisions today (Findings), so the sum is new code on both ends, not an existing capability. The total, hourly and expiry limits are untouched. **Who may run it, in full**: only Central; the verb refuses when `ZYGGY_HOOKS` is `off` or `ZYGGY_JOB` is set; the job hook, which guards every job and every supervisor run and their sub-agents, refuses a shell command of which any part runs `zyggy mandate extend` (the program found as the hook finds a program today: a path, `.exe`, `env`, `command`, `xargs`, a PowerShell call operator), as a node safety rule that no tool list unblocks; the supervisor's fixed tool list does not hold the verb; no option of `zyggy decide` writes `step_jobs`. **Known limit, kept and documented on the owner's answer (A2)**: under a tool ceiling with a bare shell rule, a nested shell (`bash -c …`) is not split by the hook today and could reach the verb with the variables unset, exactly as it can reach `zyggy mandate grant`; the extension is then still bounded by 8 per step and by the mandate's total. The node's README states it with the verb. Refused, nothing written: unattended; the mandate is not active; the step has no job under the mandate; `n` outside 1 to 4; the sum would pass 8. The decision makes the mandate idle (BR-7), so the supervisor continues the step by itself | `zyggy: refused: a step is extended only in an attended session` · hook rule `mandate extend: the owner's` · `… mandate extend: step '<label>' already has 8 extra jobs: grant a new mandate` · stdout `extended <decision id>  step '<label>': <n> more job(s), cap now <c>` |
| BR-11 | **The grant says which of the work's calls its tools do not cover, and the mandate records them** (A5: granted with notes, never refused for its tools). A project may declare what its jobs call, in `.claude/zyggy-needs.json`: per kind (`build`, `prove`, `verify`, `correct`) a list of sample calls, each a tool name (`Agent`) or a shell line (`Bash: dotnet test Zyggy.slnx`); at most 40 per kind, each 1 to 200 printable characters on one line. Discovery publishes it per project as the optional registry list `job_needs`, only at full detail (never under `names`), and leaves it out when the file is absent, does not parse or breaks a limit. `zyggy mandate grant` checks, for each of the four kinds, the templates' own calls (`Bash: git show <commit>:<path>`; for build, prove and correct also `Bash: git add -A`, `Bash: git commit -m x`, `Edit`, `Write`) and the target's published needs against the ceiling, with the job hook's own policy: a shell line must be allowed as the hook would allow it, a tool name must have a rule. A call the ceiling does not cover is a **missing need**. The grant is still signed and published, exit 0: it prints one note per missing need and a closing note, and writes them into the mandate as the optional signed list `missing_needs` (entries `<kind>: <call>`, the kinds in the order above, each kind's calls in the order checked: the templates' first; at most 40 entries, the 40th being `and <n> more` when more are missing; left out when nothing is missing). `zyggy mandate show` prints the recorded entries under the mandate. There is no option to refuse on a missing need and none to silence the notes. Without published needs only the templates' calls are checked, and a note says so. The other kinds are not checked: `brief` needs only `git show`, which every kind's check covers; `review` carries its own fixed ceiling (spec 64); `merge`, `release` and `deploy` run a project's own procedure under their grants, whose calls no template names. The needs file and the recorded list are data to warn with: neither adds a tool to a mandate, no code reads `missing_needs` to allow or refuse anything, and a job that makes a missing call is stopped by the node's hook as today | `  note: tools do not cover: <kind>: <call>` per missing need · `  note: <n> call(s) of the work are not covered: a job that needs one is stopped by the node's hook; revoke and grant again with the tools added` · `  note: <project> on <machine> publishes no job needs: only the templates' own calls were checked` · `mandate show`: `  not covered: <kind>: <call>` |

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
| An idle accept once spec 71's slice 11 is built | No supervisor run: Central's node starts the next step (spec 71 BR-11); with spec 68's merge due for the step, the run starts the merge first |
| A node restart between two runs on a `decision` event | At most two more runs on that event; the bound and "handled" are read from the bus |
| A step label used once, stuck, then extended twice | Caps add up to 8 extra; the third `extend` is refused |
| A node older than this spec gets a `prove` job | It runs it as sent: `job_type` is a label with a form rule only (`EnvelopeParser`, `JobModelRules`); its own cap refusal does not name the kind |
| A timeout report now carries `num_turns` | Neither the pause nor a cap reads it: such a report already counts as a run whose model started |
| A node older than this spec gets a job above the old cap | It rejects it at intake (`rejected`, not counted); upgrade the node |
| A needs file with an unknown kind, an entry too long, empty or with a control character | The whole file is left out and discovery logs one notice; the grant says no needs are published |
| The target machine publishes at `names` detail | No needs: only the templates' calls are checked |
| A node older than this spec reads a mandate with `missing_needs` | The field is not read and the signature verifies (fields are read by name); its jobs run as under any mandate |
| A mandate granted with missing needs, then a job that makes such a call | The hook stops the call and the report says so, as today; the owner revokes and grants again with the tools added (the note says so) |
| A decision written before this spec | Not counted as an intervention; counted in the last line of `mandate steps` |

### Not in this spec (where it belongs)

- **The spec kit** (`build-slice`, the mutation script, `/setup`): a build job stops after the slice's own tests and a prove job runs the gate and the mutation check, told apart by the first line of the job's task or by `ZYGGY_JOB_KIND` (now spec 68's); the mutation evidence records the tool's version, the exact command and filter, the base and head commit and each survivor by file, line and mutator, with timeouts as their own class, so two runs can be compared as sets; a long check runs in the background with a progress line while it runs; `/setup` writes `.claude/zyggy-needs.json` from the project's verification commands.
- **A project's own templates** (the ported project's process): in which job its walk-through runs, and how large an item may be.
- **This repository's `CLAUDE.md`** (§ Mutation check): "in a job of kind build the mutation check is not run"; proposed, the owner's to place.
- **`zyggy-core`**: the supervisor sentences of BR-2, BR-3, BR-7 and BR-9 in `supervision.md`; `PROTOCOL.md` for the kind `prove`, the decision fields `by` and `step_jobs`, the mandate list `missing_needs`, the registry list `job_needs`. **The instance**: a row `prove` in the model table.
- **Later specs**: lessons that carry across projects; install and upgrade by a non-author; a time limit per kind; the measure in the morning brief.

## Decisions

**The owner's answers of 2026-12-14** to the draft's seven open questions; they are not reopened here.

| # | Question | The owner's answer |
|---|----------|--------------------|
| A1 | What a timeout report says about cost | Tokens and turns, no dollar amount; the per-item sum says how many jobs have no cost (BR-1, BR-8) |
| A2 | What happens when a step reaches its cap | The node tells the owner once, with the exact line, and `zyggy mandate extend` gives a stuck step 1 to 4 more jobs, at most 8 extra, attended only (BR-9, BR-10). The named gap, a nested shell under a bare shell rule, is kept as a documented known limit |
| A3 | A verify whose own run is good but differs from the builder's note | Accepted; the difference is quoted in the accept; the evidence file stays unchanged (BR-3) |
| A4 | Whether a `merge` job counts toward a step's cap | Counted in the mandate's total, not in the step's cap (BR-9, AC-14) |
| A5 | A grant whose tools do not cover the project's declared needs | Granted with notes, not refused (against the draft's recommendation): the grant prints the missing needs and records them in the mandate; no `--accept-missing-tools` (BR-11, AC-12, slice 11) |
| A6 | How long the supervisor waits before it follows up a decision | 5 minutes, fixed, no setting (BR-7) |
| A7 | One spec or two | One spec, eleven slices |

Settled in the job runs; the owner confirms or changes each at approval.

| # | Settled | Why |
|---|---------|-----|
| D8 | The missing needs are recorded as a signed optional list on the mandate, at most 40 entries, and shown by `mandate show`; nothing reads them to decide | The owner asked for them in the mandate (A5); a note at the grant alone was overlooked on 12 December, the mandate is what the owner and the supervisor read later; a bound keeps a signed envelope small |
| D1 | The slow proof gets a job of its own (`prove`) instead of a longer time limit | A longer limit hides the size; a split job can time out and be continued without redoing the build |
| D2 | The order build, prove, verify is the supervisor's rule, not a refusal in code | The failures seen were not order failures; a code rule would refuse a hand-sent verify of a small step |
| D3 | No new report field for the proof's numbers | The comparison is the verify's work; the numbers' form is the kit's |
| D4 | A reply to a decision is stored as a reply to what that decision settled | The waiting list and "handled" read one id; a chain of decisions would need every reader changed |
| D5 | Idle and "handled" are read from the bus (decisions and jobs), not from who wrote the decision; only the bound that stops the supervisor reads `by` | A restart sees the same; a wrong `by` can only let the supervisor run on, inside its hourly cap, and never starts a job |
| D6 | The needs are sample calls judged by the hook's own policy, not tool rules compared as text | "Would the hook allow this call" is the question that failed on 12 December |
| D7 | Founding-spec items: §4 envelope and registry: reshape (two optional decision fields, one mandate list, one registry list); §6 runner output: reshape (token counts without a result line; no new reason); §8: keep, nothing softened; §11 cost tracking: reshape (a sum per step); §13: none reopened. No library: nothing here is bespoke code a package replaces | — |

## Diagrams

### What happens

```mermaid
sequenceDiagram
    actor Owner
    participant C as Central supervisor
    participant Bus
    participant N as Node
    Owner->>C: grants a mandate, uncovered calls noted and recorded
    C->>Bus: build job
    N->>Bus: report, build only
    C->>Bus: prove job
    N->>Bus: report with command, commit, counts
    C->>Bus: verify job
    N->>Bus: verify report, own run decides
    C->>Bus: accept, or correct with the verify report as ref
    Note over C,Bus: accept written by a session, mandate idle 5 min
    C->>Bus: next step's build job (supervisor run; from spec 71 slice 11 Central's node, no run)
    Note over C,Bus: step at its cap, not accepted
    Note over C,Bus: Central's own node writes one escalate, no run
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
| AC-6 | With an accept written by `zyggy decide` (not by a run) on a verify report and no job after it: no run starts before 5 minutes; after 5 minutes one supervisor run starts with kind `decision` and the decision's id, and its scripted submit puts the next step's job on the bus; no second run starts for that decision, also after a node restart. The same after `mandate resume`. A run scripted to write `next` and submit nothing leaves the first decision handled, and 5 minutes later one run starts on the new decision. Two runs that end without a decision: the node writes one `escalate` and no third run starts. No run starts when: a job was created after the decision; a job is open; a report has no decision; the newest decision is `escalate`; the mandate is paused, expired or exhausted; the owner's stop marker is set. **When spec 71's slice 11 is built**, that slice changes this test's accept rows: an idle accept starts no supervisor run (spec 71's AC-12 proves the node's start), except an accept with spec 68's merge due for the step, which starts one run that submits the merge; the `resume` and `next` rows stay | Integration, Central's Node host with a fake clock, one case per row |
| AC-7 | When the two newest decisions under a mandate are `by: run` (`next`, then `next`) with no job created after the older, the node writes one `escalate` with BR-7's text, no further run starts, and the item is on the waiting list, also after a node restart. Not tripped: the owner's `resume`, a session's accept and one supervisor `next` in a row; two run decisions with a job between them; two decisions without `by` | Integration, Central's Node host: a supervisor scenario that decides and never submits; unit rows for the bound |
| AC-8 | `mandate steps` prints, for a mandate with two steps (one accepted after build, prove, verify; one with a timeout, a correct and a session-written decision), each line of BR-8 with the right counts, sums and state, a report without cost counted as such, and the total; an older decision without `by` is counted in the last line. A session's accept written without `--step` in reply to a report of a step counts as that step's intervention; a session's decision with `step` set that replies to the mandate counts for that step; one with neither counts for no step. A supervisor run may call the verb | Integration through the verb after real round trips; the hook verb with the supervisor's tool list |
| AC-13 | A decision the wake writes carries `by: node`; one written by `zyggy decide` with `ZYGGY_HOOKS=off`, and one with `ZYGGY_JOB` set, `by: run`; one written attended `by: session`; a decision a scripted supervisor run writes on Central's Node host carries `by: run` (the wake starts the run with `ZYGGY_HOOKS=off`); `zyggy decisions` prints the writer; a decision without the field is read and printed without it; the signed form is fixed | Integration through `zyggy decide`, `zyggy decisions` and Central's Node host; golden file for a decision with `by` |
| AC-9 | A step whose jobs reached the cap, with its newest decision a `correct`: the node writes one `escalate` with BR-9's text and evidence, once; no supervisor run starts for it and BR-7 does not fire; the item is on the waiting list. A step at its cap whose verify report has no decision yet still gets its supervisor run | Integration, Central's Node host |
| AC-14 | A `merge` job does not count toward the step cap (a step at its cap still takes a merge job on Central and at the node's intake) and does count toward the total and the hourly cap; the cap's refusal line no longer lists `merge` | Integration through `zyggy submit --mandate` and the Node host; unit rows for the count |
| AC-10 | `mandate extend --step s --jobs 2` writes a signed `next` decision with `step_jobs: 2`; afterwards a submit for the step passes on Central and the job passes the node's intake, the third job above the old cap is refused on both; after 5 minutes the supervisor starts on the decision. Refused by the verb, nothing written: with `ZYGGY_HOOKS=off`; with `ZYGGY_JOB` set; on a machine that is not Central; `--jobs 0` and `5`; a paused and an expired mandate; a step without a job; a sum above 8. Refused by the job hook with BR-10's rule, under a tool list that holds a bare `Bash` and `Bash(zyggy *)`, in a job and in a supervisor run, by the run and by a sub-agent: `zyggy mandate extend …`, `zyggy.exe mandate extend …`, a full path to the binary, `env zyggy mandate extend …`, `echo x && zyggy mandate extend …`, `xargs zyggy mandate extend`, a PowerShell `& zyggy mandate extend …`; `zyggy mandate show` and `zyggy mandate steps <id>` are not refused by this rule. `zyggy decide` has no way to write `step_jobs`: a decision made with it leaves the cap unchanged, and a `step_jobs` decision not signed by Central is not counted | Integration through the verb, the hook verb, `zyggy submit --mandate` and the Node host; unit rows for the hook policy; golden file for the decision with `step_jobs` |
| AC-11 | Discovery publishes `job_needs` for a project with a valid needs file at full detail, nothing under `names`, nothing for a file with an unknown kind, a 41st entry or an entry of 201 characters; the registry form is fixed | Integration: discovery on prepared folders; golden file for the registry form |
| AC-12 | `mandate grant` succeeds, exit 0, the mandate signed and published, with one note per missing need and the closing note, and the signed mandate's `missing_needs` holds exactly those entries in BR-11's order, when the ceiling lacks: `Edit`; a rule for `git commit`; a published `Bash: dotnet test x` under a ceiling with only `Bash(git *)`; a published `Agent`. When the ceiling covers every call (a bare `Bash`, and `Bash(dotnet *)` with `Bash(git *)`) no such note is printed and the mandate has no `missing_needs`; without published needs BR-11's note is printed and only the templates' calls are judged; 45 missing needs are recorded as 39 entries and `and 6 more`, all 45 printed; `mandate show` prints the recorded entries; a mandate without the field reads as before; the signed form is fixed. The signed `allowed_tools` are exactly the ones given, with and without a needs file, and under a mandate with missing needs the hook still refuses such a call. `--accept-missing-tools` is an unknown option | Integration through `zyggy mandate grant`, `zyggy mandate show` and the hook verb, with a prepared registry file; golden file for a mandate with `missing_needs` |

## Slices

Zyggy has no UI, so no stub slices. One spec, eleven slices, built in the table's order (A7). Each slice is on `dev`'s code plus the slices before it: slice 7 needs slices 5 and 6, slices 9 and 10 need slice 8's verb. Slice 9's escalate text names the `extend` verb that slice 10 adds: the two ship in one release, and slice 9's test checks the text only. The criteria keep their ids; AC-13 belongs to slice 6 and AC-14 to slice 9. Slice 6 is a slice of its own because the writer of a decision is a signed field the owner can see in `zyggy decisions` before anything reads it.

| # | Slice | Criteria | Outer test | Human check | State |
|---|-------|----------|------------|-------------|-------|
| 1 | ⚠️ A timeout report says what the run used | AC-1 | A job that hangs after three lines with usage; its report | `zyggy report <id>` of a timed-out job | done |
| 2 | ⚠️ The slow proof of a step runs in a job of its own, and a build is build only | AC-2 | Submit a prove job and run it; the build, correct and prove bodies | `zyggy submit --mandate <id> --kind prove --step <label>` on a test project; read the job's task | done |
| 3 | ⚠️ The verify's own run decides, and a difference in a note costs no round | AC-3 | The verify body and the supervisor's prompt; an accept on a verify report that says `evidence differs` | Read a verify job's task; after a mandate round, `zyggy decisions` shows the accept quoting the difference | done |
| 4 | ⚠️ A correct job's reference is checked | AC-4 | Each refused reference, the two accepted | Repeat the submit of 14 December with a decision id: read the refusal | done |
| 5 | ⚠️ A decision can be replied to | AC-5 | Decide on an escalate decision's id; the waiting list | `zyggy decide --reply-to <decision id> …` | done |
| 6 | ⚠️ A decision says who wrote it | AC-13 | Decide attended, unattended and by the node; the list | `zyggy decisions` after a mandate round | done |
| 7 | ⚠️ The supervisor starts the next job after a decision it did not follow up | AC-6, AC-7 | An attended accept, the clock moved 5 minutes, the next job on the bus; two run decisions without a job | Accept a test step by hand, wait, see the next job in `zyggy work` (started by the supervisor; once spec 71's slice 11 is built, by Central's node) | done |
| 8 | ⚠️ The owner reads per item: jobs, cost, rework, interventions | AC-8 | Two steps run through, then the verb | `zyggy mandate steps <id>` after a mandate round | done |
| 9 | ⚠️ A step at its cap is handed to the owner once, and a merge is not counted in the step's cap | AC-9, AC-14 | A step driven to its cap; the node's escalate; a merge job for a step at its cap | `zyggy work --waiting` shows the step with the `extend` line | done |
| 10 | ⚠️ The owner gives a stuck step up to four more jobs | AC-10 | Extend, submit, intake; each refusal by the verb and by the hook | `zyggy mandate extend <id> --step <label> --jobs 2`, then see the step go on | done |
| 11 | ⚠️ The grant says which of the work's calls its tools do not cover, and the mandate records them | AC-11, AC-12 | Discovery of a needs file; a grant with missing needs and one without | `zyggy mandate grant …` without `Edit` on a test project: granted, with the notes; `zyggy mandate show` lists them | done |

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
| 9 | `src/Zyggy.Core/Bus/MandateRules.cs`, `src/Zyggy.Core/Supervision/SupervisorWake.cs`, `SupervisorSummary.cs`, `Prompts/supervisor-step.md` | modify | `merge` out of the step count on both ends; the stuck test and the node's escalate with its text; the prompt's cap rule |
| 9 | `tests/Zyggy.Integration/Node/SupervisorStepCapTests.cs` | create | AC-9, AC-14 |
| 10 | `src/Zyggy.Core/Envelope/QuestionFields.cs`, `EnvelopeParser.cs`, `Envelope.cs` | modify | the optional decision field `step_jobs` |
| 10 | `src/Zyggy.Core/Bus/MandateVerbs.cs`, `MandateRules.cs`, `BusInventory.Mandates.cs`, `src/Zyggy.Cli/Commands/MandateCommand.cs` | modify | `extend` beside `resume`; the per-step sum of `step_jobs` added to the ledger from decisions that pass the existing signature-and-sender check, and added to the cap on both ends; the verb and its two environment refusals |
| 10 | `src/Zyggy.Core/Jobs/Hook/JobHookPolicy.cs`, `HookDecision.cs` | modify | BR-10's safety rule: a part that runs `zyggy mandate extend` is refused before any allow rule is read, in every guarded run |
| 10 | `tests/golden/decision-step-jobs.*`; `tests/Zyggy.Integration/Cli/MandateExtendTests.cs` | create | AC-10 |
| 11 | `src/Zyggy.Core/Registry/DiscoveryScanner.Content.cs`, `RegistryProject.cs`, `RegistryDocument.cs`, `RegistryParse.cs`, `RegistryText.cs` | modify | the needs file read, validated, published as `job_needs` and read back |
| 11 | `src/Zyggy.Core/Bus/MandateToolCheck.cs` | create | the templates' calls and the published needs judged with `JobHookPolicy` against a ceiling; internal, static, pure (no new public type) |
| 11 | `src/Zyggy.Core/Envelope/MandateFields.cs`, `EnvelopeParser.cs`, `Envelope.cs` | modify | the optional mandate list `missing_needs`, read and written as `allowed_tools` is |
| 11 | `src/Zyggy.Core/Bus/MandateVerbs.cs`, `src/Zyggy.Cli/Commands/MandateCommand.cs` | modify | the check before signing, the missing needs written into the mandate, the notes, the lines of `mandate show` |
| 11 | `tests/golden/registry-job-needs.*`, `tests/golden/mandate-missing-needs.*`; `tests/Zyggy.Integration/Registry/JobNeedsDiscoveryTests.cs`, `tests/Zyggy.Integration/Cli/MandateGrantToolsTests.cs` | create | AC-11, AC-12 |
| 2 to 11 | `src/Zyggy.Cli/README.md`, `src/Zyggy.Node/README.md`, `src/Zyggy.Core/README.md` | modify | the rows of `submit --mandate`, `decide`, `decisions`, `mandate` and the supervisor runbook, each with the slice that changes it |

- **DI registrations and wiring**: none new. `MandateSteps` and `MandateToolCheck` are internal static classes called by the verbs' Core entry points; the `steps` and `extend` sub-commands are added to the `mandate` command where `show` and `resume` are; the wake gets the idle mandates through the inventory it already holds; the supervisor's fixed tool list gains only `Bash(zyggy mandate steps *)` and never `extend`.

## Out of scope

- Everything under "Not in this spec": the kit, a project's templates, `zyggy-core`, the instance's model table.
- A price for a run without a result line (A1); a time limit per kind; an order of kinds enforced in code (D2); a grant refused for its tools (A5); a setting for the 5 minutes (A6).
- Closing the known limit of BR-10 (a nested shell under a bare shell rule): documented, not fixed (A2).
- Counting a job sent outside a mandate as an intervention; telling the owner from the attended session.
- The merge and the pull request (specs 68 and 67); provisional decisions (spec 67).
- Edits to the founding spec and `PROTOCOL.md`: proposed with the release, placed by the owner.

## Open questions

None that changes behavior. The draft's seven questions were answered by the owner on 2026-12-14 (Decisions, A1 to A7).
