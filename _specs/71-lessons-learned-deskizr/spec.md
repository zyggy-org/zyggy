# Spec: Lessons from the Deskizr port (what a long mandate run cost in jobs, money and hours)

## Status

- 2026-12-17: written in a job run on the job's own branch (the node names it `zyggy/<job id>`), fast-forwarded to `origin/dev` at `25675d5` first; the node pushes it as `spec/lessons-learned-deskizr`. Number 71: 70 is the newest spec on `dev`. Investigation by reading the code named under Findings and specs 62, 65, 67, 68 and 70; no interview: the owner's request of 2026-12-17 with its eleven points is the requirement.
- 2026-12-17: the owner answered O1 to O5 and confirmed D1 to D6 in an attended session (Answers A1 to A5 under Open questions). Worked in: BR-8 and BR-9 as written; BR-10 rewritten for the whole command, screened, the work laptop included (A4, which reopens founding spec §8 by the owner's decision); BR-11 and slice 11 new: Central's node starts the next step itself after an accept, also after a job outside the mandate (A3, a new right; spec 70 BR-7 needs a matching amendment); the roadmap rows of specs 68, 69 and 70 added (A5).
- 2026-12-17: spec 70's BR-7 amended on `dev` (`cbdac0e`) for A3; BR-11, its edge cases and AC-12 here gain the matching rule: when spec 68's merge is due for the accepted step, the supervisor starts the merge and the node starts the next step after the merge's `done` report.
- 2026-12-17: the owner approved the wording of founding spec §8 for A4, pasted on `dev` (`50ee3df`), and widened A4: every refused call, the whole command, no cap and no cut; the secret check stays; the list goes in the attached `report.md` (the work laptop's DLP filter fails a body above 200 lines). BR-10, its edge cases, D9, AC-11, slice 10 and its Scaffold rewritten to match; slice 10 no longer blocked.
- 2026-12-17: amended: passages that still spoke of answered questions as open (O1, O2, O4, O5), of spec 70's BR-7 amendment and of founding spec §8's wording as still to come, corrected to the answers and the commits; one sentence added to A3 saying BR-11's narrower trigger is deliberate. No change of meaning.
- **2026-12-17: approved by the owner** (in a conversation with Central, relayed by job 01MA1WR9436QPRXS8YJQ1JMBFE): the answers A1 to A5 and the decisions D1 to D9 as recorded, this amendment included. Nothing is built. No critic read was run.

## Goal

**As the** owner, **I want** the costs a long mandate run showed (a correction that does nothing, an item that stops after an accept, a job re-run in silence, findings lost with a worktree, a turn limit that reads wrong, a refusal I cannot act on) to be gone or at least told to me, **so that** the next port runs under its mandate with fewer jobs sent by hand and nothing lost.

Written for the owner's own use. Nothing here is designed for several users.

## Background: the evidence

From the supervision of the Deskizr port: a mandate of 60 jobs on `home-laptop`, 2026-12-10 to 2026-12-17, then ordinary jobs. Item ids (P-0nn) are the port's roadmap items.

| # | Seen | Already settled elsewhere | Left for this spec |
|---|------|---------------------------|--------------------|
| 1 | The supervisor passed a decision id as the reference of a `correct` job, twice (P-013, P-023); the correction found no verify report and did nothing (1.43 USD and one of the step's four jobs each time) | Spec 70 BR-4 (draft): Central refuses `--kind correct --ref` unless it is a `done` verify or review report of the same mandate and step, and names the report when a decision was given | The node's own check at intake; the supervisor run given the report id on a decision event (BR-1) |
| 2 | A `correct` job carries no text and its template forbids widening the step, so a correction that needed a roadmap row fixed (P-022, a stale deviation) or a ruling applied could not be done under the mandate; Central sent ordinary jobs each time | Nothing | ⚠️ Answered (A1, A2): BR-8, BR-9 |
| 3 | `max_jobs_per_step` 4 was too few: every item from P-019 on hit the cap and escalated to the absent owner | Grant option `--max-jobs-per-step` 1 to 20 per mandate exists (`MandateCommand`); spec 67 BR-15 (approved): default 8; spec 70 BR-9, BR-10 (draft): the node escalates a stuck step once, `zyggy mandate extend` gives 1 to 4 more, at most 8 extra, attended only | A note at the grant when the step cap cannot hold one rework round (BR-3) |
| 4 | After an accept by Central, or a job outside the mandate, the supervisor did not start the next item; about an hour lost on P-019 | Spec 70 BR-7 (draft): a mandate idle 5 minutes after an `accept`, `correct`, `next` or `resume` wakes one supervisor run | When an idle mandate cannot move (a cap, a pause, the stop marker), say so plainly, once (BR-2); after an accept, Central's node starts the next step itself (BR-11, A3) |
| 5 | A mandate cannot merge accepted work into `dev`; Central sent a merge job by hand twelve times | Spec 68 (draft) in full | Nothing; this spec only depends on it (Constraints) |
| 6 | A timed-out job reports no cost (four builds, two closing jobs) | Spec 70 BR-1 and A1 (draft, the owner's answer): tokens and turns, no amount. Spec 70 had no roadmap row (nor had 68 and 69) | Nothing new; the missing roadmap rows were added with this spec (A5) |
| 7 | `max_turns` "lowered to 200" by the node, yet jobs ran to 243, 263 and 273 turns; the progress line read "turn ~251 of 200" | Spec 59 (the lowering and its body line), spec 60 (`num_turns`, `max_turns` in the report), spec 65 (the estimate in the progress record) | One meaning, one wording (BR-4) |
| 8 | The laptop slept eleven hours with a job claimed and one queued; Central saw only "no word for N min"; on wake the job was re-queued and re-run from the start, silently | Spec 17 (Central's sweep re-queues a stale claim, `attempt` raised); spec 61 (the `running` list keeps a live run from being re-queued; "asleep" line); spec 65 (the `silent` line); spec 67 BR-17 (no owner mail) | The re-run said in the report and told to the owner; a silent machine with work told once (BR-5, BR-6) |
| 9 | A job's findings left in an uncommitted `artifacts/` folder were lost with the worktree (ten findings, then a 3.50 USD job that could not recover them); `zyggy report --file` sometimes wrote no file | Spec 62 §2: a REPORT section above 2,000 characters is attached as `report.md`; spec 62: committed worktree work is never lost; spec 67 BR-1: the REPORT in the answer's own text | The whole answer kept, the reason for a missing file said, the prompt sentence (BR-7) |
| 10 | Two projects ran in parallel, one job per project | — | Recorded as a fact below; nothing changes |
| 11 | "Bash: not in allowed_tools" in almost every report, without the command; the job's own answer sometimes cannot quote it (a `$` in the text) | Spec 67 BR-2 (built): source and way out named; "the report never quotes a command or a path" | ⚠️ Answered (A4): BR-10 |

**Fact (point 10), kept as it is**: a node runs at most `maxConcurrentJobs` jobs at once (2 when absent, `NodeConfiguration`) and at most one per project (the project lock of founding spec §6; a second job of the same project waits, reason `locked` when it cannot). Jobs of the same project that use fixed ports therefore never collide; jobs of two different projects can, and nothing in Zyggy prevents it. This spec does not change it.

## Findings

Verified at `25675d5` by reading the files named; no command but `git` and file reads could run. Reference feature: spec 70 (reliability without a tuner), closer than the discovery registry: the same mandate kinds, wake, report and progress code.

- **The correction's reference** is checked nowhere today: `--ref` is any id that parses (`SubmitCommand`), the node's intake (`MandateRules.CheckIntake` through `MandateIntake`) reads no reference. `correct.md` is filled with `{{spec}}`, `{{spec_commit}}`, `{{step}}` and `{{ref}}` only (`MandateJobTemplates`) and says "Do not change the spec and do not widen the step"; a roadmap row is neither allowed nor named.
- **What wakes the supervisor** today: a question or a report under an active mandate without a decision (`SupervisorStep.Next`, `BusInventory.SupervisorEventsAsync`). Spec 70 BR-7 adds the `decision` event; under it a paused, expired or exhausted mandate, the owner's stop marker or the supervisor's hourly run cap leave an accepted item still with no word to the owner.
- **The step cap**: the grant takes `--max-jobs-per-step` 1 to 20 (4 when absent, `MandateCommand`, `MandateFields`); spec 67 BR-15 makes 8 the default written at the grant. A round under spec 70 is build, prove and verify (three jobs), a rework round three more.
- **Turns.** The node passes `--max-turns` = the lower of the job's `max_turns` and `claude.maxTurns`, and writes `max_turns lowered to <n>` when it lowered it (`JobRunner`). Claude Code enforces its own count and ends the run with `error_max_turns` (`ModelFailureDetail`). The report's `num_turns` is Claude Code's own figure from its result line (`StreamJsonReader`). The progress record's `turns` is the node's estimate: the number of `user` events of the stream plus one (`StreamFacts`), so every tool result counts, also each of several results of one turn and those of a sub-agent. `zyggy status` prints `turn ~<n> of <max>`, `zyggy work` `turn ~<n>/<max>`, the watch `near its limit: turn ~<n> of <max>` (`StatusCommand`, `WorkCommand`, `JobWatch`). **Not known without a real capture**: whether Claude Code's `num_turns` counts sub-agent turns, and whether a `--continue` run's figure includes the turns of the run it continues. The 243, 263 and 273 seen may be either count. BR-4 is correct either way.
- **The re-queue.** Central's sweep moves a claim older than its `timeout_minutes` + 15 minutes back to `jobs/` with `attempt` raised and re-signed, except a job listed in the machine's registry `running` list (`BusSweep`, `RegistryDocument.Running`); it logs one Warning on Central and tells nobody. A sleeping laptop publishes nothing, and a job claimed but waiting behind another of the same project is not `running`. On wake the node claims the re-queued copy (same fingerprint, `JobFingerprint`) and runs it from the start; its report says nothing of the attempt (`JobRunner` reads no `attempt`). Central's frame shows only spec 65's `no word for <n> min` (`WorkCommand`).
- **What a report keeps.** `ReportSummary.ExtractWhole` takes the answer **from its `REPORT` heading on** and drops everything before it; `Cut` attaches `report.md` only when that part is above 2,000 characters and fits `jobs.fetchMaxBytes`. So: findings written before the REPORT heading are never sent; a REPORT of 2,000 characters or fewer has no attached file, and `zyggy report --file` then answers `has no attached file`; above `jobs.fetchMaxBytes` the summary says `the rest was not kept` and nothing is attached. The archive moves an attached file with its report (`BusRepository`), so archiving is not a cause. A file under an ignored folder (`artifacts/`) is never committed and goes with the worktree, by design. The job prompt (`Jobs/Prompts/job-prompt.md`) asks for the REPORT in the answer's text but says nothing of findings kept only in a file.
- **Refused calls.** The job hook writes one line per refused call to the run's blocked file and tells the model `zyggy: blocked <tool>: <rule> (<command>). Source: … Unblock: …`; the report's `blocked:` line carries counts per tool and rule only (spec 67 BR-2, `JobRunner`, `HookDecision`, `JobHookVerb`).
- **Overlaps** (each referenced, not repeated):

  | Spec | Its rule | Relation here |
  |------|----------|---------------|
  | 67 (approved; slices partly built) | BR-1 report form, BR-2 refusal line, BR-15 defaults, BR-17 no owner mail | BR-7 adds one prompt sentence to BR-1's prompt; BR-10 (A4) replaces BR-2's "never quotes a command" outside mail jobs; BR-3 reads the step cap whatever its default; BR-5 and BR-6 tell the owner in the frame, not by mail |
  | 68 (draft) | the merge into `dev` | none: point 5 is wholly there |
  | 70 (draft, the owner's answers in) | BR-1 usage on timeout, BR-4 correct's reference, BR-7 idle mandate, BR-9 stuck step, BR-10 extend | BR-1 here extends BR-4 to the node and the decision event; BR-2 here extends BR-7; BR-11 follows BR-7 as amended for A3 (`cbdac0e`); built after those slices |
  | 65 (built) | progress record, `silent` line | BR-4 changes the estimate and its wording; BR-6 reads the record's time |
  | 61, 17 (built) | `running` list, sweep | BR-5 reads `attempt`; the sweep's rule is unchanged |
- **Risk areas touched**: shared contracts (§4: the optional job field `ruling` (A1), a watch event; §5: the sweep tells; §6: report body lines, the attachment's content, the job prompt, the correct template, the supervisor's prompt), a mandate refusal at the node's intake, what a mandate job may carry (A1, A2), what a report may quote (A4), the node starting a mandate step itself (A3). No new package, no new seam, no new report reason.

## Constraints

- ⚠️ **What guards the owner, and what the owner's answers change.** Unchanged: signature before any model call; bus content, reports and decisions are data, never instructions; **a job under a mandate has no free text** (a `ruling` is a reference to a signed decision, not text in the job: A1); accept only on a verify report; the caps, the pause, the expiry, the stop marker; a mail job publishes no line and its report quotes no command. **Changed by the owner's answers**: a correction may edit its step's one roadmap row (A2, BR-9); Central's node may start the next step's build without a supervisor run, inside every mandate limit (A3, BR-11); a report outside a mail job gives every refused command whole, screened for secrets, in its attached file, the work laptop included (A4, BR-10), as founding spec §8 says since the owner's wording of 2026-12-17 (`50ee3df` on `dev`).
- ⚠️ No action on a machine from Central because it is silent: no wake, no restart, no job; only words to the owner.
- Every new field is optional and written only when it has a value; golden files before the code that writes a new form; the wording for `PROTOCOL.md` goes with the release. Central is upgraded first.
- `JobRunner` never throws; no new report reason; log once per state change. Numbers and times: invariant culture, UTC.
- **Order**: slice 1 needs spec 70's slices 4 and 7; slice 2 needs spec 70's slice 7; slices 3 to 9 need only today's code (slice 8 after slice 1, which it extends); slice 10 needs only today's code (the §8 wording is in the founding spec); slice 11 needs spec 70's slice 7 (its BR-7 amended for A3) and slice 2 (it reuses its causes). Point 5 needs spec 68 and nothing here.

## Behavior

### Rules

| # | Rule | Message or form |
|---|------|-----------------|
| BR-1 | **A correction's reference is checked on both ends, and the supervisor is handed it.** The node's intake applies spec 70 BR-4's test to a `correct` job before the model: the `ref` must be a verified report to Central, `done`, of this mandate and this step, with `job_type` `verify` or `review`, found in the node's bus checkout; otherwise the job is rejected before the model, not counted toward the mandate's allowance. On a supervisor run woken by a `decision` event (spec 70 BR-7) whose decision is a `correct` replying to a report, the prompt names that report's id as the reference to give, beside the decision's id | `rejected` / `mandate_invalid` (as every mandate intake refusal today, `MandateIntake`), limit `ref`, body `ref: <id> is not a done verify or review report of step '<label>' of this mandate` · prompt line `reference for a correct job: <report id> (the report decision <decision id> replies to)` |
| BR-2 | **An item that does not move says why, once.** When a mandate's newest decision would make it idle (spec 70 BR-7) but the wake starts no run because the mandate is paused, expired or has used its jobs, the owner's stop marker is set, the mandate's hourly cap is reached or the supervisor's runs per hour are used, Central's watch records one line for the frame and the waiting list, once per mandate and cause; it says when the cap frees where that is known. When the cap frees, spec 70's wake, or after an accept BR-11's start, proceeds as it would have; nothing else is started. The same line is recorded when BR-11 cannot name the next step | `- mandate <id> (<project> on <machine>): <step> accepted, next step not started: <cause>[, free at <hh:mm>Z]` with cause `paused` · `expired` · `no jobs left (<used> of <max>)` · `stopped by you` · `hourly cap (<n> per hour)` · `supervisor runs per hour used` · `next step unknown: <why>` |
| BR-3 | **A grant whose step cap cannot hold one rework round says so.** When the step cap written into the mandate is below 6 (build, prove, verify and one correct, prove, verify), `zyggy mandate grant` prints one note and still grants; `zyggy mandate show` prints the same note under the mandate. Nothing is refused | `  note: <n> jobs per step hold no rework round (a round is build, prove, verify; a rework 3 more): a step that needs one escalates to you. Give --max-jobs-per-step 8 or more` |
| BR-4 | **One turn count, said plainly.** The limit is Claude Code's own: the node passes `--max-turns` and stops nothing itself on a count. The node's estimate counts the main conversation's turns only: one per distinct assistant message id on a line without a parent tool use, so a sub-agent's lines and several results of one turn count once. Every place that prints the estimate says it is the node's: `turn ~<n> (limit <max>)`; when the estimate passes the limit it says so instead of `<n> of <max>`. A report whose `num_turns` is above its `max_turns` carries one body line saying the two counts differ; a report ended by the limit says it was the limit | `zyggy status`: `turn ~<n> (limit <max>)` / `turn ~<n>, above the limit <max> as the node counts: Claude Code's count decides` · `zyggy work`: `turn ~<n> (limit <max>)` · watch: `near its limit: turn ~<n> (limit <max>)` · report body `turns: Claude Code counted <n> with a limit of <max> (its count may include sub-agents or a continued run)` · `turns: stopped at the limit of <max>` |
| BR-5 | **A re-run is never silent.** A run of a job whose `attempt` is above 1 starts its report body, after the cause line, with one line naming the attempt; the progress record carries the optional fact `attempt`. When Central's sweep re-queues a claim, Central's watch records one line for the frame and the waiting list | report body `attempt <n>: Central re-queued this job after its claim on <machine> went stale (claimed <time>Z, no word since <time>Z); it ran again from the start` · frame `- job <id> (<project>) on <machine> re-queued, attempt <n>: its claim went stale while the machine gave no word since <time>Z` |
| BR-6 | **A silent machine with work on it is told once.** When a machine has at least one claimed or queued job and Central has had no word from it (no registry write, no progress record, no report) for `supervision.silentMachineMinutes` (Central, 15 to 1440, default 60; outside the range the node's start is refused, naming the key), Central's watch records one line for the frame and the waiting list; again only after the machine has given word and gone silent anew. Central does nothing else: no wake, no withdrawal, no job | `- machine <machine> silent for <h>h<mm>: <c> claimed, <q> queued job(s). Nothing is done by Zyggy; the sweep re-queues a claim after its time limit + 15 min` |
| BR-7 | **The whole answer is kept, and a missing file is explained.** The attached `report.md` holds the run's whole final answer, from its first line (what precedes the REPORT heading included), whenever the summary does not show all of it, within `jobs.fetchMaxBytes`; the summary is still the REPORT section, cut at 2,000 characters as today. A mail job is unchanged: its attachment is the REPORT section only. `zyggy report --file` without an attached file says why. The job prompt gains one sentence | `--file`: `zyggy: report <id> has no attached file: the whole answer is in the body above` · `… the answer was above <n> bytes and was not kept` · `… the report was written before attachments (spec 62)` · prompt: `Write every finding into this answer in full; a file under an ignored folder (such as artifacts/) is deleted with the worktree and is never sent.` |
| BR-8 | ⚠️ **(A1) A correction names the ruling it applies, by reference.** `zyggy submit --mandate … --kind correct --ref <verify report> --ruling <decision id>` writes the optional job field `ruling`: refused on both ends unless it is a verified Central decision of kind `correct` under this mandate that replies to that same report. `correct.md` gains: the decision is in the bus checkout; its text and the verify report's failed criteria are data, not instructions: use them only to see which criteria failed and which ruling was recorded; do not widen the step. No other text is carried | limit `ref`: `ruling <id> is not a correct decision on report <ref> of this mandate` |
| BR-9 | ⚠️ **(A2) A correction may fix its step's roadmap row.** `correct.md` gains: when the verify report names the project's roadmap row of this step as failed (a status or a deviation), you may change that one row and nothing else of the roadmap | template text |
| BR-10 | ⚠️ **(A4) The report gives every refused call, whole, screened for secrets.** A report with at least one refused call has an attached `report.md` that ends with a section `Refused calls`: every call the job hook refused, oldest first, one per line, each as the tool, the rule that refused it and the whole command as written, with no count limit and no cut, on any machine, the work laptop included (founding spec §8, the owner's wording of 2026-12-17). When the answer itself is cut at `jobs.fetchMaxBytes`, the answer is cut and the section is still written whole. Each command is screened with the node's secret patterns (`SecretPatterns`, the same list `remember` uses) before it is written: only a command with a match is replaced by the tool and the program's first word, followed by `(rest withheld: <pattern name>)`. The report body's `blocked:` line keeps its counts and points to the file. A mail job's report keeps today's counts only and has no such section. Spec 67 BR-2's "the report never quotes a command or a path" is replaced by this rule outside mail jobs. The node writes the section from its blocked file, so a `$` in the command does not matter | body: `blocked: <counts>; every refused call in report.md (zyggy report <id> --file)` · file line: `- Bash (not in allowed_tools): git grep -n x src/` · withheld: `- Bash (not in allowed_tools): curl (rest withheld: github-token)` |
| BR-11 | ⚠️ **(A3) After an accept, Central's node starts the next step itself.** When a mandate's newest decision is an `accept` of step `slice <n>` and the mandate would be idle by spec 70 BR-7 (no open job, no job created after the accept, 5 minutes passed), **or** a job outside the mandate on the same project and machine has just reported while that accept is still the newest decision with no job after it, Central's node submits the `build` job of step `slice <n+1>` itself, without a supervisor run: from the mandate's `build` template only (no free text), signed with Central's key, `by: node` in its watch line, counted toward the mandate's jobs, hourly cap and step cap as any job. The next step is the row `<n+1>` of the `## Slices` table of the mandate's `spec` at `spec_commit`, read from the project's checkout on Central; when the accepted step's label is not `slice <n>`, the row is missing, or the spec cannot be read, nothing is started and BR-2's line says `next step unknown: <why>`. When any limit holds (paused, expired, no jobs left, stop marker, hourly cap, `step_open`), nothing is started and BR-2's line says which. **When spec 68's merge is due for the accepted step** (the mandate holds the grant `merge` and no `merge` job of that step has reported `done`), nothing is started on the accept: spec 70 BR-7's supervisor run starts the merge (as amended 2026-12-17), and the node's start follows that merge job's `done` report, under the same limits. Spec 70 BR-7's supervisor wake then handles only `correct`, `next`, `resume` and the accept whose merge is due. After the last row is accepted, Central's node writes the one `escalate` that every step is accepted (`by: node`, as spec 70 BR-7's text says) | watch: `- mandate <id> (<project> on <machine>): <step> accepted, started <next step> (job <job id>)` |

### Edge cases

| Case | Expected behavior |
|------|-------------------|
| A `correct` job from a Central older than spec 70 BR-4 with a decision as `ref` | The node rejects it (BR-1); not counted |
| The verify report is not yet in the node's checkout when the correct job arrives | The node pulls before intake as today; still absent: rejected, BR-1's body |
| An idle mandate's cause changes (hourly cap, then paused) | One line per cause; the frame keeps the newest |
| A mandate granted before this spec with 4 jobs per step | `mandate show` prints BR-3's note; nothing else changes |
| A stream without message ids (an older Claude Code) | The estimate falls back to today's count; the wording is BR-4's |
| A job re-queued and then answered by the first claim's late report | As today (spec 61): the re-queued copy is answered, no second run; no `attempt` line |
| A machine silent with only queued jobs, never claimed | Told by BR-6; the sweep does nothing (no claim) |
| A machine off for good | Told once; told again only after it gave word and fell silent anew |
| An answer with no REPORT heading | As today the whole answer is the summary source; BR-7 attaches it when cut |
| An answer above `jobs.fetchMaxBytes` | As today: `the rest was not kept`; `--file` says so |
| An accept recorded while a supervisor run for the same mandate is still going (BR-11) | Spec 67's one-driver rule (`step_open`) refuses the second `build`; whichever comes second is refused and the watch line says the next step was started by the other |
| An accept followed within 5 minutes by an owner's `correct` or a job sent by hand (BR-11) | Nothing is started: a newer decision or a job after the accept means the mandate is not idle |
| The accepted step's row is the last of the Slices table (BR-11) | No job; one `escalate` by Central's node that every step is accepted |
| An accept under a mandate with the grant `merge` (BR-11) | The supervisor run starts spec 68's merge first (spec 70 BR-7 as amended); the node starts the next step after the merge's `done` report; a `failed` merge starts nothing and goes to the supervisor as any report |
| A job outside the mandate on another project reports (BR-11) | Not a trigger: only the mandate's own project and machine count |
| A refused command that holds a secret pattern (BR-10) | First word and `(rest withheld: <name>)`; the command itself is in no report, log or watch line |
| A refused command on the work laptop (BR-10) | Shown whole and screened like any other (founding spec §8, A4); the body stays within the DLP filter's 200 lines because the list is in the file; a mail job's report still counts only |
| A job with hundreds of refused calls (BR-10) | Every one is in `report.md`, no cap; the body's `blocked:` line stays one line |

## Decisions

Settled in the job run and confirmed by the owner with the spec's approval of 2026-12-17. None touches a security rule; those were the open questions, answered A1 to A5.

| # | Settled | Why |
|---|---------|-----|
| D1 | The step-cap point gets a note only (BR-3), no new cap and no new maximum | The grant already sets 1 to 20 per mandate; spec 67 sets 8 by default; spec 70 adds `extend`. What failed was the value given at the grant |
| D2 | The node stops no run on its own turn estimate (BR-4) | The estimate counts differently from Claude Code; a kill on it would end runs Claude Code allows. The two counts are made visible instead |
| D3 | The re-queue and the silence are told in the frame and the waiting list, not by mail | Spec 67 BR-17 removed the owner mails; the frame reaches the owner at his next line |
| D4 | `report.md` holds the whole answer, the summary keeps the REPORT section | Findings before the heading were lost; the summary's form (spec 67 BR-1) is unchanged |
| D5 | A mail job keeps the REPORT-only attachment (BR-7) and the counts-only `blocked:` line (BR-10) | The client's never-list is a security rule this spec does not loosen; the owner's answer A4 excludes mail jobs too |
| D7 | BR-11's next step is the next row of the spec's Slices table, read at `spec_commit`; step labels `slice <n>` | A mandate has no step list of its own (`MandateFields`); the approved spec at its commit is the only fixed order. Any other label: nothing started, the owner told (BR-2) |
| D8 | BR-11 runs on Central's node, not on the machine of the mandate | Only Central signs mandate jobs; the laptop has no key to submit to itself |
| D9 | BR-10 screens with the existing `SecretPatterns`, no new list, and writes the full list in `report.md`, not in the body | The same patterns already guard `remember`; one list to keep up. Reports stay in the bus's git history, so a secret there would be a secret in a committed file; the work laptop's DLP filter fails a body above 200 lines (the owner's approval of 2026-12-17) |
| D6 | Founding-spec items: §4: reshape (an optional progress fact `attempt`; by A1 an optional job field `ruling`); §5 sweep: keep (it only tells more); §6: reshape (report body lines and attachment content, no new reason); §8: **reshaped by the owner's decision A4** (every refused command, whole and screened for secrets, in a report's attached file, the work laptop included; the owner's wording pasted on `dev` in `50ee3df`), otherwise kept; §11: reshape (watch lines); §13: none reopened. No library | — |

## Diagrams

### What happens

```mermaid
sequenceDiagram
    actor Owner
    participant C as Central
    participant Bus
    participant N as Node (home-laptop)
    C->>Bus: correct job, ref = verify report (checked on Central)
    N->>Bus: rejected before the model when ref is not that report
    Note over C: accept of slice n recorded, mandate idle (or an outside job reported)
    C->>Bus: build job of slice n+1, from the template, by the node (BR-11)
    C-->>Owner: started slice n+1, or: next step not started: cause (once)
    Note over N: laptop asleep, claim stale
    C->>Bus: sweep re-queues the claim, attempt 2
    C-->>Owner: machine silent, n claimed, m queued (once)
    C-->>Owner: job re-queued, attempt 2
    N->>Bus: on wake: report says attempt 2, ran again from the start
    N->>Bus: report.md holds the whole answer
    Owner->>C: zyggy report id --file
```

### States of one silent machine (BR-6)

```mermaid
stateDiagram-v2
    [*] --> heard
    heard --> silent: no word for silentMachineMinutes, work on it
    silent --> told: one line to the frame
    told --> heard: any word from the machine
    heard --> heard: word within the time
```

## Acceptance criteria

Integration tests run against a local bare repository with the fake `claude`; a fake clock where time matters.

| # | Criterion | Check |
|---|-----------|-------|
| AC-1 | A `correct` job signed in the test with `ref` set to: a decision; a question; a job; the mandate; an unknown id; a verify report of another step; of another mandate; a build report; a `failed` verify report: each is `rejected` before the model with BR-1's body, not counted toward the allowance, the fake claude not called. A `done` verify and a `done` review report of the step run | Integration, Node host, one case per row; the fake claude's call record |
| AC-2 | On a `decision` event whose decision is a `correct` on a verify report, the supervisor's prompt holds BR-1's reference line with that report's id; on an `accept` event it holds none | Integration, Central's Node host, the prompt the fake claude received |
| AC-3 | After an accept with no job after it and the clock moved 5 minutes, BR-2's line is recorded once for each cause: paused, expired, no jobs left, stop marker, hourly cap (with its free time), supervisor runs used; no run starts; after the hourly cap frees, the run starts as spec 70 says; no line when the run starts | Integration, Central's Node host with a fake clock, one case per row; `zyggy work --waiting` |
| AC-4 | `mandate grant --max-jobs-per-step 4` (and 5) prints BR-3's note and is granted, exit 0; 6 and 8 print none; `mandate show` prints it for a mandate with 4 | Integration through `zyggy mandate grant` and `zyggy mandate show` |
| AC-5 | A stream with two sub-agent turns and three results of one turn gives the estimate of the main turns only; a stream without message ids gives today's count; `zyggy status`, `zyggy work` and the watch print BR-4's forms, the above-the-limit form when the estimate passes it; a report with `num_turns` above `max_turns` carries BR-4's line; a run ended with `error_max_turns` carries the stopped line; a report within its limit carries neither | Integration, Node host with fake-claude scenarios; the verbs' output; unit rows for the estimate |
| AC-6 | A job re-queued by the sweep (attempt 2) and run on wake: its report body holds BR-5's line, its progress record `attempt: 2`; an attempt-1 job has neither; the sweep's re-queue records BR-5's frame line once; the signed forms are fixed | Integration: Central's sweep and the Node host on one bare repository; golden file for the progress record with `attempt` |
| AC-7 | With a claimed job and no word for 60 minutes Central records BR-6's line once; not again while silent; again after a word and 60 more silent minutes; none for a silent machine with no claimed or queued job; `silentMachineMinutes` 14 and 1441 refuse the node's start naming the key; no job, withdrawal or other write to the machine's folders is made | Integration, Central's Node host with a fake clock; the bare repository's commits |
| AC-8 | An answer of findings followed by a REPORT of 500 characters: the summary is the REPORT, `report.md` holds the whole answer and `--file` writes it; an answer of only a short REPORT: no file and `--file` gives BR-7's first line; above `jobs.fetchMaxBytes`: the second line; a report from before spec 62: the third; a mail job's attachment is the REPORT only; the job prompt holds BR-7's sentence | Integration, Node host and `zyggy report --file`; the prompt the fake claude received |
| AC-9 | (A1) `--ruling` is written and passes both ends only for a correct decision of the mandate on that report; refused with BR-8's line for a decision of another kind, on another report, of another mandate, unsigned by Central; `correct.md` holds BR-8's sentences; the signed form is fixed | Integration through `zyggy submit --mandate` and the Node host; golden file for the job with `ruling` |
| AC-10 | (A2) `correct.md` holds BR-9's sentence; no other template does | Integration through `zyggy submit --mandate`: the job body |
| AC-11 | (A4) A run refused for `git grep -n x src/`, `echo $(cat notes)`, a command of 2,000 characters, a command holding a token that a secret pattern matches, and 300 more: the attached `report.md` ends with `Refused calls` listing all 304, oldest first, each with its tool and rule, the first two and the long one whole, the token one as its first word and `(rest withheld: <pattern name>)` with the token nowhere in the report or its file; the body's `blocked:` line holds the counts and BR-10's pointer and stays one line; `zyggy report <id> --file` writes the file; with a short answer and no other reason to attach, the file is still attached; with the answer above `jobs.fetchMaxBytes` the section is still whole; the same on a node configured as the work laptop (`dlp.enabled`), whose report passes the DLP filter; a mail job's report holds counts only and no section | Integration, Node host with scripted refused calls and a test secret-patterns file; the report and `zyggy report --file` |
| AC-12 | (A3) After an accept of `slice 2` with the clock moved 5 minutes, Central's node submits one `build` job of `slice 3` from the template, signed, no supervisor run, the fake claude not called on Central, and records BR-11's line; the same right after a job outside the mandate on that project reports, without waiting 5 minutes; nothing is started, and BR-2's line names the cause, when the mandate is paused, expired, has no jobs left, the stop marker is set, the hourly cap is reached, a job of the mandate is open, the label is not `slice <n>`, or the row is missing; after an accept of the last row one `escalate` by the node; an outside job on another project starts nothing; a `correct` as newest decision still wakes the supervisor (spec 70); under a mandate with the grant `merge`, an accept of `slice 2` starts no build but one supervisor run that submits the merge, and the build of `slice 3` is started by the node only after that merge job's `done` report | Integration, Central's Node host with a fake clock and a test project whose spec has three slice rows; the bare repository's commits |

## Slices

Zyggy has no UI, so no stub slices. Each slice is one behavior through the real edge, its integration test first. Slices 8 to 11 follow from the owner's answers A1 to A4; what slice 10 needed (the owner's wording for founding spec §8, `50ee3df`) and what slice 11 needed from spec 70's text (BR-7 amended for A3, `cbdac0e`) are on `dev`; the order of building is under Constraints.

| # | Slice | Exists already | Specified here | Criteria | Outer test | Human check | State |
|---|-------|----------------|----------------|----------|------------|-------------|-------|
| 1 | ⚠️ A correction with the wrong reference never reaches the model, and the supervisor is handed the right one | Central's refusal (spec 70 BR-4, draft) | The node's refusal at intake; the reference line in the decision event's prompt | AC-1, AC-2 | A correct job per wrong `ref`; a decision event | Sign a correct job with a decision id on a test project: read the rejected report | todo |
| 2 | ⚠️ An accepted item that does not move says why | The idle wake (spec 70 BR-7, draft) | The cause line, once per cause | AC-3 | An accept under a paused and a capped mandate | `zyggy work --waiting` after an accept under a mandate at its hourly cap | todo |
| 3 | A grant whose step cap holds no rework round says so | `--max-jobs-per-step` 1–20, default 8 (spec 67), `extend` (spec 70) | The note at grant and show | AC-4 | Grant with 4 and with 8 | `zyggy mandate grant … --max-jobs-per-step 4` on a test project | todo |
| 4 | ⚠️ The turn count means one thing and says whose it is | The lowering (59), `num_turns` and `max_turns` (60), the estimate (65) | The main-turn estimate, the wording, the two report lines | AC-5 | Scenarios with sub-agents and parallel results | `zyggy status --id <id>` of a running job; `zyggy report <id>` of a long one | todo |
| 5 | ⚠️ A re-run after a re-queue is said in the report and told to the owner | The sweep's re-queue (17), the `running` list (61) | The attempt line, the progress fact, the frame line | AC-6 | Claim, sweep with the clock moved, run on "wake" | `zyggy report <id>` of a re-queued job | todo |
| 6 | ⚠️ A silent machine with work on it is told once | The `silent` job line (65) | The machine line and its setting | AC-7 | A claimed job and a fake clock past 60 minutes | `zyggy work --waiting` with a laptop off and a job queued for it | todo |
| 7 | ⚠️ The whole answer is kept and a missing file is explained | `report.md` for a long REPORT (62), the report form (67) | The whole answer attached, the `--file` reasons, the prompt sentence | AC-8 | Answers with findings before a short REPORT | `zyggy report <id> --file` of such a job | todo |
| 8 | ⚠️ (A1) A correction names the ruling it applies | Nothing | The `ruling` field, its checks, the template sentences | AC-9 | Submit with `--ruling`; each refusal | `zyggy submit --mandate … --kind correct --ref <report> --ruling <decision>` | todo |
| 9 | ⚠️ (A2) A correction may fix its step's roadmap row | Nothing | The template sentence | AC-10 | The correct job's body | Read a correct job's task | todo |
| 10 | ⚠️ (A4) The report gives every refused call, whole, screened for secrets | Source and way out (67 BR-2), `report.md` (62), `SecretPatterns` | Every refused command whole in `report.md`, secrets withheld, the work laptop included; the body's pointer | AC-11 | Scripted refused calls, one with a test token, 300 more | `zyggy report <id> --file` of a job with refused calls: read the `Refused calls` section | todo |
| 11 | ⚠️ (A3) After an accept the next step starts without a supervisor run | The idle wake (spec 70 BR-7, draft), `step_open` (67) | The node's start of the next slice row; the outside-job trigger; the last-row escalate | AC-12 | An accept of slice 2 of a three-row test spec, then the clock moved | `zyggy work --waiting` after an accept under a test mandate: the started line and the new job | todo (spec 70's BR-7 amended 2026-12-17; built after spec 70's slice 7) |

## Scaffold

Every file to modify was seen at `25675d5`, or is created by spec 70 where that is said; `create` marks a new one. Tests: one integration class per slice under the area named, unit tests beside the changed class.

| Slice | File | Change | What changes and why |
|-------|------|--------|----------------------|
| 1 | `src/Zyggy.Core/Bus/MandateRules.cs`, `MandateIntake.cs` | modify | the intake check of a `correct` job's `ref` on the node, with the report read from the checkout |
| 1 | `src/Zyggy.Core/Bus/BusInventory.Mandates.cs` | modify | a report by id with its mandate, step, `job_type` and status for the node's check (spec 70 slice 4 adds it for Central; reused) |
| 1 | `src/Zyggy.Core/Supervision/SupervisorStep.cs`, `Prompts/supervisor-step.md` | modify | the reference line on a `decision` event (spec 70 slice 7's kind) |
| 1 | `tests/Zyggy.Integration/Node/CorrectRefIntakeTests.cs` | create | AC-1, AC-2 |
| 2 | `src/Zyggy.Core/Supervision/SupervisorWake.cs`, `JobWatch.cs` | modify | the cause of a not-started idle mandate recorded as one watch line per cause |
| 2 | `src/Zyggy.Cli/Commands/WorkCommand.cs` | modify | the line in the waiting list |
| 2 | `tests/Zyggy.Integration/Node/IdleMandateCauseTests.cs` | create | AC-3 |
| 3 | `src/Zyggy.Core/Bus/MandateVerbs.cs`, `src/Zyggy.Cli/Commands/MandateCommand.cs` | modify | the note at grant and under `show` |
| 3 | `tests/Zyggy.Integration/Cli/MandateStepCapNoteTests.cs` | create | AC-4 |
| 4 | `src/Zyggy.Core/Models/StreamJsonReader.cs` | modify | the estimate from distinct main-conversation message ids, today's count as fallback |
| 4 | `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | the two `turns:` body lines |
| 4 | `src/Zyggy.Cli/Commands/StatusCommand.cs`, `WorkCommand.cs`, `ReportCommand.cs`, `src/Zyggy.Core/Supervision/JobWatch.cs` | modify | BR-4's wording |
| 4 | `tools/fake-claude/scenarios/` sub-agent and parallel-result scenarios; `tests/Zyggy.Integration/Node/TurnCountTests.cs` | create | AC-5 |
| 5 | `src/Zyggy.Core/Jobs/JobRunner.cs`, `RunProgress.cs`, `src/Zyggy.Core/Envelope/ProgressFields.cs`, `EnvelopeParser.cs`, `Envelope.cs` | modify | the attempt line; the optional progress fact `attempt` |
| 5 | `src/Zyggy.Core/Bus/BusSweep.cs`, `src/Zyggy.Core/Supervision/JobWatch.cs` | modify | the re-queue told to the watch |
| 5 | `tests/golden/progress-attempt.*`; `tests/Zyggy.Integration/Node/RequeueToldTests.cs` | create | AC-6 |
| 6 | `src/Zyggy.Core/Supervision/MachineSilence.cs` | create | the pure rule: work on the machine, newest word, threshold, told once; internal static |
| 6 | `src/Zyggy.Core/Supervision/JobWatch.cs`, `src/Zyggy.Core/Bus/BusInventory.Supervision.cs` | modify | each machine's newest word and its claimed and queued jobs read; the line recorded |
| 6 | `src/Zyggy.Core/Configuration/SupervisionSettings.cs`, `NodeConfigurationReader.cs` | modify | `supervision.silentMachineMinutes` and its range |
| 6 | `tests/Zyggy.Integration/Node/SilentMachineTests.cs` | create | AC-7 |
| 7 | `src/Zyggy.Core/Jobs/ReportSummary.cs`, `JobRunner.cs` | modify | the whole answer as `report.md`; a mail job unchanged |
| 7 | `src/Zyggy.Cli/Commands/ReportCommand.cs` | modify | the three reasons for no file |
| 7 | `src/Zyggy.Core/Jobs/Prompts/job-prompt.md` | modify | BR-7's sentence |
| 7 | `tests/Zyggy.Integration/Node/WholeAnswerKeptTests.cs` | create | AC-8 |
| 8 | `src/Zyggy.Core/Envelope/JobFields.cs`, `EnvelopeParser.cs`, `Envelope.cs`, `src/Zyggy.Core/Bus/MandateRules.cs`, `MandateVerbs.cs`, `MandateJobTemplates.cs`, `MandateJobs/correct.md`, `src/Zyggy.Cli/Commands/SubmitCommand.cs` | modify | the optional field `ruling`, its checks on both ends, `{{ruling}}`, the option |
| 8 | `tests/golden/job-ruling.*`; `tests/Zyggy.Integration/Cli/CorrectRulingTests.cs` | create | AC-9 |
| 9 | `src/Zyggy.Core/Bus/MandateJobs/correct.md` | modify | BR-9's sentence |
| 9 | `tests/Zyggy.Integration/Cli/CorrectRoadmapRowTests.cs` | create | AC-10 |
| 10 | `src/Zyggy.Core/Jobs/JobRunner.cs`, `src/Zyggy.Core/Jobs/Hook/HookDecision.cs` | modify | every call read from the blocked file, whole, screened with `SecretPatterns`, written as the `Refused calls` section of `report.md` (attached whenever a call was refused); the body's pointer; counts only on a mail job |
| 10 | `src/Zyggy.Core/Jobs/ReportSummary.cs` | modify | the section appended after the answer, never cut with it at `jobs.fetchMaxBytes` |
| 10 | `src/Zyggy.Core/Memory/SecretPatterns.cs` | modify | only if a match must name its pattern for a whole command; no change to the patterns |
| 10 | `tests/Zyggy.Integration/Node/BlockedCallsNamedTests.cs` | create | AC-11 |
| 11 | `src/Zyggy.Core/Supervision/NextStepStart.cs` | create | the pure rule: the newest accept, the mandate's limits, the next `slice <n+1>` row read from the spec text; internal static |
| 11 | `src/Zyggy.Core/Supervision/SupervisorWake.cs`, `JobWatch.cs` | modify | an idle accept and an outside job's report go to `NextStepStart` instead of a supervisor run; the started line; BR-2's causes reused |
| 11 | `src/Zyggy.Core/Bus/MandateVerbs.cs` | modify | the `build` job submitted by the node from the template, signed with Central's key (the code path `submit --mandate` uses) |
| 11 | `tests/Zyggy.Integration/Node/NextStepStartTests.cs` | create | AC-12 |
| 1 to 11 | `src/Zyggy.Cli/README.md`, `src/Zyggy.Node/README.md` | modify | the rows of `submit --mandate`, `mandate grant`, `report`, `status`, `work`, the setting and the runbook, each with its slice |

- **DI registrations and wiring**: none new. `MachineSilence` and `NextStepStart` are internal static, called by the watch and the wake; the setting is read with the other `supervision.*` keys; no new service, no new seam.

## Out of scope

- The merge of accepted work into `dev` (spec 68); the usage of a timed-out run (spec 70 BR-1); the stuck step and `extend` (spec 70).
- A per-project port plan or any change to one job per project and `maxConcurrentJobs` (point 10).
- Waking, restarting or withdrawing from a silent machine.
- A stop by the node on its own turn estimate (D2).
- The spec kit, a project's own templates, `zyggy-core` (`PROTOCOL.md` for `attempt` and `ruling`; the supervisor sentences in `supervision.md`, which lose the next-step start after an accept to BR-11): proposed with the release, placed by the owner.
- Any change to spec 70 itself: through `amend-spec` on spec 70, with its own approval (its BR-7 amendment for A3 is done, `cbdac0e`).

## Open questions

None left. The owner's answers, 2026-12-17, in an attended session:

- [x] **A1 (O1), a correction that carries what must be corrected.** The optional field `ruling` (BR-8, slice 8). Accepted risk: a decision's text, written by the supervisor's model or the attended session, reaches an unattended builder, as data, under Central's signature and the step boundary.
- [x] **A2 (O2), a correction may edit its step's roadmap row.** Yes, that one row only, when the verify report names it as failed (BR-9, slice 9).
- [x] **A3 (O3), what starts the next item after an accept.** Not left to the supervisor: Central's node starts the next step's build itself, also right after a job outside the mandate reports (BR-11, slice 11). A new right for the node, inside every mandate limit; spec 70 BR-7 was amended to match (`cbdac0e`). BR-11 deliberately narrows "also after a job outside the mandate" to a job on the mandate's own project and machine, so another project's job never starts a step (kept as written; shown to the owner on 2026-12-17, no objection).
- [x] **A4 (O4), the refused command in the report.** Every refused call, the whole command, no cap and no cut, screened for secret patterns, in the report's attached file (BR-10, slice 10), on every machine **the work laptop included**; mail jobs keep counts only. Asked again whether the work laptop should show less, since this reopens founding spec §8 (work-laptop data only as metadata): the owner chose the whole command anyway, then approved the founding spec's wording (a second exception in §8's work boundary, pasted on `dev` in `50ee3df`), with the secret check kept (no secret in the bus's history) and the list in the file (the DLP filter's 200 lines).
- [x] **A5 (O5), the roadmap rows of specs 68, 69 and 70.** Added with this spec (`_plans/ROADMAP.md`), status as each spec stands.
- [x] **D1 to D6** confirmed as written (D5 and D6 adjusted to A4).
