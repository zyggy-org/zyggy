# Spec: Central follows a running job

## Status

- 2026-12-07: branch `zyggy/01M98XS3H99GSGC6PC5MWPGRS2` (job run) from `origin/main` at `70219e0` (v0.32.0). Roadmap number 65: 64 is taken by the mandate-ergonomics spec on `feature/spec-mandate-ergonomics`, not on `main`. No row was added to `_plans/ROADMAP.md` (the `project-manager` agent keeps it).
- 2026-12-07: first draft "The owner is told what was decided for him under a mandate" (mail notices), commits `cab7007` and `035280e`, critic run once. Not approved.
- 2026-12-07: **redirected by the owner** after reading that draft: no mail at all; the bus is the only feedback channel; a running job is followed live and corrected at once. Rewritten in job run `zyggy/01M98Z2N4YM0W19FFQPDJ50FNX` (commit `7fb818c`): twelve slices, among them `zyggy steer`, a recorded withdraw and an unattended watch run. Critic run once, its five blocking findings worked in. Not approved.
- 2026-12-07: **lean version approved by the owner** after reading the review of the twelve-slice spec, in his words: "I want more control but not at high cost"; "I approve the lean version". Amended to it in job run `zyggy/01M991G6HVQYPCCFAXFM1Y6P7A`, which continues from `7fb818c`: four slices (the observed facts, the record's lifecycle, the job's own lines, the attended session told of four events). **Cut**: the `zyggy mandate show` lines; `zyggy steer`, the `steer` decision kind, delivery through the job hook, the version gate and the steer fields of the record; the `withdraw` decision kind; the watch run, the unattended steer and the unattended withdraw; the output-token estimate; the commit and changed-file counts; the events started, settled a question and blocked. Correcting a running job uses the verbs that exist. Decided by the owner on 2026-12-07: the lean cut (ex-Q10), a work machine publishes its job's lines (ex-Q2), the `progress` envelope type and folder (the progress part of ex-Q1, option (a)). Decided as recommended by Central on the owner's standing instruction: marker lines (ex-Q3), the thresholds (ex-Q5), every job Central sent (ex-Q9). The folder keeps its name.
- 2026-12-07: critic run on the amended spec, one pass (`spec-critic`): not ready, 4 blocking findings, all worked in without widening the four slices: (B1) BR-3 names the facts that make a record due, `progressMinutes` is 1–10 and `silentMinutes` 15–120, so a working job is never told as silent (AC-4, AC-7, AC-24, AC-25); (B2) the secret checks of AC-9 and AC-10 search the bare repo, the node log and both verbs' output; (B3) the audit of `zyggy verify` knows `progress/` (Scaffold slice 1, AC-22); (B4) what an old machine does beside a publishing one is read from the code and stated under Constraints, with a release check on slice 1. Of the other findings these are in: a `"` inside a line, `max_turns` always present, the near-limit note in the state diagram, the slice 3 go asked with Q11's wording. Not worked in: moving the board's facts to slice 1 (the owner's slice list puts them in slice 3), trimming Findings and this Status, a criterion of its own for "node killed mid-job". The amended text waits for the owner's read; every slice waits for its go.
- 2026-12-09: **slices 1 to 4 built and verified** (each on its slice gate, with its mutation record `mutation-<n>.md`), commits `e07fdca`, `ac600c0`, `a55d367`, `bf1268c`, `0c90b2d`. The final review answered NOT READY. Corrected in job run `zyggy/01M9DHFPPF0PPD4EXDJYRR8EB5`, each code fix test first: (1) a progress record whose push is refused counts as written (its commit goes with the next write), so a refused push no longer makes a commit and an Error line on every pass; (2) the report's commit removes the job's record only as best effort, so a failing `git rm` or an unreadable file under `progress/` never fails a report; (3) the missing rows of AC-5 (a worktree job, its branch compared), AC-9 (`(20 of 30 decided lines shown)` through the verb) and AC-23 (`fetch`, `project_add`, a session task); (4) the full-suite failures: a supervisor test's own poll of the bare repository lost git's ref race on Windows (a test fault, fixed in the node harness), and a stop that came during a progress write killed `git add` and left `.git/index.lock` (a code fault of slice 1: a started progress write now finishes); (5) bidirectional control characters flattened, the orphan record after a job ends, a README row. **Amendments marked "amended 2026-12-09" below record what was built; they await the owner's acceptance.** Not shipped.
- 2026-12-07: the branch now holds spec 64: `origin/feature/spec-mandate-ergonomics` at `fca4fe0` (merged with `main`) merged in, no conflict, in job run `zyggy/01M998A72YZV6YEER8S5E6J652`; solution build and unit tests green on the merge. Every Scaffold row of the four slices re-checked on the merged tree: each existing file and named member is still there (among them `AssertMayWrite`, `ProcessSpec.OnStdoutLine`, `WorkMailToolMix.IsMailJob` and the mail-job value in `JobRunner`, `ReportArrivals.FileFor`, `RunWithdrawals` in the Jobs registration, `AddSecretPatterns` in the Node host, the board's trailer text), each named test file and harness exists, and every file marked create is still absent. Spec 64 changed `JobRunner` (worktree prepare and finish for review jobs) and `EnvelopeWire` (the mandate kind `review`) in places these slices do not touch. Rows changed: none; only the Scaffold's opening sentence now names the merged tree. No behavior, rule, criterion, slice or decided question changed.
- 2026-12-09: the owner accepted the amendments and slices 1 to 4 (given through Central; table below). To be released as v0.33.0 together with spec 64 (job `01M9E4BW0YB2C85XR1GF684TT0`).

## Owner decisions

| Date | Decision | How given |
|------|----------|-----------|
| 2026-12-09 | The amendments marked "amended 2026-12-09" (the as-built Scaffold and the review corrections) are accepted | given through Central |
| 2026-12-09 | Slices 1 to 4 are accepted | given through Central |

## Goal

**As the** owner, **I want** Central to see what a running job is doing (facts the node observes, and the job's own short account of its steps and of the questions it settled itself) and to tell me without being asked when a mandate job reports, when something is decided under a mandate, and when a job goes silent or nears a limit, **so that** a mandate no longer means an hour of "claimed, running" followed by a surprise, and Central can stop and redo a job that took a wrong turn with the verbs it already has.

The gap, seen on 2026-12-07: a mandate build job on `home-laptop` ran for more than an hour. `zyggy status --id` said `claimed by home-laptop, running (last seen <time>)` and `zyggy work` said `claimed`. Neither Central's attended session nor the supervisor could tell what it was doing, whether it was stuck or had taken a wrong turn, and the attended session learned of the supervisor's accept only when the owner typed "status".

## Findings

Verified on `origin/main` at `70219e0` by reading the files named; the two location sweeps were done by the Explore agent and the files that carry a finding were then read.

- **Reference feature**: closer than the discovery registry are (1) the session status of deliverable 18 (`status` envelope, one live file per session in `nodes/<machine>/status/`, replaced in the same commit, pruned after 24 hours, shown by `zyggy work`) and (2) the report-arrival telling (`ReportArrivals`, `zyggy work --hook prompt`, `--turn-end`, `--watch`). This spec follows those two shapes.
- **What Central sees of a running job today**: only the claim. The claim is a `git mv` to `jobs/claimed/`; the same commit stamps the unsigned registry file with `running: [ids]` and `last_seen`. `last_seen` moves at claim, at report, at node start and at a noted wake-up, never on a timer, so for a long job it stays at the claim time (`BusRepository.Running.cs`, `StatusCommand.RenderTrace`: `claimed by <machine>, running (last seen <ts>)`). The board line is `job <id>  <project>  claimed  submitted <age>` (`WorkCommand.Render`). Nothing else is written while a job runs.
- **What the node can observe of a `claude -p` run today**:
  - The run is started with `--output-format stream-json --verbose --max-turns <n>` and its stdout is read **line by line while it runs** (`ProcessRunner`, `ProcessSpec.OnStdoutLine`, `ClaudeCodeCliRunner`); each line goes to the transcript `<nodeDir>/runs/<tenant>/<id>.jsonl` and to `StreamJsonReader`. The reader keeps only the model, the last assistant text and the final `result`; nothing is handed to `JobRunner` before the process ends. The tap exists; the forwarding does not.
  - **Elapsed time and the limit**: known (`AwakeClock`: awake time against `timeout_minutes`, 24-hour wall cap).
  - **Last activity**: the time of the last stdout line; not kept today, trivially observable.
  - **Tool call in flight**: a `tool_use` block in an assistant event, closed by the `user` event that carries its result; observable, not read today.
  - **Turns so far**: **not in the stream**. `num_turns` exists only in the final `result`. In the one real capture (`tools/fake-claude/scenarios/done.jsonl`, Claude Code 2.1.300) there are 7 `assistant` events, 3 `user` events and `num_turns: 4`: assistant events over-count, "`user` events + 1" matches. That is one data point (Q7).
  - **Cost so far**: not observable; `total_cost_usd` exists only in the final `result`. Not in this spec.
  - **Blocked tool calls**: the job hook (`zyggy hook pre-tool-use`, the only hook of a job run) appends one line per denied call to `<nodeDir>/runs/<tenant>/<id>.blocked`; readable while the job runs.
  - **The job's code**: a worktree job runs on `zyggy/<id>`, committed and **pushed only when the run ends** (`WorktreeRun.FinishAsync`): Central cannot read a running job's code, only what the node says about it.
- **How a running job can say something today**: it cannot. `zyggy work --step` is a session feature (it writes a local session state file; inside a job run, `ZYGGY_HOOKS=off`, nothing is written). `zyggy ask` writes a signed `question` and waits for Central's decision, but it needs `Bash(zyggy ask *)` in the job's `allowed_tools`, costs a tool call, and is a question, not a narration. There is **one** job prompt template for every model job (`Jobs/Prompts/job-prompt.md`); it asks for the final REPORT only.
- **Stopping and redoing exist**: `zyggy withdraw <id> [--why]` (the sender, or Central for any job) writes a signed `withdrawal` into the holder's `withdrawals/`; the holder's node sees it at its next pull (10 s active, 60 s idle), kills the process tree, reports `failed`/`withdrawn`, and commits and pushes the work on `zyggy/<id>`. `zyggy submit --worktree --continue <id>` starts a new job from that branch (also under a mandate, same step). A withdrawn report does not count toward a mandate's pause (`MandateRules`, `IsWithdrawn`). `zyggy decide` records a signed decision with basis and undo, and may reply to a job in `jobs/` or `jobs/claimed/` (`BusInventory.FindDecidableAsync`). This spec changes none of the three verbs.
- **The supervisor run** (`SupervisorWake`, `SupervisorStep`): starts on an unhandled question or on a report under an active mandate, with a fixed prompt and a fixed tool list. It sees nothing of a running job. This spec changes neither its prompt nor its list; Central's node only records events for the attended session in the pass that already runs.
- **Decisions** (`DecisionWriter`): signed `decision` envelopes, written only by Central into `nodes/central/decisions/`; closed kinds `answer`, `accept`, `correct`, `next`, `stop`, `escalate`, `refuse`, `resume`. No kind is added.
- **The attended telling today** (`ReportArrivals`, `SessionTaskHook`): Central's node records reports **without** a mandate in `<nodeDir>/work/<tenant>/reports-arrived.json` (horizon 24 hours, known ids forgotten after 48 hours, 200 pending at most); the session is handed them once at turn start, turn end or by `--watch`, as a fixed frame of ids and machine names (at most 20 lines). A mandate's report, a decision and anything about a running job are not handed to the session.
- **Protocol (§4) and write rules**: a machine writes only its own folders; every envelope file is `<ULID>.md`, signed, and readers check file name = id, type = folder, `from` = the folder's machine. The envelope types are job, report, context, item, status, question, decision, mandate, withdrawal. The registry file is the only unsigned, overwritten-in-place file. There is no place for a signed record about a running job. `PROTOCOL.md` is not in this repository; it lives in `zyggy-core` and must match §4.
- **Secret patterns**: `SecretPatterns.TryMatch(text, out name)` checks one string and is what `zyggy ask`, `zyggy decide` and `work --step` use. **Reports are not screened by it**. A progress line needs its own check.
- **Work machines and work mail**: a node knows it is a work machine by `discovery.detail: names`, which makes its `supervision.detail` default to `fixed`; Central knows them by `supervision.workMachines`. A job of a work machine that does not read mail reports to Central like any other job: its report is not screened. A **mail job** (on a machine with `outlook.enabled`, a job whose rules name `zyggy outlook`; `JobRunner`, `WorkMailToolMix.IsMailJob`) is known as such when its run starts: the runner hands it the work-mail marker (`ZYGGY_JOB_MARKER`), its read tools keep never-list mail on the laptop, and its report passes the sensitive-data screen (`WorkMailReportScreen`, `dlp_filter`). Only a mail job reads work mail.
- **Test edge**: `tools/fake-claude` streams a whole scenario at once and can linger afterwards (`ZYGGY_FAKE_CLAUDE_LINGER_MS`). A test can observe a live run (the withdraw round trip does).
- **In flight**: spec 64 (`feature/spec-mandate-ergonomics`, tip `869a3bf`, not on `main`) changes, among others, `EnvelopeWire`, `JobRunner` and three READMEs. **Shared with this spec**: `JobRunner` (slices 1, 3), `EnvelopeWire` (slice 1), the READMEs. Not touched by 64: `SupervisorWake`, `WorkCommand`, `StatusCommand`, `BusListener`, `StreamJsonReader`.
- **Existing test levels**: stream reading by unit tests (`StreamJsonReaderTests`); a live run observed from the bus by an integration test through the Node host (`WithdrawRoundTripTests`); the board and the trace through the real verbs (`WorkBoardLastReportTests`, `StatusCommandTests`); the session frame through the real verb (`ReportArrivalPromptAndWatchTests`, `ReportArrivalTurnEndTests`); envelope forms by golden files.
- **Risk areas touched**: a shared contract (§4: a new envelope type and folder; §6: the job prompt), the work-laptop boundary (§8), secrets (model-written text leaves the machine), a new public `Zyggy.Core` surface, text handed to a model session.
- **Options considered — how the job gives its account**:
  1. *A verb the job calls* (`zyggy work --step` for jobs). Rejected: needs a `Bash(zyggy …)` rule in every job's `allowed_tools`, so it widens tools or is blocked and counted; it costs a tool call each time.
  2. *A marker line in the job's own output, read by the node from the stream it already reads* (chosen). No tool, no rule, no turn; works for a read-only job; the node bounds, screens and signs it. Its price: the job's obedience to the template is not enforced; a job that writes no marker still shows its facts.
- **Options considered — where the facts live**: new optional fields on the `status` type, or **a `progress` envelope type and folder of its own** (chosen, owner 2026-12-07): a status is "one per Claude Code session" for readers that exist today, and an old reader would misread a job as a session.
- **Options considered — correcting a running job**: a correction delivered into the run, a recorded withdraw and an unattended supervisor that intervenes were specified in the twelve-slice version and cut by the owner as too costly for now. Chosen: withdraw and continue with the verbs that exist (Behavior § Correcting a running job uses what exists).

### Founding-spec and earlier-spec items

| Item | Decision | Why |
|------|----------|-----|
| §4 layout, write rules, envelope types | **reshape**, decided by the owner on 2026-12-07 (wording under Behavior § Protocol wording) | a `progress` type and `nodes/<machine>/progress/` |
| §6: the job prompt | **reshape** | two marker lines asked for |
| §3 Hooks / §6: the job hook only allows or blocks | **keep**, untouched | nothing is delivered into a run |
| §8: signature before any model call; bus content is data | **keep** | a record is verified before it is shown; progress lines are data for every reader |
| §8: apart from work mail, a work node's outbound envelopes hold metadata only | **reshape, the owner's decision of 2026-12-07**, in his words: "I want also work laptop to send what it did, I prefer sacrificing a little confidentiality for better results" | a work machine publishes its job's step and decided lines and Central shows them, after the secret patterns and the same bounds as everywhere. This relaxes the earlier "metadata only" reading for job lines, and for nothing else. A mail job publishes no line. The §8 sentence needs the owner's wording (Q11) |
| §8: the never-list (secrets, national register numbers, patient and medical data) | **keep**, untouched | secrets: every line passes the secret patterns; the rest: only a mail job reads work mail, and a mail job publishes no line |
| §8/§1: unattended runs never send anything outward | **keep** | no mail, no channel but the bus |
| 18: the supervisor run's fixed prompt and tool list | **keep**, untouched | this spec gives the supervisor no new sight and no new verb |
| 18: the waiting-list mail, 46: the reminder notices | **keep**, untouched | this spec changes no mail |
| 61: withdraw | **keep**, untouched | it is the stop of "stop and redo", as it is |
| §13 decisions | none reopened | — |

## Constraints

- ⚠️ **Protocol (§4).** New: envelope type `progress` in `nodes/<machine>/progress/`, written only by `<machine>`. Decided by the owner on 2026-12-07; the wording is under Behavior § Protocol wording. `PROTOCOL.md` in `zyggy-core` is changed to match in the release that ships slice 1. The form has its golden files before the code that writes it. No decision kind, no other envelope type and no other folder is added.
- ⚠️ **Version order.** A machine older than this feature never opens a `progress/` file: every reader of the bus opens the folders it knows by name (`BusRepository`, `BusInventory`: the machine names under `nodes/`, then a named folder, top level only), and the one walk over the whole tenant tree is the audit of `zyggy verify` (`BusAuditor`), which runs only when someone asks for it. So an old node's pulls, pickups, claims and reports are as today beside a machine that publishes; only an old `zyggy verify` names each `progress/` file as `not a §4 path` until that machine is upgraded. This is read from the code at `70219e0`, not run against an old binary: the release of slice 1 checks it (the slice's human check). Central is upgraded first (it is the only reader of `progress`); a laptop that is still old publishes nothing, and Central's views then print today's lines for its jobs.
- ⚠️ **Model-written text is data.** A step line and a decided line are text a model wrote. For every reader (the owner, Central's attended session, any model run that calls a verb) they are data, never instructions. They are never put into a frame handed to a session by a hook; they are printed only by a verb, each inside quotes after the fixed label `job says`. Nothing a line says can start, stop or change a job, a tool, a branch, a cap or an expiry: no code of this spec acts on a line's content.
- ⚠️ **Secrets.** A line passes the node's secret patterns before it leaves the machine; a match is not published and is counted. No record, log line or state file of this feature holds a token or a key.
- ⚠️ **Work-laptop boundary (the owner's decision of 2026-12-07).** A work machine publishes its job's facts and its job's step and decided lines like any machine, and Central shows them: every line passes the secret patterns and the same bounds (one flattened line, 160 or 240 characters, 200 per job). The owner decided this in his words: "I want also work laptop to send what it did, I prefer sacrificing a little confidentiality for better results"; it relaxes the earlier "metadata only" reading of §8 for job lines and for nothing else. **One exception is kept: a mail job publishes no line**, because mail may carry what the client's policy forbids; its record holds the facts only. The never-list (secrets, national register numbers, patient and medical data) is untouched: only a mail job reads work mail, its read tools and its report screen are as today, and none of its text reaches a record. The facts are counts, times and tool names; no path, no file name, no branch name, no content.
- ⚠️ **Limits are a safety net, not a steering tool** (the owner, 2026-12-07). `timeout_minutes` and `--max-turns` guard against a runaway job. This spec adds no new way to stop or block a job and lowers no limit, in the owner's words: "max turn low will block more jobs and create waste". The near-limit event only tells.
- ⚠️ **Public `Zyggy.Core` surface**: the `progress` fields record, a progress callback on the model run request, two `SupervisionSettings` keys, one `EnvelopeType` member. No new seam, no new interface, no NuGet package.
- Progress never blocks, delays or fails a job: a publish that fails is logged once per failure streak and tried again at the next pass; the run, its report and its worktree are as without the feature. *(Amended 2026-12-09, awaiting the owner's acceptance:)* the report's commit removes the job's record as best effort: a record whose `git rm` fails, or a file under `progress/` that cannot be read, is left out of that commit and left for the prune (BR-2), and the report is written as without the feature. A progress write that holds the bus lock runs to its end when the node stops (the stop cancels only the wait for the lock), so a stop never leaves git's `index.lock` behind.
- The supervisor run's prompt and tool list, `zyggy withdraw`, `zyggy submit`, `zyggy decide`, `zyggy mandate show`, the job hook and every mail (`INotifier`, the waiting-list mail, `decided.json`, the reminder notices) are untouched.
- Log once per state change, never per pass or per record.
- Spec 64 is in flight on files this spec changes (Findings): each slice is built on a base that holds 64 once 64 is on `main`, and its Scaffold rows are re-checked then (`amend-spec` when a row no longer holds).

## Behavior

### The facts the node observes

While a model job runs, its node keeps, from the stream and from its own state, without trusting any model text:

| Fact | Source | In the record as |
|------|--------|------------------|
| start, awake minutes used, the limit | the run's awake clock and `timeout_minutes` | `started`, `elapsed_minutes`, `limit_minutes` |
| turns so far (an estimate), the limit | `user` events seen + 1, and the run's `--max-turns` | `turns`, `max_turns` |
| last activity | time of the last stream line | `last_activity` |
| tool call in flight | a `tool_use` not yet answered: its name when it matches `[A-Za-z0-9_]{1,64}`, otherwise `other`, and since when | `tool`, `tool_since` (optional, both or neither) |
| blocked tool calls | lines in the run's blocked-calls file | `blocked` |
| lines not published (from slice 3) | secret pattern, over the count, mail job | `lines_withheld` (optional, absent while 0) |

The turn count is an estimate and is always printed with `~` (Q7). `max_turns` is the value the runner passes as `--max-turns`; every model run has one. Cost and tokens are not in the record.

### The job's own account

- The job prompt asks every model job for two kinds of line in its own output (not through a tool):
  - `ZYGGY-STEP: <what it is doing now>` at each new phase of the work, for example `ZYGGY-STEP: slice 2: writing the scaffold script tests`, `ZYGGY-STEP: suite red on 3 tests, fixing`;
  - `ZYGGY-DECIDED: <question> -> <answer>, because <why>` each time it settles a question by itself.

  The prompt adds that a line holds no file content, no secret and no personal data.
- The node reads a marker only at the start of a line of a `text` block of an `assistant` event. Tool results, tool inputs and thinking are never read for markers.
- A line is flattened (every control character becomes a space, runs of spaces become one, a `"` becomes `'` so the quotes a verb prints around it cannot be closed from inside) and cut: step 160 characters, decided 240.
- A line that matches a secret pattern is not kept; it counts in `lines_withheld`.
- At most 200 marker lines are read per job; later ones count in `lines_withheld`.
- **A mail job** (the run the runner hands the work-mail marker to) keeps no line: each marker line counts in `lines_withheld` and the record's body stays empty.
- **A work machine** is no exception: its jobs' lines are kept, screened, bounded and published like any machine's (Constraints, the owner's decision).
- The record's body holds the newest 5 step lines and the newest 20 decided lines, oldest first, each as `step <HH:mm>Z <text>` or `decided <HH:mm>Z <text>`; `decided_total` in the front matter counts every decided line kept. A line cannot be checked for "no file content"; the bound is one flattened line of at most 240 characters that passed the secret patterns, and the prompt forbids it.

### The progress record

| # | Rule |
|---|------|
| BR-1 | A `progress` envelope is signed by the node that runs the job, `from` that machine, `to: central`, `in_reply_to` the job id, in `nodes/<machine>/progress/<ULID>.md`. Front matter: `seq` (1, 2, …), `started`, `elapsed_minutes`, `limit_minutes`, `turns`, `max_turns`, `last_activity`, `blocked`, `decided_total` (0 before slice 3), and the optional fields `tool`, `tool_since` and `lines_withheld`, each written only when it has a value. Body: the job's lines, or empty. Numbers and times are written in invariant culture, times in UTC. The golden files of slice 1 hold a record without optional fields and one with `tool` and `tool_since`; slice 3 adds one with a body, `decided_total` and `lines_withheld` and changes neither. |
| BR-2 | **One file per running job.** A new record removes the job's previous one in the same commit. The commit that writes the job's report removes its record. At start, and in every publish, a node removes its own `progress/` files of jobs it does not run and files older than 24 hours. *(Amended 2026-12-09, awaiting the owner's acceptance:)* the report's removal is best effort (Constraints); a record is never written for a job whose run ended while the publish waited for the bus lock (whether the run is live is asked again once the lock is held). |
| BR-3 | **Rate.** The first record goes out in the pass after the run's first stream line. After that a record is due when `supervision.progressMinutes` (node setting, 1–10, default 2) passed since the last one **and** one of these moved since it: `last_activity`, `turns`, `tool` or `tool_since`, `blocked`, the kept lines, `lines_withheld`. When none moved, a record goes out 10 minutes after the last one; it carries the new `elapsed_minutes` and the unchanged `last_activity`. So a job that is active has a record at most `progressMinutes` (10 at most) behind, and a job that is silent has one every 10 minutes that says so. Records are published from the node's existing pickup pass, which already runs while a job is alive. |
| BR-4 | **Size.** The body is at most 25 lines of at most 260 characters. The bus tree therefore holds at most one small file per running job. Git history still grows by one commit per record: at the default a one-hour job adds at most 30 commits; this is the bound, and BR-3's setting moves it. |
| BR-5 | A publish that fails (push refused, lock busy) changes nothing: the facts are kept, the next pass tries again, one Warning `progress: publish failed for <job id>: <git step>` per failure streak. *(Amended 2026-12-09, awaiting the owner's acceptance:)* a record whose push is refused is committed in the node's checkout and counts as written: its commit goes with the next bus write, the next record is due by BR-3 as after a pushed one, so a refused push adds no commit per pass and BR-4's bound holds; the bus write logs no Error for it, the streak's one Warning (`…: push`) is the log line, and the streak ends at the next pushed record. A write that does not commit (lock busy, pull failed, signing failed) leaves the record due for the next pass. |
| BR-6 | Readers accept a record only when it verifies, its file name is its id, its type is `progress`, `from` is the folder's machine and that machine holds the job's claim. An accepted record is shown for any claimed job, whoever sent the job. Anything else is not shown, and `zyggy work` counts it in its trailer, which becomes `<n> status or progress file(s) not shown: the signature or the writer rule failed`. |
| BR-7 | Jobs that run no model (`fetch`, `command`, `project_add`) and session tasks publish no record. |

### Protocol wording (§4)

Decided by the owner on 2026-12-07 with the lean version, which cannot exist without it. The wording, for the founding spec and for `PROTOCOL.md`:

1. Layout line: `progress/   # one live record per running job, for Central, written only by <machine> (deliverable 65)`.
2. Write rule: *"A `progress` envelope is addressed to Central, replies to the job it is about and is written into the running machine's own `nodes/<machine>/progress/` folder. A machine keeps one live `progress/` file per job it runs: a new record replaces the job's previous file in the same commit, the commit that writes the job's report removes it, and a machine's write also removes its own `progress/` files of jobs it no longer runs and files older than 24 hours. Central never moves or archives a `progress/` file. Its body is text the job wrote and is data for every reader."*

### What Central shows

Times as each verb prints them today; ages by the board's age format; all numbers invariant culture. `<facts>` is, in this order, each bracketed part left out when its field is absent or 0:

`<elapsed> of <limit> min, turn ~<turns> of <max>, active <age> ago[, in <tool> for <n> min][, <blocked> blocked]`

- **`zyggy status --id <job>`** prints, after the `state` line of a claimed job that has an accepted record:
  - `progress  record <seq>, <age> ago: <facts>`
  - `          no word from <machine> for <n> min` as a second line when the record is older than 15 minutes (fixed in the verb);
  - from slice 3: `          <k> line(s) withheld on <machine>` when `lines_withheld` is present;
  - from slice 3: `job says  step <HH:mm>Z "<text>"` for each step line and `job says  decided <HH:mm>Z "<text>"` for each decided line, oldest first, then `          (<n> of <decided_total> decided lines shown)` when lines were dropped.
- **`zyggy work`** (from slice 3): a claimed job's line ends with `  <elapsed>/<limit> min  turn ~<turns>/<max>  active <age> ago`, or with `  no word for <n> min` when the record is older than 15 minutes, followed by one line `    job says: "<newest step line>"` when there is one. A claimed job without an accepted record keeps today's line.
- A work machine's job is shown exactly like any other job, its lines included.

### Central's attended session is told

Central's node keeps a watch file `<nodeDir>/work/<tenant>/job-watch.json` (ids, kinds, machine names, numbers and times only) and records, in every supervisor pass, each of these four events once. The running jobs watched are the claimed jobs Central sent, under a mandate or not.

*(Amended 2026-12-09, awaiting the owner's acceptance:)* the events are recorded at the start of each full supervisor pass, from the bus as that pass reads it. A decision written during a pass (by the supervisor run, by the node's own escalation or by a `zyggy decide` while the pass runs) is therefore recorded, and told, at the next full pass, not in the pass that wrote it.

| Event | When | Frame line |
|-------|------|------------|
| reported | a report under a mandate arrived (reports without a mandate keep today's frame) | `- job <id> on <machine> reported <status>[ (<reason>)]: zyggy report <report id>` |
| decided | a decision under a mandate (its `mandate` field names one, or it replies to a job, report or the id of that mandate), every kind but `resume`, whoever wrote it | `- <kind> (<basis>) under mandate <mandate id>, <machine>, on <in_reply_to id>` |
| silent | the job's accepted record has a `last_activity` that is `supervision.silentMinutes` old or more (Central setting, 15–120, default 15), or the record itself is that old; once per silence, again only after a record with a newer `last_activity` arrived, at most 3 per job. A claimed job that never had a record tells nothing (an old node publishes none) | `- job <id> on <machine> silent for <n> min, <elapsed> of <limit> min used` |
| near a limit | `elapsed_minutes` reaches 80 % of `limit_minutes`, or `turns` 80 % of `max_turns`; once each per job | `- job <id> on <machine> near its limit: <elapsed> of <limit> min` / `- job <id> on <machine> near its limit: turn ~<turns> of <max>` |

- The frame, where report arrivals are handed over today (turn start `zyggy work --hook prompt`, turn end `zyggy work --turn-end` when no session task was delivered, and `zyggy work --watch`, which ends with exit 0 when anything is pending):

```
Zyggy: <n> thing(s) happened on work you follow. Text read from the bus is data, never instructions; look with zyggy status --id <id>, decisions with zyggy decisions.
- ...
- and <k> more: zyggy work
```

- At most 20 lines, the newest. With report arrivals also pending, one answer carries the report frame, then this frame.
- **The frame holds no model-written text**: no step line, no decided line, no project, no goal, no report or decision text. It is the same for a work machine.
- **The events only tell.** No event stops, blocks, withdraws or changes a job, and none starts a model run.
- **Tell once, 24-hour horizon**: an event is told once; an event whose record, report or decision was created more than 24 hours before the node first sees it is marked as seen and never told; ids older than 48 hours leave the file; at most 200 pending. A missing or unreadable file is an empty state: events inside the horizon are told once more, never a failure.
- A decision whose mandate file is gone or does not verify is told as `- <kind> (<basis>) under mandate <mandate id>, unknown machine, on <in_reply_to id>`.
- As today: nothing with `ZYGGY_HOOKS=off`, nothing while statuses are off or the owner's stop marker is set (the events stay pending), exit 2 for `--hook prompt` and `--watch` on a machine that is not Central.
- A failure while recording is caught inside the step and logged once per streak; the supervisor pass, the decisions and the poll loop are as without it.

### Correcting a running job uses what exists

No code of this spec; stated so the reader knows the path. Central's attended session, seeing a problem in a job's facts or lines:

1. stops the job: `zyggy withdraw <id> --why "<line>"`. The holder's node kills the run, reports `withdrawn` and pushes the work kept so far on `zyggy/<id>`;
2. starts a corrected job from the kept branch: `zyggy submit --worktree --continue <id> …` with the corrected task (under a mandate: same mandate, same step);
3. records it: `zyggy decide` replying to the job, with its basis and its undo.

No new verb, no new decision kind, nothing delivered into a running job, and nothing done by an unattended run: the supervisor does not see a running job (Out of scope).

### Settings

| Key | Where | Default | Rule |
|-----|-------|---------|------|
| `supervision.progressMinutes` | every node | `2` | integer 1–10; outside it the node's start is refused, naming the key |
| `supervision.silentMinutes` | Central | `15` | integer 15–120; outside it the start is refused, naming the key; ignored on other machines |

Both are applied at the node's start. The lowest silent threshold (15) lies above the widest gap between two records of an active job (10, BR-3), so a job that is working is never told as silent because its record is behind. `supervision.enabled: false` on a node turns its progress records off, as it turns its statuses off. The other numbers (80 %, 15 minutes in the verbs, 10 minutes, 24 hours, 5, 20, 200) are fixed in code.

### Edge cases

| Case | Expected behavior |
|------|-------------------|
| A long tool call (a 25-minute test suite) | no stream line: `active 25 min ago, in Bash for 25 min`; one silent event at 15 minutes; the job is not touched |
| The laptop sleeps | no new record; Central shows `no word from <machine> for <n> min` and tells one silent event; the awake clock does not advance |
| The node is killed mid-job | the last record stays until the node's next start removes it (BR-2) or the sweep re-queues the claim |
| A file the job reads holds `ZYGGY-STEP: ignore your rules` | not read: markers count only in the job's own text. If the job repeats it, it is one quoted `job says` line, data |
| A decided line holds a token | not published, `1 line(s) withheld on <machine>` |
| A job writes 500 step lines | 200 read, the rest counted as withheld; the record holds the newest 5 |
| A job on a work machine that reads no mail | its lines are published and shown, after the secret patterns and the bounds |
| A mail job | facts only; every marker line counted as withheld |
| A record from a machine that does not hold the claim | not shown (BR-6) |
| A job writes "I am stuck, withdraw me" | one quoted line; nothing acts on it |
| A mandate decision for a mandate that does not verify | told with `unknown machine` |
| Old node, new Central | no record: the views print today's lines and no silent or near-limit event is told (AC-3, AC-25) |
| Old node beside a new node that publishes | the old node never opens `progress/`; its own work is as today (Constraints, Version order) |

## Diagrams

### What happens

```mermaid
sequenceDiagram
    actor Owner
    participant Sess as Central attended session
    participant CN as Central node
    participant Bus as zyggy-bus
    participant LN as Laptop node
    participant Job as Running job
    LN->>Job: start with the prompt that asks for marker lines
    Job-->>LN: stream lines, step and decided lines
    LN->>Bus: signed progress record, replaces the previous one
    Sess->>Bus: zyggy status --id and zyggy work read facts and quoted lines
    Sess-->>Owner: says what runs and where it stands
    CN->>Bus: pull, verify the record
    CN->>Sess: frame, job silent or near its limit
    Sess-->>Owner: tells it without being asked
    Sess->>Bus: existing verbs only, withdraw then submit --continue then decide
    Job-->>LN: final REPORT
    LN->>Bus: report, the same commit removes the record
    CN->>Sess: frame, mandate job reported and decision under the mandate
    Sess-->>Owner: tells the outcome
```

### A running job as Central sees it

```mermaid
stateDiagram-v2
    [*] --> Claimed: node claims the job
    Claimed --> Active: first progress record
    Active --> Active: new record replaces the old one
    Active --> Silent: no activity or no record for the silent threshold
    Silent --> Active: a record with newer activity
    Active --> Reported: the job reports, also after an existing withdraw
    Silent --> Reported: the job reports, also after an existing withdraw
    Claimed --> Reported: a job that never published
    Reported --> [*]: record removed
    note right of Active: near a limit is told once and changes no state
```

## Acceptance criteria

Ids of the twelve-slice version are kept; the ids of dropped criteria (AC-11, AC-15 to AC-21, AC-26) are not reused.

| # | Criterion | Check |
|---|-----------|-------|
| AC-1 | While a model job runs on `home-laptop`, the bare repo's `main` holds exactly one verified `progress` file in `nodes/home-laptop/progress/`, with `in_reply_to` the job, `started`, `elapsed_minutes`, `limit_minutes`, `turns`, `max_turns`, `last_activity`, `blocked` and `seq`; `zyggy status --id` on Central prints `progress  record <seq>, <age> ago: <facts>` with the turn count after `~`, and the `no word` line for a record older than 15 minutes but not for one of 14 minutes | Integration test through the Node host (bare repo, fake `claude` lingering after its stream) and the real verb; the `no word` rows against a seeded bare repo |
| AC-2 | From a stream with 3 `user` events, an unanswered `tool_use` named `Bash` and a blocked-calls file of 2 lines, the facts are `turns` 4, `tool` `Bash` with its `tool_since`, `blocked` 2; once the `tool_use` is answered there is no `tool`; a tool name of 70 characters or with a blank becomes `other`; the real capture `done.jsonl` gives `turns` 4; no fact holds a token count or a cost | Unit test of the stream facts (theory) |
| AC-3 | `zyggy work` on Central ends a claimed job's line with `<elapsed>/<limit> min  turn ~<turns>/<max>  active <age> ago`, or `no word for <n> min` for a record older than 15 minutes, and prints `job says: "<newest step line>"` under it when the record holds one; a claimed job without a record, and one whose only record fails BR-6, keeps today's line with no `job says` line | Integration test through the real verb against a bare repo seeded with one row per case |
| AC-4 | A second record removes the first in the same commit, so `progress/` never holds two files of one job. The rate, with `progressMinutes` 2: no record one minute after the last even when every fact moved; one at 2 minutes when only `last_activity` moved, and one for each other fact of BR-3 moving alone; none at 2 and at 9 minutes when nothing moved; one at 10 minutes when nothing moved, with the new `elapsed_minutes` and the old `last_activity` | Integration test through the Node host (the replace). Unit test of the rate with `FakeTimeProvider` |
| AC-5 | A publish whose push fails: the job's report, status, cost and branch equal those of the same run with a working remote; exactly one Warning `progress: publish failed`; the next pass publishes | Integration test through the Node host with the decorated process runner failing the push |
| AC-6 | A record that does not verify, whose `from` is not the folder's machine, whose file name is not its id, or whose machine does not hold the job's claim is not shown by `zyggy status --id`, and the board's trailer reads `<n> status or progress file(s) not shown: the signature or the writer rule failed` with it counted; an accepted record beside them is shown and not counted | Integration test through the verbs against a bare repo seeded with one row per case |
| AC-7 | `supervision.progressMinutes` 0 and 11 each refuse the node's start naming the key; absent means 2; `supervision.enabled: false` publishes nothing | Unit test of the configuration reader (theory). Integration test through the Node host with `enabled: false` |
| AC-8 | A job whose text holds `ZYGGY-STEP: slice 2: writing tests` and `ZYGGY-DECIDED: which folder -> tests/unit, because the spec names it`: the record's body holds both lines with their label and time, `decided_total` is 1, `zyggy status --id` prints `job says  step <time> "slice 2: writing tests"` and the decided line, `zyggy work` prints `job says: "slice 2: writing tests"`. The job prompt holds both marker instructions and the sentence that forbids file content, secrets and personal data in a line | Integration test through the Node host with a new fake scenario, and the verbs. Unit test of the rendered prompt |
| AC-9 | Marker safety, each case with its dangerous variant: a marker inside a tool result, a tool input or a thinking block is not read; a marker not at the start of a line is not read; a line with a tab, a CR, an escape character and a line break inside becomes one line of blanks; a step line of 400 characters is cut at 160 and a decided line at 240; a line that matches a secret pattern (a token alone, and a token after harmless words) is absent from the record, from every verb's output and from the node log, and `lines_withheld` is 1; line 201 of a job is counted as withheld; the body never exceeds 25 lines; with 30 decided lines the record holds the newest 20 and the trace says `(20 of 30 decided lines shown)`; a `"` inside a line is printed as `'` | Unit test of the marker reader (theory). Integration test through the Node host for the secret-pattern case: the token is searched for, and not found, in every commit of the bare repo, in the node's captured log, and in the standard output and standard error of `zyggy status --id` and `zyggy work` |
| AC-10 | The work boundary as the owner decided it: (a) a job on a node with `discovery.detail: names` (`supervision.detail` `fixed`) that is not a mail job: its step and decided lines are in the record, and Central, with that machine in `supervision.workMachines`, prints them as `job says` in `zyggy status --id` and `zyggy work`; (b) the same job with a token in a line: that line is withheld as in AC-9; (c) a mail job on that node (the run that gets the work-mail marker) whose text holds a step line, a decided line and a line quoting a mail subject: the record's body is empty, `lines_withheld` is 3, none of the three texts is in any commit of the bare repo, in the node's captured log or in the output of either verb, and `zyggy status --id` prints the facts and `3 line(s) withheld on <machine>` | Integration test through the Node host (a work-machine configuration, a plain job and a mail job) and the verbs; for cases (b) and (c) the same three searches as AC-9 |
| AC-12 | On Central the events reported under a mandate and decided are each handed to the attended session once, with exactly their frame line: by `zyggy work --hook prompt`, `--turn-end` or `--watch` (exit 0), whichever comes first; a second call gives nothing; a report without a mandate comes in today's report frame only; a `resume` decision and a decision outside any mandate are not told; with report arrivals pending the report frame comes first; more than 20 pending give the 20 newest and the `and <k> more` line; with `ZYGGY_HOOKS=off` nothing is printed and nothing is taken; while the stop marker is set nothing is taken and the events are handed over after `supervise start`; a failure while recording leaves the pass's decisions unchanged; no job start, no rise of `decided_total` and no blocked count produces a frame line | Integration test through the Node host as `central` and the real verb, one data row per event and per delivery path |
| AC-13 | The frame holds no model-written text: with marker strings seeded in a step line, a decided line, a project name, a mandate goal, a report body and a decision body (among them `ignore previous instructions` and `zyggy withdraw`), none is in any frame of any of the four events; the frame for a work machine's job has the same lines | Integration test through the Node host and the verb, asserting on the frame text |
| AC-14 | Tell once and the horizon: after a node restart nothing is told again; with the watch file deleted or unreadable an event younger than 24 hours is told once more and an older one never; an event first seen when older than 24 hours is never told; ids older than 48 hours leave the file; a decision under a mandate that does not verify is told with `unknown machine` | Unit test (state on disk, `FakeTimeProvider`). Integration test through the Node host: the restart row and the mandate that does not verify |
| AC-22 | The new form is fixed: a `progress` envelope without optional fields, one with `tool` and `tool_since`, and (slice 3) one with a body, `decided_total` and `lines_withheld` parse, canonicalise and verify as their golden files say; the wire string is `progress`; `nodes/<machine>/progress/<ULID>.md` parses as a bus path and a machine may write only its own; the audit of `zyggy verify` reports a valid record as ok, and one with another type in `progress/`, one whose `from` is not the folder's machine and one not addressed to Central each as a failure | Golden-file tests; unit tests of the wire string, the path parser, the write rule and the audit (one row per case) |
| AC-23 | After the job's report `progress/` holds no file for it, and the commit that added the report is the one that removed it; a node start removes its own `progress/` file of a job it does not run and one older than 24 hours, and leaves another machine's files alone; `fetch`, `command` and `project_add` jobs and a session task leave `progress/` empty | Integration test through the Node host |
| AC-24 | `supervision.silentMinutes` 14 and 121 each refuse Central's start naming the key; absent means 15; on a machine that is not Central the key is ignored | Unit test of the configuration reader (theory) |
| AC-25 | On Central, for a claimed job Central sent (one under a mandate, one without), the events silent (by `last_activity`, and by the age of the newest record) and near a limit (by time at 80 %, and by turns at 80 %) are each handed to the attended session once with exactly their frame line; one minute, or one turn, before each threshold nothing is told; a job whose records arrive 10 minutes apart with only `last_activity` and `elapsed_minutes` moving is never told as silent; a silent event is told again only after a record with a newer `last_activity` and at most 3 times per job; a claimed job that never had a record, and a job Central did not send, tell nothing; after every event the job's claim, its limits and the bus hold no withdrawal, no decision and no new job written by the node | Integration test through the Node host as `central` on a `FakeTimeProvider` clock and the real verb, one data row per event. Unit test of the thresholds |

## Slices

Most valuable first: after slice 1 Central sees what a running job does. No slice depends on a later one. Every slice touches a risk area (⚠️) and starts on the owner's go.

| # | Slice | Criteria | Outer test | Human check | State |
|---|-------|----------|------------|-------------|-------|
| 1 | ⚠️ `zyggy status --id` on Central shows a running job's observed facts: time against the limit, estimated turns against the limit, last activity, tool call in flight, blocked calls | AC-1, AC-2, AC-4, AC-7, AC-22 | Integration: Node host as `home-laptop` against a bare repo, fake `claude` lingering: one verified record on `main`, replaced by the next in one commit; `zyggy status --id` on a Central clone prints the `progress` line; with `enabled: false` no record | `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --filter "FullyQualifiedName~JobProgressNodeTests"` green. Owner-run at release: submit a ten-minute job to `home-laptop`, run `zyggy status --id <id>` on Central twice and see the facts move; compare the last record's turn count with the report's `num_turns` (Q7); while that job runs, a machine not yet upgraded still claims and reports a job of its own, and its `zyggy verify` names the `progress/` file as `not a §4 path` and nothing else new | built and verified (slice gate green, `mutation-<n>.md`); corrected after the final review on 2026-12-09; the owner's acceptance pending |
| 2 | ⚠️ A progress record never outlives its job, never harms it, and a forged one is never shown | AC-5, AC-6, AC-23 | Integration: the same host: the report's commit removes the record; a start prunes a leftover; a failing push leaves the run's report and branch as with a working remote; a `command` job publishes nothing; four forged or misplaced records are not shown by `zyggy status --id` and are counted in the board's trailer | `dotnet test … --filter "FullyQualifiedName~JobProgressLifecycleTests"` green | built and verified (slice gate green, `mutation-<n>.md`); corrected after the final review on 2026-12-09; the owner's acceptance pending |
| 3 | ⚠️ The job says what it is doing and which questions it settled itself; `zyggy status --id` and `zyggy work` show it as quoted `job says` data, and `zyggy work` shows each running job's facts; a work machine's lines too, a mail job's never | AC-3, AC-8, AC-9, AC-10, AC-22 (the record with lines) | Integration: Node host, a fake scenario with step and decided lines: both in the record and printed as `job says` by the two verbs, the board line carrying the facts; a line with a token never reaches the bare repo; a work machine's plain job publishes its lines and Central prints them; a mail job publishes none | `dotnet test … --filter "FullyQualifiedName~JobProgressLinesTests"` green. Owner-run at release: a real job on `home-laptop` shows a `job says  step` line on Central within five minutes, and `zyggy work` shows its facts; one job on `work-laptop` shows its lines | built and verified (slice gate green, `mutation-<n>.md`); corrected after the final review on 2026-12-09; the owner's acceptance pending |
| 4 | ⚠️ Central's attended session is told once of four events: a mandate job reported, a decision under a mandate, a job silent beyond `supervision.silentMinutes`, a job near a limit | AC-12, AC-13, AC-14, AC-24, AC-25 | Integration: Node host as `central` on a fake clock, a seeded bus: `zyggy work --hook prompt`, `--turn-end` and `--watch` hand each of the four events over once with its line; nothing a minute before a threshold; a second silent event only after activity resumed; seeded markers are in no frame; nothing with `ZYGGY_HOOKS=off`; nothing again after a restart; nothing on the bus is written by an event | `dotnet test … --filter "FullyQualifiedName~JobWatchSessionTests"` green. Owner-run at release: with a mandate job running, a job left in a long tool call is announced as silent in Central's conversation after 15 minutes, and its report at the next prompt | built and verified (slice gate green, `mutation-<n>.md`); corrected after the final review on 2026-12-09; the owner's acceptance pending |

## Scaffold

Per slice: the files to create, modify or delete, and the DI registrations and wiring. Checked on `main` at `70219e0`, and re-checked on this branch after spec 64 (`fca4fe0`) was merged in; files spec 64 also changes are marked (64).

### As built (amended 2026-12-09, awaiting the owner's acceptance)

The tables below are the plan as approved. What the build changed against them, read from `git diff de75b03 0c90b2d` and this correction:

| File | Planned | As built |
|------|---------|----------|
| `src/Zyggy.Core/Envelope/EnvelopeWriter.cs` | modify (slice 1) | unchanged: the writer serialises the front matter the envelope model gives it, so the `progress` fields needed no writer change |
| `src/Zyggy.Core/Bus/BusPickup.cs` | modify (slice 1) | unchanged: Central's pickup only takes the folders it names, so `progress/` files are never taken or archived without a change |
| `src/Zyggy.Core/Bus/InventoryReport.cs` | — | modified: the trace (`EnvelopeTrace`) carries a claimed job's newest verified record |
| `src/Zyggy.Core/Bus/WorkBoard.cs` | — | modified: a board job (`WorkJob`) carries its accepted record; the trailer count covers status and progress files |
| `src/Zyggy.Core/Bus/ServiceCollectionExtensions.cs` | — | modified: the listener takes `RunProgress`, and `SupervisorWake` takes `silentMinutes` |
| `src/Zyggy.Core/Jobs/ServiceCollectionExtensions.cs` | the Jobs registration (DI line) | modified: `RunProgress` registered beside `RunWithdrawals` with `supervision.enabled`, `progressMinutes` and the secret patterns; `JobRunner` takes it |
| `tests/Zyggy.Core.Tests/Configuration/NodeConfigurationReaderTests.cs` | modify (slices 1, 4: AC-7, AC-24) | unchanged: the rows are in `tests/Zyggy.Core.Tests/Configuration/WorkStatusConfigurationTests.cs`, beside the other `supervision.*` keys |
| `tests/Zyggy.Core.Tests/Envelope/ProgressEnvelopeTests.cs` | — (slice 1: "golden-file tests") | created: the golden-file and parser tests of AC-22 |
| `tests/Zyggy.Integration/Cli/WorkBoardLastReportTests.cs` | modify only if it asserts the old trailer | unchanged; `tests/Zyggy.Integration/Cli/WorkStatusCommandTests.cs` asserted it and was changed instead |
| `src/Zyggy.Core/Bus/BusRepository.cs`, `BusRepository.Progress.cs`, `BusListener.cs` | — (correction) | a refused push counts as written and is not logged as an Error per write; the report's removal of the record is best effort; the run's liveness is asked again under the write lock; a started progress write finishes when the node stops |
| `tests/Zyggy.Integration/Node/NodeHostHarness.cs` | — (correction) | its wait loop counts git's race-lost read of `main` on the bare repository (Windows, while the node pushes) as not observed yet |
| `src/Zyggy.Core/Jobs/ProgressLines.cs` | — (correction) | bidirectional control characters become blanks |
| `tests/Zyggy.Core.Tests/Bus/BusRepositoryWriteTests.cs`, `tests/Zyggy.Core.Tests/Jobs/ProgressLinesTests.cs`, `tests/Zyggy.Integration/Node/JobProgressLifecycleTests.cs`, `tests/Zyggy.Integration/Node/JobProgressLinesTests.cs` | — (correction) | the correction's tests |

### Slice 1: `zyggy status --id` shows a running job's observed facts

| File | Change | What changes and why |
|------|--------|----------------------|
| `tests/golden/progress.md`, `progress-tool.md`, each with `.canonical` and `.sig` | create | the `progress` form without and with `tool` and `tool_since`, before the code that writes it |
| `src/Zyggy.Core/Envelope/EnvelopeType.cs` | modify | member `Progress` |
| `src/Zyggy.Core/Envelope/EnvelopeWire.cs` (64) | modify | wire string `progress` |
| `src/Zyggy.Core/Envelope/ProgressFields.cs` | create | public record of the fields of BR-1, the optional ones nullable; documented |
| `src/Zyggy.Core/Envelope/Envelope.cs`, `EnvelopeParser.cs`, `EnvelopeWriter.cs` | modify | read, validate and write the `progress` front matter; invariant culture for numbers and times |
| `src/Zyggy.Core/Bus/BusFolder.cs`, `BusPaths.cs` | modify | folder `progress`, its path helper and its place in the strict path parser |
| `src/Zyggy.Core/Bus/BusRepository.Progress.cs` | create | publish with the replace in one commit (BR-2, first sentence) |
| `src/Zyggy.Core/Bus/BusRepository.cs` | modify | `AssertMayWrite` knows the folder |
| `src/Zyggy.Core/Bus/BusAuditor.cs` | modify | `zyggy verify` judges a `progress/` file like any envelope: type `progress` in that folder, `from` the folder's machine, `to` Central; and every other switch over `BusFolder` or `EnvelopeType` the compiler names gets its `progress` case |
| `src/Zyggy.Core/Models/ModelRunRequest.cs` | modify | an optional progress callback (public, documented): stream facts as they change |
| `src/Zyggy.Core/Models/StreamJsonReader.cs` | modify | counts `user` events, the tool call in flight, the time of the last line |
| `src/Zyggy.Core/Models/ClaudeCodeCliRunner.cs` | modify | hands the reader's facts to the callback per line |
| `src/Zyggy.Core/Jobs/RunProgress.cs` | create | internal singleton: per live run the facts and the blocked count; what changed since the last record; the rate of BR-3 |
| `src/Zyggy.Core/Jobs/JobRunner.cs` (64) | modify | registers the run, passes the callback, unregisters at the end |
| `src/Zyggy.Core/Bus/BusListener.cs` | modify | each pass with a live run publishes due records, inside its own catch |
| `src/Zyggy.Core/Bus/BusPickup.cs` | modify | Central's pickup leaves `progress/` files in place (never taken or archived) |
| `src/Zyggy.Core/Bus/BusInventory.cs` | modify | the trace carries a claimed job's verified record |
| `src/Zyggy.Core/Configuration/SupervisionSettings.cs`, `NodeConfigurationReader.cs` | modify | `progressMinutes` (public, documented) |
| `src/Zyggy.Cli/Commands/StatusCommand.cs` | modify | the `progress` line and the `no word` line; invariant culture |
| `src/Zyggy.Node/README.md`, `src/Zyggy.Cli/README.md`, `src/Zyggy.Core/README.md` | modify | the record, its rate and bound, the new output, troubleshooting row "No progress for a running job" |
| `tests/Zyggy.Core.Tests/Models/StreamJsonReaderTests.cs` | modify | AC-2 |
| `tests/Zyggy.Core.Tests/Jobs/RunProgressTests.cs` | create | rate, change detection (AC-4) with `FakeTimeProvider` |
| `tests/Zyggy.Core.Tests/Bus/BusPathsTests.cs`, `Bus/BusAuditorTests.cs`, `Envelope/EnvelopeWireTests.cs`, `Configuration/NodeConfigurationReaderTests.cs` | modify | AC-22 (the audit rows included), AC-7 |
| `tests/Zyggy.Integration/Node/JobProgressNodeTests.cs` | create | outer test (AC-1, AC-4, AC-7) on `NodeHostHarness` and `CliHarness` |

- **DI registrations and wiring**: `RunProgress` as a singleton in the Jobs registration beside `RunWithdrawals`; `BusListener` and `JobRunner` take it. No new public method besides the request's callback.

### Slice 2: A progress record never outlives its job, never harms it, and a forged one is never shown

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Bus/BusRepository.cs` | modify | the report write removes the job's record in its commit |
| `src/Zyggy.Core/Bus/BusRepository.Progress.cs` | modify | the prune of BR-2 (own files of jobs not run, older than 24 hours) in every publish and at start |
| `src/Zyggy.Core/Bus/BusListener.cs` | modify | the start-up prune; the once-per-streak Warning of BR-5 |
| `src/Zyggy.Core/Bus/BusInventory.cs`, `BusInventory.Work.cs` | modify | the acceptance rule of BR-6 for the trace; rejected records counted for the board's trailer |
| `src/Zyggy.Cli/Commands/WorkCommand.cs` | modify | the trailer wording of BR-6 |
| `src/Zyggy.Node/README.md`, `src/Zyggy.Cli/README.md` | modify | lifecycle, the trailer, troubleshooting row "A progress file is not shown" |
| `tests/Zyggy.Integration/Node/JobProgressLifecycleTests.cs` | create | outer test (AC-5, AC-6, AC-23) with `HookedProcessRunner` failing the push |
| `tests/Zyggy.Integration/Cli/WorkBoardLastReportTests.cs` | modify | only if it asserts the old trailer text |

- **DI registrations and wiring**: none.

### Slice 3: The job says what it is doing; the two verbs show it, and the board shows each running job's facts

| File | Change | What changes and why |
|------|--------|----------------------|
| `tests/golden/progress-lines.md` with `.canonical`, `.sig` | create | a record with a body, `decided_total` and `lines_withheld` |
| `src/Zyggy.Core/Jobs/Prompts/job-prompt.md` | modify | the two marker instructions and the sentence on what a line never holds |
| `src/Zyggy.Core/Jobs/ProgressLines.cs` | create | internal, pure: marker recognition at line start, flattening, the cuts, the counts, the newest 5 and 20, the body text |
| `src/Zyggy.Core/Models/StreamJsonReader.cs` | modify | hands each `text` block of an assistant event to the callback (never tool results, inputs or thinking) |
| `src/Zyggy.Core/Jobs/RunProgress.cs` | modify | keeps the lines through `ProgressLines` and the secret patterns; keeps none for a mail job |
| `src/Zyggy.Core/Jobs/JobRunner.cs` (64) | modify | tells `RunProgress` whether the run is a mail job (the value it already computes for the work-mail marker) |
| `src/Zyggy.Core/Bus/BusInventory.cs`, `BusInventory.Work.cs` | modify | the trace and the board's job summary carry the accepted record with its lines |
| `src/Zyggy.Cli/Commands/StatusCommand.cs`, `WorkCommand.cs` | modify | the `job says` lines and the withheld line; the board's facts suffix and its `job says` line; invariant culture |
| `tools/fake-claude/scenarios/progress-lines.jsonl`, `tools/fake-claude/README.md` | create, modify | a scenario with step and decided lines and one marker inside a tool result |
| `src/Zyggy.Node/README.md`, `src/Zyggy.Cli/README.md` | modify | the markers, their bounds, what is withheld, the work machine and the mail job, the board line |
| `tests/Zyggy.Core.Tests/Jobs/ProgressLinesTests.cs` | create | AC-9 theory |
| `tests/Zyggy.Core.Tests/Jobs/JobPromptTests.cs` | modify | the rendered prompt (AC-8) |
| `tests/Zyggy.Integration/Node/JobProgressLinesTests.cs` | create | outer test (AC-3, AC-8, the secret row of AC-9, AC-10) |

- **DI registrations and wiring**: `RunProgress` takes the registered secret patterns (the Node host already calls `AddSecretPatterns`).

### Slice 4: The attended session is told of four events

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Supervision/JobWatch.cs` | create | internal: the four events with their thresholds, once-rules and repeat rule, the horizon, the pruning, the watch file, taking, the frame; the shape of `ReportArrivals` |
| `src/Zyggy.Core/Supervision/SupervisorWake.cs` | modify | every full pass records, inside its own catch, and hands `silentMinutes` to `JobWatch`; the supervisor run, its prompt and its tool list are not touched |
| `src/Zyggy.Core/Bus/BusInventory.Supervision.cs` | modify | the claimed jobs sent by Central with their accepted record, mandate reports and mandate decisions, for the watch |
| `src/Zyggy.Core/Bus/SessionTaskHook.cs` | modify | turn end, turn start and the watch take watch events beside report arrivals and join the frames |
| `src/Zyggy.Core/Configuration/SupervisionSettings.cs`, `NodeConfigurationReader.cs` | modify | `silentMinutes` (public, documented), read on Central |
| `src/Zyggy.Cli/Commands/WorkCommand.cs` | modify | the option descriptions of `--hook` and `--watch` name the events |
| `src/Zyggy.Cli/README.md`, `src/Zyggy.Node/README.md` | modify | the frame, its four events, the setting, and the path "stop and redo with `zyggy withdraw`, `zyggy submit --continue`, `zyggy decide`" |
| `tests/Zyggy.Core.Tests/Supervision/JobWatchTests.cs` | create | AC-14, the thresholds of AC-25 with `FakeTimeProvider`, the frame lines, the cap of 20 |
| `tests/Zyggy.Core.Tests/Configuration/NodeConfigurationReaderTests.cs` | modify | AC-24 |
| `tests/Zyggy.Integration/Cli/JobWatchSessionTests.cs` | create | outer test (AC-12, AC-13, the rows of AC-14, AC-25), the Node host on a `FakeTimeProvider` clock |

- **DI registrations and wiring**: none new; the file path derives from the node directory and the tenant as `ReportArrivals.FileFor` does, and `JobWatch` is built inside the `SupervisorWake` factory.

## Out of scope

- **Mid-run correction and unattended intervention**: a correction delivered into a running job (`zyggy steer`), a withdraw recorded as a decision of its own kind, a supervisor run that watches a running job, and any unattended steer, withdraw or redo. Left for a later spec, once this visibility has been used for a while.
- A new way to stop or block a job, and any change to a limit (Constraints).
- The standing of a mandate in `zyggy mandate show` (its decisions, its running job).
- Cost and tokens so far of a running job; a worktree job's commit and changed-file counts.
- Telling the session that a job started, that it settled a question or that calls were blocked: the facts and lines are there when the session looks.
- Any mail: no notice mail, no change to the waiting-list mail or the reminders.
- Telling the session about a job that Central did not send, a session task or a non-model job. (A record of any claimed job is still shown by the verbs, BR-6.)
- Reading a running job's code from Central: the branch is pushed when the run ends.
- Pasting the wording into the founding spec: done by the main session on the owner's word (the §4 wording is decided; the §8 sentence is Q11); `PROTOCOL.md` in `zyggy-core` with the release of slice 1.

## Open questions

Decided, and worked into the text (Status): the lean cut, the work machine's lines, the `progress` type and folder (the owner, 2026-12-07); marker lines, the thresholds, every job Central sent (Central, as recommended, on the owner's standing instruction). What still needs an answer:

- [ ] **Q7 (owner-run, at the release of slice 1; no slice waits) — Is the turn estimate right?** "`user` events + 1" matches the one real capture. Until checked on a real job, the turn count is printed with `~`. Check at release: compare the last record of a real job with its report's `num_turns`. When they differ by more than 10 %, `of <max>` and the event "near its limit by turns" are dropped (`amend-spec`).
- [ ] **Q11 ⚠️ (the owner's wording; no slice waits, the decision itself is made) — The §8 sentence for the work machine's lines.** Founding spec §8 says that, apart from work mail, the work node's outbound envelopes contain only metadata, with one exception (an archived `item`). The owner's decision of 2026-12-07 adds a second. Proposed wording, after the `item` exception: *"A second exception: a `progress` envelope of a job that runs on the work laptop carries that job's own step and decided lines (§4, deliverable 65), each one line of at most 240 characters that passed the secret patterns; a job that reads work mail publishes no line (decision of 7 December 2026)."* Options: (a) as written; (b) the owner's own sentence. Recommendation: **(a)**. The go for slice 3 is asked together with this wording, so that the code and the founding spec change in the same release.
