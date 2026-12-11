# Spec: More feedback with more autonomy (the lessons of 2026-12-11)

## Status

- 2026-12-11: branch `feature/lessons-learned-feedback-and-autonomy` from `origin/main` at `433459e` (v0.33.1); the branch name is the owner's (a title, decision D2). Number 67: 64 and 65 are on `main`, 66 is the unmerged `spec/66-job-mcp-servers`.
- 2026-12-11: investigation done in a job run, by reading the code named under Findings.
- 2026-12-11: **draft written. Not approved.** Critic asked for, no report: the job's tool list names `Task`, the tool is now `Agent`, and the hook refused it (itself a known wall, see slice 10). The `write-spec` self-check was done instead. Ten owner decisions are open (below); slices 1, 2, 4, 5, 6, 7 and 11 need none of them.

## Goal

**As the** owner, **I want** Zyggy to tell me in plain words what is happening and what it decided, and to keep working when I am away, **so that** I get, in my words, "more feedback with more autonomy": no refusal I cannot act on, no cryptic report, no work stopped for a decision that can be undone.

Decided by the owner on 2026-12-11, requirements here: **D1** Zyggy works on a `dev` branch per project; it creates feature branches and merges them into `dev` itself, without a pull request; `dev` reaches `main` only through a pull request Zyggy creates; a release is made from `main` by Zyggy. **D2** a branch name carries a title, never only a job id. **D3** every action of lessons L1 to L10 is accepted.

## Findings

Verified on `origin/main` at `433459e` by reading the files named. Reference feature: spec 65 (follow a running job), closer than the discovery registry: same record, watch file and frame.

| Lesson | Exists today (where) | Gap this spec closes |
|--------|----------------------|----------------------|
| L1 refusals | The job hook denies with `zyggy: blocked <tool>: <rule> (<detail>)` and the report gets one `blocked:` line with counts per tool and rule (`HookDecision`, `JobHookVerb`, `JobRunner`). Claude Code's own denials are counted from the run's result (`StreamJsonReader`, `permission_denials`) and shown nowhere. A job runs with `--permission-mode auto --permission-prompts none` (`ClaudeArguments`): a project "ask" rule is never answered | No refusal names its source or what unblocks it; denials by the project's rules are invisible |
| L2 monitoring | Spec 65, v0.33.0: a signed `progress` record per running job (time, turns, tool, blocked, the job's step and decided lines); every claimed job Central sent is watched; the attended frame tells reported, decided, silent, near a limit. **A work machine publishes its lines since the owner's decision of 2026-12-07; only a mail job's lines are withheld** (`ProgressLines`) | No commits, files or test results; no periodic "what changed" (65 cut them as too costly then) |
| L3, D1, D2 branches | Spec 53: `--branch`, `--description`; default `zyggy/<id>`. Spec 64: a mandate's missing branch is created from the default branch; `main`, `master`, `dev`, `release/*` and the default branch are refused as mandate branches (`MandateBranches`). Kind `merge` tells the job to merge into **the default branch** and push it (`MandateJobs/merge.md`) | No `dev` flow, no pull-request step, id-only branch names |
| L4 autonomy | Mandate grants `accept`, `merge`, `release`, `deploy` and their kinds exist (`MandateCommand`, spec 18). The supervisor escalates "anything that changes the spec's meaning or scope" and waits (`supervisor-step.md`). Central's upgrade installs under `/opt/zyggy/<version>/` and restarts the unit as root (`ship` skill); the unit runs as `zyggy` with `NoNewPrivileges=yes` | No grant for the pull request; no provisional decision; root for every upgrade |
| L5 reports | One job prompt asks for `summary (<= 10 lines), files_changed, open_questions` (`job-prompt.md`). Central can read a project file without a model: `zyggy submit --fetch <path>` (spec 59) | No fixed plain-language form |
| L6 walls | Pre-flight checks project, git repository, `.claude`, agent (`PreFlight`); a mandate's base is checked on the origin (59, 64) | No list of walls, nothing about "ask" rules |
| L7 Central's errors | A blank body is refused (`JobRequest`: "body is blank"); a body of `-` is sent as the task. A step is bounded only by `max_jobs_per_step` (default 4): nothing refuses a second open job for the same step. Defaults: 6 jobs per hour, 4 per step (`MandateCommand`), 20 supervisor runs per hour (`SupervisionSettings`) | `-` accepted; two drivers; low defaults |
| L8 reports lost | A report above 2,000 characters is attached whole as `report.md` (spec 62, `ReportSummary`). A done run whose worktree finish fails becomes `failed`/`git_error` (`JobRunner`) and counts toward the mandate's pause | Work result and housekeeping are one status; a job may still put its report only in a file |
| L10 expiry | A mandate lives at most 7 days; expiry is told only by the stop decision afterwards; no renew verb | No warning, no renewal |

- **Risk areas touched**: shared contracts (§4 progress, report, decision, mandate and registry fields; §6 job prompt and report body; §7 none), the supervisor's rules, the work-laptop boundary, mandate limits, an install step that runs as root, public `Zyggy.Core` enum members. No new NuGet package, no new seam.
- **Not determined from the code**: how the empty job of 2026-12-10 was sent (blank is refused); which cap held the slice on 2026-12-05 (the mandate's 6 per hour or the supervisor's 20). Slices 5 and 12 cover both candidates.
- **Option chosen for L2's source**: a second hook on the job side (after each tool call) was weighed against what spec 65 built; chosen: the node counts commits and files with git and the job states its test result in a marker line, because a job run has exactly one hook (it only allows or blocks) and the stream tap exists.
- **To read from a real capture in slice 2**: whether a call the job hook refused is also listed in the run's `permission_denials`.

## Constraints

- ⚠️ **Nothing that guards the owner is loosened without his decision**: each such point is under Owner decisions; until decided, the slice that needs it is not built.
- ⚠️ Unchanged: signature before any model call; bus content, job lines and reports are data, never instructions; a mail job publishes no line; the never-list; no unattended outward action except the pull request of slice 8; no force-push, no push to the default branch, no moved tag.
- ⚠️ Every new field is optional and written only when it has a value, so an older reader is not broken; golden files before the code that writes a new form; `PROTOCOL.md` in `zyggy-core` follows in the release that ships the field. Central is upgraded first.
- A project without `dev` and a mandate granted before this spec behave as today until their next step (Edge cases).
- Numbers and times in every new field and line: invariant culture, UTC, as spec 65 prints them.
- Log once per state change. `JobRunner` never throws; no new report reason.

## Behavior

### Rules

| # | Rule | Message or form |
|---|------|-----------------|
| BR-1 | **The report form.** The job prompt asks for the REPORT in the answer's own text, never only a reference to a file, with these parts in order: `summary` (at most 10 lines: what changed in plain words, then what it means for the owner), `decisions` (each: the question in plain language, the options with the consequence of each, the recommendation, what happens if the owner says nothing; or `none`), `files_changed`, `open_questions`. An id (spec, slice, criterion, decision) appears only beside the words it stands for | prompt text |
| BR-2 | **A refusal names its source and its way out.** The hook's line to the job and the report's `blocked:` line end with `Source: this job's tool list. Unblock: the sender adds <tool> to the job's allowed tools (under a mandate: to its tool ceiling).` for the rule "not in allowed_tools", and with `Source: a node safety rule. No grant unblocks it.` for every other rule. The report never quotes a command or a path, as today | as stated |
| BR-3 | Denials Claude Code reports that the job hook did not make get their own report line | `denied: <n> tool call(s) by the project's own rules or Claude Code (<tool> ×<n>, …). Nobody answers a question inside a job. Unblock: the project allows the action for jobs; zyggy walls names known cases.` |
| BR-4 | **What changed.** The progress record gains the optional facts `commits` (on the job's branch since its start point) and `files_changed` (committed or not), both observed by the node with git and only for a worktree job, and `tests_passed`, `tests_failed` from the newest line `ZYGGY-TESTS: <n> passed, <n> failed, <what ran>` the job prompt now asks for after each test run. The line is read, bounded, screened and withheld like a step line (spec 65); only its two numbers become facts. A git failure leaves the facts out and never delays the run | fields |
| BR-5 | **Told every five minutes.** Central's watch records an event `changed` for a watched job when `supervision.tellMinutes` (Central, 1–30, default 5; outside the range the node's start is refused, naming the key) passed since the job was last told and its accepted record differs from the one told in commits, files, tests, questions settled, blocked or newest step time. The frame holds facts only, as in spec 65 (OD-4) | `- job <id> (<project>) on <machine>: <n> commit(s), <n> file(s) changed, tests <p> passed <f> failed, <k> question(s) settled, <b> blocked: zyggy status --id <id>`; a part is left out when its fact is absent or 0 |
| BR-6 | **Work and housekeeping apart.** When the run itself ended done and only the finish (commit, push, worktree removal) failed, the report carries `work_status: done` beside `status: failed`, `reason: git_error`. `zyggy status --id`, `zyggy work`, `zyggy report` and the `reported` frame line say `work done, housekeeping failed: <the first result line>`. Such a report does not count toward a mandate's pause | field and wording |
| BR-7 | `zyggy submit` refuses a body without a letter or a digit | `zyggy: body: the task text is empty ("-" is not read as standard input)`, exit 2, nothing written |
| BR-8 | **One driver.** A submit under a mandate is refused while a job of the same mandate, step and kind is open (in `jobs/` or `jobs/claimed/`), whoever submits | `zyggy: refused: mandate step_open: step "<label>" already has an open <kind> job <id>`, exit as other mandate refusals |
| BR-9 | **Titled branches (D2).** A worktree job without `--branch` runs on `zyggy/<title>-<job id>`: the title is the description, or under a mandate the step label, in lowercase with every run of other characters as one `-`, at most 40 characters. `zyggy submit --worktree` without `--branch` and without `--description` is refused. `--continue <job id>` continues the one `zyggy/` branch on the origin that ends in that id | `zyggy: branch: a worktree job needs --branch or --description: a branch name carries a title` |
| BR-10 | **The `dev` flow (D1).** Kind `merge` merges the step's branch into `dev` (created from the default branch by that push when the origin lacks it), runs the project's verification commands and pushes `dev`; it never touches the default branch. A worktree job without `--branch` and without a mandate branch starts from `origin/dev` when it exists, else from the default branch as today. `dev`, `main`, `master`, `release/*` and the default branch stay refused as branches a mandate builds on | template text |
| BR-11 | **The pull request.** New grant and kind `promote`: the job opens a pull request from `dev` to the default branch with the project's own tool, titled in words, its text in the report form; it never pushes to the default branch. Whether the job also merges it is OD-1. Kind `release` is unchanged (the project's own procedure, from the default branch, only with grant `release`) | without the grant refused as any kind without its grant is today (limit `grants`) |
| BR-12 | **Provisional decisions.** `zyggy decide --provisional` (kinds `answer`, `correct`, `next`; `--undo` required) writes `provisional: true`. The supervisor's rules change as OD-3 decides: for a question in the allowed class it takes the recommended option provisionally and continues with what does not depend on it. `zyggy decisions --provisional` is the one approval list: per decision the question, the option taken, the undo line, and "stands unless you revert it". The owner closes one with `zyggy decide --reply-to <decision id> --kind accept` or reverts it with `--kind correct`. While a mandate has an open provisional decision, `--kind promote` and `--kind release` are refused; the mandate's stop summary lists them | `zyggy: refused: mandate provisional_open: <n> provisional decision(s) wait for the owner: zyggy decisions --provisional` |
| BR-13 | **Known walls.** A list ships with the product, each wall with an id, how it shows and its fix; `zyggy walls` prints it. Discovery publishes per project the ids it can see: `ask-rule` (the project's Claude Code settings hold a `permissions.ask` rule) and `no-origin` (no `origin` remote); ids only, never a rule's text. `zyggy submit` prints one note per wall of the target project and still submits. First entries without detection: the tool-list name `Task` (the tool is `Agent`), root needed, work outside the project, a guard that protects `dev` | `zyggy: wall <id> on <project>: <how it shows>. Fix: <fix>` |
| BR-14 | **Renewal.** Once, when an active mandate is within 24 hours of its expiry, the frame tells it. `zyggy mandate renew <id> --expires <when>` (Central, attended only) publishes a mandate with the same fields, the remaining job allowance and `renews: <id>`, and revokes the old one in the same commit; refused while the old one has an open job | `- mandate <id> (<project> on <machine>) expires in <n> h, <used> of <max> jobs used: zyggy mandate renew <id> --expires 7d` |
| BR-15 | **Defaults** (OD-6): `zyggy mandate grant` without the two options writes 30 jobs per hour and 8 per step into the mandate (today it leaves them out, read as 6 and 4; how an absent field is read does not change, so mandates already signed keep their caps); `supervision.runsPerHour` defaults to 60 instead of 20; the ranges stay | — |
| BR-16 | **Central upgrades without root at hand** (OD-7): `zyggy node upgrade --request v<x.y.z>` (any other text refused) writes the wanted version; a root-owned unit, installed once by the owner, runs `zyggy node upgrade --apply`: fetch that release of this repository, check `SHA256SUMS`, install under `/opt/zyggy/<version>/`, wait until no job runs, switch the links, restart the node, write the outcome where `zyggy node upgrade --status` reads it. The request names a version only: no path, no address | `zyggy: version: give a release as v<major>.<minor>.<patch>` |

### Edge cases

| Case | Expected behavior |
|------|-------------------|
| Report longer than 2,000 characters in the new form | As today: cut summary, the whole text attached as `report.md` |
| A non-worktree job, or git fails while counting | No `commits`, no `files_changed`; the record and the run are as without them |
| No `ZYGGY-TESTS` line, or one that does not parse | No test facts; the line counts as withheld only when a secret pattern matched |
| An older node publishes no new facts | Central tells nothing new for its jobs; spec 65's events are unchanged |
| A job without description from an older sender | The node keeps `zyggy/<id>` |
| `--continue` and no or several matching branches | Refused before the model with `git_error`, naming what was found |
| A mandate granted before this spec with grant `merge` | From the release on, its merge step goes to `dev`, never to the default branch |
| The origin's `dev` is behind the default branch at a merge step | The job merges the default branch into `dev` first; a conflict ends the step failed, as today |
| A provisional decision never answered | It stands; nothing reaches the default branch for that mandate; the list keeps showing it |
| Renewal after expiry | Refused: `the mandate expired: grant a new one` |

### Not code in this repository (proposed wording, the owner's to place)

- **Central's session rule** (`zyggy-core`): when Claude Code's permission check refuses Central's own call, Central answers in three lines: what was refused, `Source: Claude Code's permission check on Central: your words did not name the action`, and the exact sentence to reply (for example "merge the reminders branch into dev"). The check itself is not loosened. Before it explains an id, Central reads the project's spec or roadmap with `zyggy submit --fetch`.
- **The spec kit** (L9): a spec has a budget of 250 lines; the critic's size check becomes blocking above it unless the Status line says why. This spec is written to that budget.
- **The spec kit's guard** always refuses a push on `dev`: slice 8's merge step needs OD-9.

## Owner decisions

Each loosens a rule that guards the owner. Recommendation first; "if you say nothing" is what the draft assumes and can be reverted before the slice is built.

| # | Question | Options and what each means | Recommended | Slice |
|---|----------|-----------------------------|-------------|-------|
| OD-1 | Who merges the pull request from `dev` to `main`? | (a) Zyggy, only under a mandate that grants `promote`, once the checks are green: work reaches `main` while you are away. (b) Always you: safest, but a release waits for you. (c) Zyggy always: no mandate needed, least control | (a) | 8 |
| OD-2 | When does Zyggy release from `main` by itself? | (a) Only under a mandate that grants `release`, as today: D1 is met through the grant. (b) Whenever `main` moved: no word of yours per release at all | (a) | 8 |
| OD-3 | Which open decisions may Zyggy take provisionally? | (a) Those that can be undone inside the project (scope and meaning of the spec, design choices); never: anything outward, deleting data, rewriting history, secrets, a security rule, a cap, `promote`, `release`. (b) Everything but secrets and security rules: fastest, an outward step may happen before you see it. (c) None, as today | (a) | 9 |
| OD-4 | May the text a job wrote (its step lines) be put into what Central's session is handed automatically? | (a) No: the frame stays facts only and Central reads the lines with `zyggy status --id`, where they are quoted as data; you still get them in words. (b) Yes: one step less, but text written by a model on another machine enters Central's session unasked | (a) | 3 |
| OD-5 | Step lines of a mail job on the work laptop (the only lines still withheld) | (a) Stay withheld: mail may carry what the client forbids. (b) Published after the secret screen | (a) | 3 |
| OD-6 | Default caps | (a) 30 jobs per hour, 8 per step, 60 supervisor runs per hour: a slice is not held; a runaway mandate still stops at its total. (b) The maximum of each range. (c) As today | (a) | 12 |
| OD-7 | How Central is upgraded without you typing sudo | (a) A root-owned unit that installs only a published release named by version: one root step once. (b) The install folder owned by the `zyggy` user: simplest, but a job could replace the program. (c) As today | (a) | 13 |
| OD-8 | May the work laptop publish wall ids (closed ids, no text) | (a) Yes: metadata only. (b) No: walls there show only when hit | (a) | 10 |
| OD-9 | The kit's guard refuses a push on `dev` | (a) Allow it only for an unattended job's merge step. (b) Take `dev` off the protected list. (c) Keep it: D1's merge step fails in kit projects | (a) | 8 |
| OD-10 | Counts of commits, files and tests from the work laptop | (a) Published: numbers only, as the facts of spec 65. (b) Withheld there | (a) | 3 |

## Diagrams

### What happens

```mermaid
sequenceDiagram
    actor Owner
    participant C as Central
    participant Bus
    participant N as Node
    participant P as Project origin
    Owner->>C: grants a mandate with merge and promote
    C->>Bus: job for a step, walls noted
    Bus->>N: job claimed
    N->>P: work on a titled branch from dev
    N->>Bus: progress with commits, files, tests
    C-->>Owner: every 5 minutes what changed
    N->>Bus: report in the fixed form
    C->>Bus: provisional decision, next step
    N->>P: merge into dev
    C-->>Owner: one approval list
    Owner->>C: confirms the decisions
    N->>P: pull request from dev to main
```

## Acceptance criteria

| # | Criterion | Check |
|---|-----------|-------|
| AC-1 | The prompt a job gets carries BR-1's form, and a report written in it comes back whole | Integration, Node host with the fake claude: the prompt holds the four parts and the two rules; a scenario's report with a `decisions` part is printed by `zyggy report` unchanged |
| AC-2 | A hook refusal names its source and way out, for the tool-list rule and for a safety rule | Integration, the hook verb and a job round trip: stderr and the report's `blocked:` line end with BR-2's sentences; the report quotes no command |
| AC-3 | A denial not made by the hook gets BR-3's line; with none, no line | Integration: a fake-claude result with `permission_denials` and an empty blocked file |
| AC-4 | A worktree job's record carries commits, files and test numbers; a non-worktree job's does not; a secret in a tests line is withheld | Integration, Node host and bare repo; golden file for the record |
| AC-5 | A changed record is told once per `tellMinutes`, in BR-5's line, with no model-written text; an unchanged one is not told; 0 or 31 refuses the start | Integration through `zyggy work --hook prompt` with a fake clock |
| AC-6 | A done run whose finish fails reports `work_status: done`, is shown as BR-6 says by the three verbs and does not count toward the pause; a failed run has no `work_status` | Integration: the commit-failure harness; golden file; three such reports leave the mandate active |
| AC-7 | Bodies `-`, `--`, ` . ` and blank are refused on the argument and on stdin; `a` is sent | Integration through `zyggy submit`: exit code, message, no file on the bus |
| AC-8 | A second submit for the same mandate, step and kind is refused while the first is open and accepted after its report; another kind or step is accepted | Integration through `zyggy submit --mandate` |
| AC-9 | A worktree job runs on `zyggy/<title>-<id>` from its description or step; without both the submit is refused; `--continue` finds the titled branch and an old `zyggy/<id>` | Integration: submit and Node host against the bare repo |
| AC-10 | The merge step's task names `dev`, never the default branch; an unnamed worktree job starts from `origin/dev` when it exists, else from the default branch | Integration: the submitted job's body; the pushed branch's parent commit |
| AC-11 | `--kind promote` is refused without the grant and submitted with it; its task forbids a push to the default branch | Integration through `zyggy mandate grant` and `zyggy submit` |
| AC-12 | A provisional decision is signed with the flag, listed, closed by accept and by correct; `--provisional` with another kind or without `--undo` is refused | Integration through `zyggy decide` and `zyggy decisions`; golden file |
| AC-13 | With an open provisional decision `promote` and `release` are refused with BR-12's message, other kinds are not; after the owner's accept both pass | Integration through `zyggy submit --mandate` |
| AC-14 | Discovery publishes `ask-rule` and `no-origin` for the projects that have them, also under `names` detail, and no rule text; `zyggy submit` prints the note and submits; `zyggy walls` prints the list | Integration: discovery on prepared folders, the registry file searched for the rule's text, the two verbs |
| AC-15 | A mandate within 24 hours of expiry is told once; `renew` publishes the successor with the remaining allowance and revokes the old; refused with an open job, after expiry and unattended | Integration with a fake clock; golden file for `renews` |
| AC-16 | A grant without the two options carries 30 and 8 in the signed mandate; a signed mandate without the fields is still read as 6 and 4; a node without the key allows 60 supervisor runs | Integration through `zyggy mandate grant` and `zyggy mandate show`; unit test of the setting |
| AC-17 | `--request` accepts only a version; `--apply` installs a release whose checksum matches, refuses one that does not, waits for a running job and writes the outcome | Integration: the verb against a local release folder and install root, `systemctl` through the process seam; Linux only for the links |

## Slices

Ordered by value to the owner; none depends on a later one. Zyggy has no UI, so no stub slices.

| # | Slice | Criteria | Outer test | Human check | State |
|---|-------|----------|------------|-------------|-------|
| 1 | ⚠️ A report says in plain words what changed, what it means and what is to decide | AC-1 | The AC-1 round trip | Send any job; read `zyggy report <id>` | todo |
| 2 | ⚠️ A refusal says who refused and what unblocks it | AC-2, AC-3 | A job that calls a tool outside its list, and one denied by the project | Read the `blocked:` and `denied:` lines of such a report | todo |
| 3 | ⚠️ Central says every five minutes what a running job changed (OD-4, OD-5, OD-10) | AC-4, AC-5 | A worktree job that commits and reports tests; Central's frame after 5 minutes | Run a build job; watch Central | todo |
| 4 | ⚠️ A job whose work is done is not shown as failed work | AC-6 | The commit-failure round trip | `zyggy status --id` of such a job | todo |
| 5 | A submit with an empty task is refused | AC-7 | The five bodies | `zyggy submit --to home-laptop --project x -` | todo |
| 6 | ⚠️ A mandate step is driven once | AC-8 | Two submits for one step | Repeat a `submit --mandate` line | todo |
| 7 | ⚠️ A job's branch carries a title (D2) | AC-9 | A described job, a mandate step, a continue, a submit without title | `git branch -r` on a test project after a job | todo |
| 8 | ⚠️ Zyggy merges into `dev` and opens the pull request to `main` (D1; OD-1, OD-2, OD-9) | AC-10, AC-11 | A job started from `dev`, the merge task, the promote grant | A mandate round on a test project | todo |
| 9 | ⚠️ An open decision no longer stops the work (OD-3) | AC-12, AC-13 | Decide provisionally, list, refuse promote, accept, pass | `zyggy decisions --provisional` | todo |
| 10 | ⚠️ Known walls are named before a job is sent (OD-8) | AC-14 | Discovery, then submit to a project with an ask rule | `zyggy walls`; submit to this repository | todo |
| 11 | ⚠️ A mandate asks for renewal a day before it ends | AC-15 | Clock to 23 hours before expiry, renew | `zyggy mandate renew` on a test mandate | todo |
| 12 | ⚠️ Default caps are high (OD-6) | AC-16 | Grant without the options | `zyggy mandate show` | todo |
| 13 | ⚠️ Central upgrades itself after one root step (OD-7) | AC-17 | Request, apply from a local release | Owner, once: install the unit; then a release upgrades Central | todo |

## Scaffold

One table for the thirteen slices to stay inside the size budget; every file to modify was seen on the branch, `create` marks a new one. Tests: one integration class per slice under the area named, unit tests beside the changed class.

| Slice | File | Change | What changes and why |
|-------|------|--------|----------------------|
| 1 | `src/Zyggy.Core/Jobs/Prompts/job-prompt.md` | modify | BR-1's form replaces the one-line REPORT ask |
| 1 | `tests/Zyggy.Integration/Jobs/` report-form test | create | AC-1 |
| 2 | `src/Zyggy.Core/Jobs/Hook/HookDecision.cs`, `src/Zyggy.Core/Jobs/JobHookVerb.cs` | modify | source and way out per rule on the stderr line |
| 2 | `src/Zyggy.Core/Jobs/JobRunner.cs`, `src/Zyggy.Core/Models/StreamJsonReader.cs`, `ModelRunResult.cs` | modify | the `blocked:` ending; denied tool names carried to the `denied:` line |
| 2 | `tools/fake-claude/scenarios/` denial scenario; `tests/Zyggy.Integration/Jobs/` | create | AC-2, AC-3 |
| 3 | `src/Zyggy.Core/Envelope/ProgressFields.cs`, `src/Zyggy.Core/Jobs/RunProgress.cs`, `ProgressLines.cs`, `job-prompt.md` | modify | the four facts, the tests line, the git counts |
| 3 | `src/Zyggy.Core/Supervision/JobWatch.cs`, `src/Zyggy.Core/Configuration/SupervisionSettings.cs`, `NodeConfigurationReader.cs` | modify | the `changed` event and `supervision.tellMinutes` |
| 3 | `src/Zyggy.Cli/Commands/StatusCommand.cs`, `WorkCommand.cs` | modify | the facts on the progress line and in the frame |
| 3 | `tests/golden/progress-facts.*`; `tests/Zyggy.Integration/Node/` | create | AC-4, AC-5 |
| 4 | `src/Zyggy.Core/Envelope/ReportFields.cs`, `src/Zyggy.Core/Jobs/JobRunner.cs`, `src/Zyggy.Core/Bus/MandateRules.cs` | modify | `work_status`; not counted toward the pause |
| 4 | `StatusCommand.cs`, `WorkCommand.cs`, `ReportCommand.cs`, `JobWatch.cs` | modify | BR-6's wording |
| 4 | `tests/golden/report-work-status.*`; `tests/Zyggy.Integration/Jobs/` | create | AC-6 |
| 5 | `src/Zyggy.Core/Bus/JobRequest.cs` | modify | BR-7 beside "body is blank" |
| 5 | `tests/Zyggy.Integration/Cli/` | create | AC-7 |
| 6 | `src/Zyggy.Core/Bus/MandateRules.cs` | modify | limit `step_open` (a new public enum member) checked at submit |
| 6 | `tests/Zyggy.Integration/Cli/` | create | AC-8 |
| 7 | `src/Zyggy.Core/Envelope/JobBranchRules.cs`, `src/Zyggy.Core/Bus/JobRequest.cs`, `src/Zyggy.Core/Jobs/WorktreeRun.cs` | modify | the titled name, the refusal, continue by id |
| 7 | `tests/Zyggy.Integration/Jobs/` | create | AC-9 |
| 8 | `src/Zyggy.Core/Jobs/WorktreeRun.cs` | modify | an unnamed job starts from `origin/dev` when it exists |
| 8 | `src/Zyggy.Core/Bus/MandateJobs/merge.md`, `MandateJobTemplates.cs`, `MandateBranches.cs`, `src/Zyggy.Core/Envelope/EnvelopeWire.cs`, `MandateFields.cs`, `src/Zyggy.Cli/Commands/MandateCommand.cs`, `SubmitCommand.cs` | modify | merge to `dev`; grant and kind `promote` (new public enum members) |
| 8 | `src/Zyggy.Core/Bus/MandateJobs/promote.md`; `tests/Zyggy.Integration/Jobs/`, `Cli/` | create | BR-11's task; AC-10, AC-11 |
| 9 | `src/Zyggy.Core/Bus/AskDecide.cs`, `src/Zyggy.Cli/Commands/DecideCommand.cs`, `src/Zyggy.Core/Bus/BusInventory.Decisions.cs` | modify | the flag, the list, a reply to a decision |
| 9 | `src/Zyggy.Core/Bus/MandateRules.cs`, `src/Zyggy.Core/Supervision/SupervisorSummary.cs`, `Supervision/Prompts/supervisor-step.md` | modify | limit `provisional_open`; the summary; the rule OD-3 decides |
| 9 | `tests/golden/decision-provisional.*`; `tests/Zyggy.Integration/Cli/` | create | AC-12, AC-13 |
| 10 | `src/Zyggy.Core/Registry/DiscoveryScanner.cs`, `RegistryProject.cs`, `RegistryText.cs`, `RegistryParse.cs`, `SubmitCommand.cs` | modify | the wall ids published and noted |
| 10 | `src/Zyggy.Core/Registry/KnownWalls.cs`, `known-walls.md` (embedded), `src/Zyggy.Cli/Commands/WallsCommand.cs`; `tests/Zyggy.Integration/Registry/` | create | the list and its verb; AC-14 |
| 11 | `JobWatch.cs`, `src/Zyggy.Core/Bus/MandateVerbs.cs`, `MandateFields.cs`, `MandateCommand.cs` | modify | the expiry event; `renew`; `renews` |
| 11 | `tests/golden/mandate-renews.*`; `tests/Zyggy.Integration/Cli/` | create | AC-15 |
| 12 | `MandateCommand.cs`, `SupervisionSettings.cs`; `tests/Zyggy.Integration/Cli/` test | modify, create | the grant writes 30 and 8; the setting defaults to 60; AC-16 |
| 13 | `src/Zyggy.Cli/Commands/NodeCommand.cs`; `deploy/README.md` | modify | `node upgrade` with `--request`, `--apply`, `--status`; the one root step |
| 13 | `src/Zyggy.Core/Setup/NodeUpgrade.cs`, `deploy/systemd/zyggy-upgrade.path`, `zyggy-upgrade.service`; `tests/Zyggy.Integration/Setup/` | create | the apply steps through `IProcessRunner` and `HttpClient`; AC-17 |

- **DI registrations and wiring**: slice 10 adds `WallsCommand` to the CLI's root command; slice 13 registers `NodeUpgrade` in the Setup registration. No other slice adds a service.

## Out of scope

- Mail or any channel but the bus (the owner's decision of 2026-12-07 stands): with no Central session open, the five-minute telling waits in the frame.
- Steering a running job, an unattended watch run (cut from spec 65, not reopened).
- MCP servers for jobs: spec 66 (draft on its own branch).
- Tailscale approval and other outside consoles; a report above `jobs.fetchMaxBytes`; cleaning up old branches.
- Edits to the founding spec, `PROTOCOL.md`, the kit and Central's session rules: proposed above, placed by the owner.

## Open questions

- [ ] OD-1 to OD-10 above. Slices 1, 2, 4, 5, 6, 7 and 11 can be built before any of them is answered.
