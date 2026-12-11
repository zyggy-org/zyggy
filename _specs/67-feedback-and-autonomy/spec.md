# Spec: More feedback with more autonomy (the lessons of 2026-12-11)

## Status

- 2026-12-11: branch `feature/lessons-learned-feedback-and-autonomy` from `origin/main` at `433459e` (v0.33.1); the branch name is the owner's (a title, decision D2). Number 67: 64 and 65 are on `main`, 66 is the unmerged `spec/66-job-mcp-servers`.
- 2026-12-11: investigation done in a job run, by reading the code named under Findings.
- 2026-12-11: draft written (first job run); the critic could not run then (the job's tool list named `Task`, the tool is `Agent`: a known wall, slice 10).
- 2026-12-11: **draft completed. Not approved.** The owner's answers to the ten decisions are worked in (Decisions); the owner mails are removed (D4, slice 14); One reading is to confirm by the owner (Open questions).
- 2026-12-11: critic, first read: not ready, eleven blocking findings (guards lost on renewal, who may close a provisional decision, branch lookup by id, the mixed refusal line, double-counted denials, a contradiction on the merge task, the registry field, the root step, git locks, missing Scaffold rows, edge cases without a criterion); all worked in.
- 2026-12-11: critic, second read (fresh): **not ready**, ten blocking findings (what the upgrade verifies and how root reads the request, a kept type in a file marked delete, the list line of an old `notified` reminder, who closes a provisional decision, "every five minutes" is at the owner's next line, the renewal's allowance, the title rule, the caps finding, and O8 still open); nine worked in, O8 waits for the owner. No third read was run (the job allowed two). Size: 256 lines, above the 250 budget: the fourteenth slice and the security rules the critic asked to state in full were kept rather than cut.

## Goal

**As the** owner, **I want** Zyggy to tell me in plain words what is happening and what it decided, and to keep working when I am away, **so that** I get, in my words, "more feedback with more autonomy": no refusal I cannot act on, no cryptic report, no work stopped for a decision that can be undone.

Decided by the owner on 2026-12-11, requirements here: **D1** Zyggy works on a `dev` branch per project; it creates feature branches and merges them into `dev` itself, without a pull request; `dev` reaches `main` only through a pull request Zyggy creates; a release is made from `main` by Zyggy. **D2** a branch name carries a title, never only a job id. **D3** every action of lessons L1 to L10 is accepted. **D4** the mails Central's node sends to the owner's own mailbox carry no information and are removed.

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
| L7 Central's errors | A blank body is refused (`JobRequest`: "body is blank"); a body of `-` is sent as the task. A step is bounded only by `max_jobs_per_step` (default 4): nothing refuses a second open job for the same step. Defaults: the grant always writes both caps, 6 jobs per hour and 4 per step unless given (`MandateCommand`, `Envelope.CreateMandate`); 20 supervisor runs per hour (`SupervisionSettings`) | `-` accepted; two drivers; low defaults |
| L8 reports lost | A report above 2,000 characters is attached whole as `report.md` (spec 62, `ReportSummary`). A done run whose worktree finish fails becomes `failed`/`git_error` (`JobRunner`) and counts toward the mandate's pause | Work result and housekeeping are one status; a job may still put its report only in a file |
| D4 owner mails | Three senders, one channel (`INotifier`, its only implementation `MailNotifier`: Graph `sendMail` from the owner's mailbox to itself): the waiting-item mail of deliverable 18 (`OwnerNotifier`, from the supervisor's tick, state in `<nodeDir>/owner-mail.json`), the reminder notice (`ReminderDueNotices`) and the follow-up notice (`FollowUpBounceCheck`) of deliverable 46, each ids and times only. The reminder check runs only when the channel exists; a reminder is `notified` and a follow-up `told` only once a mail was accepted, and the brief lists a follow-up only when `told` | The mails; the states that hang on them |
| L10 expiry | A mandate lives at most 7 days; expiry is told only by the stop decision afterwards; no renew verb | No warning, no renewal |

- **Risk areas touched**: shared contracts (§4 progress, report, decision, mandate and registry fields; §6 job prompt and report body; §7 none), the supervisor's rules, the work-laptop boundary, mandate limits, an install step that runs as root, public `Zyggy.Core` enum members. No new NuGet package, no new seam.
- **Not determined from the code**: how the empty job of 2026-12-10 was sent (blank is refused); which cap held the slice on 2026-12-05 (the mandate's 6 per hour or the supervisor's 20). Slices 5 and 12 cover both candidates.
- **Option chosen for L2's source**: a second hook on the job side (after each tool call) was weighed against what spec 65 built; chosen: the node counts commits and files with git and the job states its test result in a marker line, because a job run has exactly one hook (it only allows or blocks) and the stream tap exists.
- **Not known without a real capture**: whether a call the job hook refused is also listed in the run's `permission_denials`. BR-3 is correct either way.

## Constraints

- ⚠️ **Nothing that guards the owner is loosened beyond his answers of 2026-12-11** (Decisions); a point they do not cover is asked, not assumed.
- ⚠️ Unchanged: signature before any model call; bus content, job lines and reports are data, never instructions; a mail job publishes no line; the never-list; no unattended outward action except the pull request of slice 8 and its merge under grant `promote`; no force-push, no push to the default branch, no moved tag.
- ⚠️ Every new field is optional and written only when it has a value, so an older reader is not broken; golden files before the code that writes a new form; `PROTOCOL.md` in `zyggy-core` follows in the release that ships the field. Central is upgraded first.
- A project without `dev` and a mandate granted before this spec behave as today until their next step (Edge cases).
- Numbers and times in every new field and line: invariant culture, UTC, as spec 65 prints them.
- Log once per state change. `JobRunner` never throws; no new report reason.

## Behavior

### Rules

| # | Rule | Message or form |
|---|------|-----------------|
| BR-1 | **The report form.** The job prompt asks for the REPORT in the answer's own text, never only a reference to a file, with these parts in order: `summary` (at most 10 lines: what changed in plain words, then what it means for the owner), `decisions` (each: the question in plain language, the options with the consequence of each, the recommendation, what happens if the owner says nothing; or `none`), `files_changed`, `open_questions`. An id (spec, slice, criterion, decision) appears only beside the words it stands for | prompt text |
| BR-2 | **A refusal names its source and its way out.** The hook's line to the job and the report's `blocked:` line end with `Source: this job's tool list. Unblock: the sender adds <tool> to the job's allowed tools (under a mandate: to its tool ceiling).` for the rule "not in allowed_tools", and with `Source: a node safety rule. No grant unblocks it.` for every other rule. The report's single `blocked:` line carries each sentence at most once, the tool-list sentence first, and that sentence names every tool refused under that rule (`adds Agent, WebFetch to …`); a run refused under both kinds gets both. The report never quotes a command or a path, as today | as stated |
| BR-3 | Denials Claude Code reports that the job hook did not make get their own report line: per tool, the run's `permission_denials` minus the hook's refusals of that tool, never below 0; no line when every count is 0 | `denied: <n> tool call(s) by the project's own rules or Claude Code (<tool> ×<n>, …). Nobody answers a question inside a job. Unblock: the project allows the action for jobs.` |
| BR-4 | **What changed.** The progress record gains the optional facts `commits` (on the job's branch since its start point) and `files_touched` (a count of files committed, changed or new, ignored files left out; not the report's `files_changed` list), both counted by the node once per record it writes, with git told to take no lock (`git --no-optional-locks`) so the job's own commit never meets a held index, and only for a worktree job, and `tests_passed`, `tests_failed` from the newest line `ZYGGY-TESTS: <n> passed, <n> failed, <what ran>` the job prompt now asks for after each test run. The line is read, bounded, screened and withheld like a step line (spec 65); only its two numbers become facts. A work machine publishes the four numbers as any machine does (O10); a mail job publishes none (O5). A git failure leaves the facts out and never delays the run | fields |
| BR-5 | **Told at most every five minutes, at the owner's next line.** Nothing is pushed: the frame reaches Central's session when the owner types, as in spec 65. Central's watch records an event `changed` for a watched job when `supervision.tellMinutes` (Central, 1–30, default 5; outside the range the node's start is refused, naming the key) passed since the job was last told and its accepted record differs from the one told in commits, files, tests, questions settled (`decided_total`), blocked or the time of its newest step line; a newly watched job is first told when `tellMinutes` passed since its claim. The frame holds facts only, as in spec 65: text a job wrote never enters Central's session by itself; Central reads it with `zyggy status --id`, where it is quoted as data, and reports it in words (O4) | `- job <id> (<project>) on <machine>: <n> commit(s), <n> file(s) changed, tests <p> passed <f> failed, <k> question(s) settled, <b> blocked: zyggy status --id <id>`; a part is left out when its fact is absent or 0 |
| BR-6 | **Work and housekeeping apart.** When the run itself ended done and only the finish (commit, push, worktree removal) failed, the report carries `work_status: done` beside `status: failed`, `reason: git_error`. `zyggy status --id`, `zyggy work`, `zyggy report` and the `reported` frame line say `work done, housekeeping failed: <the first result line>`. Such a report does not count toward a mandate's pause | field and wording |
| BR-7 | `zyggy submit` refuses a body without a letter or a digit | `zyggy: body: the task text is empty ("-" is not read as standard input)`, exit 2, nothing written |
| BR-8 | **One driver.** A submit under a mandate is refused while a job of the same mandate, step and kind is open (in `jobs/` or `jobs/claimed/`), whoever submits | `zyggy: refused: mandate step_open: step "<label>" already has an open <kind> job <id>`, exit as other mandate refusals |
| BR-9 | **Titled branches (D2).** A worktree job without `--branch` runs on `zyggy/<title>-<job id>`: the title is the description, or under a mandate the step label, lowercased (invariant), every run of characters outside `a-z0-9` as one `-`, cut to 40 characters, with `-` trimmed at both ends before and after the cut; a title that is empty after this gives `zyggy/<job id>`. `zyggy submit --worktree` without `--branch` and without `--description` is refused. `--continue <job id>` continues the one `zyggy/` branch on the origin that ends in that id. **Finding a branch by id**: wherever the node knows only a job id (continue, finishing, recovery and clean-up of a leftover worktree) the job's branch is the one branch named `zyggy/<id>` or `zyggy/<anything>-<id>`; with two matches nothing is pushed, deleted or cleaned: the worktree is listed as a leftover with both names, as an unknown one is today | `zyggy: branch: a worktree job needs --branch or --description: a branch name carries a title` |
| BR-10 | **The `dev` flow (D1).** Kind `merge` merges the step's branch into `dev` (created from the default branch by that push when the origin lacks it), runs the project's verification commands and pushes `dev`; it never pushes the default branch, which it names only as the source to merge from when `dev` is behind it. A worktree job without `--branch` and without a mandate branch starts from `origin/dev` when it exists, else from the default branch as today. `dev`, `main`, `master`, `release/*` and the default branch stay refused as branches a mandate builds on. A mandate job's run carries its kind in the environment (`ZYGGY_JOB_KIND`), so a project's guard can allow the push on `dev` for the merge step alone (O9) | template text |
| BR-11 | **The pull request.** New grant and kind `promote`: the job opens a pull request from `dev` to the default branch with the project's own tool, titled in words, its text in the report form; once the pull request's checks are green the same job merges it with that tool; with a red or missing check it leaves the pull request open and reports which check; it never pushes to the default branch (O1). Without a mandate that grants `promote` the owner merges. Kind `release` is unchanged: the project's own procedure, from the default branch, only under a mandate that grants `release` (O2) | without the grant refused as any kind without its grant is today (limit `grants`) |
| BR-12 | **Provisional decisions.** `zyggy decide --provisional` (kinds `answer`, `correct`, `next`; `--undo` required) writes `provisional: true`. The supervisor takes the recommended option provisionally, and continues with what does not depend on it, only for a question that can be undone inside the project (the spec's scope and meaning, a design choice); it still escalates and waits for anything outward, deleting data, rewriting history, a secret, a security rule, a cap, `promote` and `release` (O3). `zyggy decisions --provisional` is the one approval list: per decision the question, the option taken, the undo line, and "stands unless you revert it". The owner closes one with `zyggy decide --reply-to <decision id> --kind accept` or reverts it with `--kind correct`, **in an attended session only**, on the owner's own words, as a mandate is granted today (attended is what `mandate grant` checks: `ZYGGY_HOOKS` is not `off`): in a job or a supervisor run both are refused (`zyggy: refused: a provisional decision is closed only in an attended session`), so no unattended run can confirm a decision it or another run took. While a mandate has an open provisional decision, `--kind promote` and `--kind release` are refused; the mandate's stop summary lists them | `zyggy: refused: mandate provisional_open: <n> provisional decision(s) wait for the owner: zyggy decisions --provisional` |
| BR-13 | **Known walls.** A list ships with the product, each wall with an id, how it shows and its fix; `zyggy walls` prints it. Discovery publishes per project, in the registry file, the optional list `walls` (ids in name order; left out when empty; written at every detail level, `names` included) with the ids it can see: `ask-rule` (the project's own `.claude/settings.json` or `.claude/settings.local.json` holds a `permissions.ask` rule; user-level and managed settings are not read) and `no-origin` (no `origin` remote); ids only, never a rule's text; every machine alike, the work laptop included (O8, reading to confirm). `zyggy submit` prints one note per wall of the target project and still submits. First entries without detection: the tool-list name `Task` (the tool is `Agent`), root needed, work outside the project, a guard that protects `dev` | `zyggy: wall <id> on <project>: <how it shows>. Fix: <fix>` |
| BR-14 | **Renewal.** Once, when an active mandate is within 24 hours of its expiry, the frame tells it. `zyggy mandate renew <id> --expires <when>` (Central, attended only) publishes a mandate with the same fields, the remaining job allowance (the old `max_jobs` minus the jobs the mandate's ledger counts toward it: a brief, a run that failed before the model and a withdrawn job are not counted, as today) and `renews: <id>`, and revokes the old one in the same commit. Refused, naming the cause, while the old one has an open job or an open provisional decision, is paused or stopped, or has no allowance left: no guard that counts per mandate (BR-8, BR-12, the pause) is ever carried across or reset by a renewal; only the per-step count starts again, by the owner's own act | `- mandate <id> (<project> on <machine>) expires in <n> h, <used> of <max> jobs used: zyggy mandate renew <id> --expires 7d` |
| BR-15 | **Defaults** (O6): `zyggy mandate grant` without the two options writes 30 jobs per hour and 8 per step into the mandate (today 6 and 4); a mandate already signed keeps the caps written in it, and the values a reader assumes for an absent field (6 and 4, `MandateFields`) do not change; `supervision.runsPerHour` defaults to 60 instead of 20; the ranges stay | — |
| BR-16 | **Central upgrades without root at hand** (O7): `zyggy node upgrade --request v<x.y.z>` (any other text refused) writes the wanted version as the single line of `<nodeDir>/upgrade-request`; a root-owned unit, installed once by the owner, runs `zyggy node upgrade --apply --from <release address>`. The address stands only in that root-owned unit file (no address in the code, in `node.json` or in the request). The unit file also names the node folder. `--apply` trusts nothing the `zyggy` user wrote: it opens the request without following a link and refuses a symlink, a file with a second hard link, one that is not a regular file owned by `zyggy`, one above 32 bytes, and any content but exactly one line `v<major>.<minor>.<patch>` (a path, an address, `..`, a second line) or a version not above the running one; the request's text is never written to the outcome or the log, only `refused: not a version`. It then fetches `zyggy-linux-x64.tar.gz` of that version from the address, unpacks it into a fresh root-owned staging folder, refusing an entry that is absolute, holds `..` or is a link, checks every file against the archive's own `SHA256SUMS` and refuses a mismatch or a file not listed there (this catches a damaged download; that the release is genuine rests on the address in the root-owned unit), installs under `/opt/zyggy/<version>/`, waits until the node's `/health` shows no running job (at most 24 hours, a run's longest life; then it gives up with nothing switched), switches the links, restarts the node and writes one outcome line to the root-owned, world-readable `/opt/zyggy/upgrade-outcome`, which `--status` prints | `zyggy: version: give a release as v<major>.<minor>.<patch>` |
| BR-17 | **No owner mail (D4).** Central's node sends no mail: not for a waiting item, a due reminder or a follow-up that ended badly. The seam `INotifier` stays in `Zyggy.Core` for a later channel, with no implementation and no caller; what a notice says is that channel's spec. Kept, all without mail: the waiting list (`zyggy work --waiting`) and the brief's "Decided for you"; the reminder check, now also on a Central without an M365 instance: a reminder becomes `due` at its time (`reminders.dayNotifyAt` for a day reminder) and stays `due` until done, cancelled or moved (`notified` is still read, never written and never rewritten: the brief and the text of `zyggy remind list` show such a reminder as due; `--json` keeps the stored word); the follow-up check: a follow-up that ends `bounced`, `unmatched` or `no_reply` gets its `told` time at that change, so the brief and `zyggy followup list` show it as today. The settings `reminders.*` and `followups.*` keep their names, ranges and defaults, so Central's `node.json` needs no edit; `<nodeDir>/owner-mail.json` is no longer read. **What the owner loses: with no session open nothing reaches him, until another channel exists; he sees a waiting item, a due reminder or a failed mail at his next session or in the morning brief** | no message |

### Edge cases

| Case | Expected behavior |
|------|-------------------|
| Report longer than 2,000 characters in the new form | As today: cut summary, the whole text attached as `report.md` |
| A non-worktree job, or git fails while counting | No `commits`, no `files_touched`; the record and the run are as without them |
| No `ZYGGY-TESTS` line, or one that does not parse | No test facts; the line counts as withheld only when a secret pattern matched |
| An older node publishes no new facts | Central tells nothing new for its jobs; spec 65's events are unchanged |
| A job without description from an older sender | The node keeps `zyggy/<id>` |
| `--continue` and no or several matching branches | Refused before the model with `git_error`, naming what was found |
| A mandate granted before this spec with grant `merge` | From the release on, its merge step goes to `dev`, never to the default branch |
| The origin's `dev` is behind the default branch at a merge step | The job merges the default branch into `dev` first; a conflict ends the step failed, as today |
| A provisional decision never answered | It stands; nothing reaches the default branch for that mandate; the list keeps showing it |
| A reminder `notified` or a follow-up untold before the upgrade | The reminder is shown as due until closed, its stored state untouched; the follow-up gets its `told` time at the first check, no mail |
| Renewal after expiry | Refused: `the mandate expired: grant a new one` |

### Not code in this repository (proposed wording, the owner's to place)

- **Central's session rule** (`zyggy-core`): when Claude Code's permission check refuses Central's own call, Central answers in three lines: what was refused, `Source: Claude Code's permission check on Central: your words did not name the action`, and the exact sentence to reply (for example "merge the reminders branch into dev"). The check itself is not loosened. Before it explains an id, Central reads the project's spec or roadmap with `zyggy submit --fetch`.
- **The spec kit** (L9): a spec has a budget of 250 lines; the critic's size check becomes blocking above it unless the Status line says why. This spec is written to that budget.
- **The spec kit's guard** (O9): a push on `dev` is allowed only when `ZYGGY_JOB` is set and `ZYGGY_JOB_KIND` is `merge`; attended, or in any other job, it stays refused. Until the owner places this, slice 8's merge step fails in kit projects, this one included.
- **Mail wording elsewhere** (D4): the `reminders` skill and session rules of `zyggy-core` no longer promise a mail; runbook 13 names the m365 send tool as the only user of the Exchange `Mail.Send` role, which stays (scoped to the owner's mailbox, granted for that tool on 2026-10-01); founding spec §8 (the m365 rule's owner-mail amendment) and §9, with `CLAUDE.md` § Design rules and `.claude/rules/public-api.md` ("one implementation each": the notifier seam has none until a new channel) follow in the owner's wording. Founding-spec items: §8 owner mail: reshape (removed, D4); §9 notifier seam: keep, unimplemented; §11 alerts: defer to deliverable 22.

## Decisions

The owner's answers of 2026-12-11; each was the recommended option. The rules above carry them.

| # | Settled | Not chosen | Slice |
|---|---------|------------|-------|
| O1 | Zyggy merges the pull request from `dev` to `main` only under a mandate that grants `promote`, once the checks are green | always the owner; always Zyggy | 8 |
| O2 | Zyggy releases by itself only under a mandate that grants `release` | whenever `main` moved | 8 |
| O3 | Only a decision that can be undone inside the project may be taken provisionally | everything but secrets and security rules; none | 9 |
| O4 | Text a job wrote is not put into Central's session automatically; Central reads it on demand and reports it in words | step lines in the frame | 3 |
| O5 | Step lines of a mail job on the work laptop stay withheld | published after the secret screen | 3 |
| O6 | Defaults 30 jobs per hour, 8 per step, 60 supervisor runs per hour; signed mandates keep theirs | the range maximum; as today | 12 |
| O7 | A root-owned unit that installs only a published release named by version; one root step, once | the install folder owned by `zyggy`; as today | 13 |
| O8 | **To confirm by the owner** (his words: "no same as home"), read as: no special rule, the work laptop publishes its wall ids exactly as the home laptop does | the other reading: the work laptop publishes no walls | 10 |
| O9 | The kit guard allows a push on `dev` only for an unattended job's merge step | `dev` off the protected list; keep refusing | 8 |
| O10 | Counts of commits, files and tests from the work laptop are published, numbers only | withheld there | 3 |
| D4 | All owner mails through the mail notifier go: the waiting-item mail (18), the reminder notice and the follow-up notice (46). The `INotifier` seam stays, unused: the founding spec names it and the Telegram deliverable (22) builds on it | keep the callers behind the seam: a later channel would send the same empty notice | 14 |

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
    C-->>Owner: at his next line, what changed in the last 5 minutes
    N->>Bus: report in the fixed form
    C->>Bus: provisional decision, next step
    N->>P: merge into dev
    C-->>Owner: one approval list
    Owner->>C: confirms the decisions
    N->>P: pull request from dev to main
```

### States

```mermaid
stateDiagram-v2
    state "provisional decision" as P
    [*] --> P: supervisor or Central decides with --provisional
    P --> accepted: owner, attended, accept
    P --> reverted: owner, attended, correct
    state "reminder open" as RO
    state "reminder due" as RD
    RO --> RD: its time came, no mail
    RD --> RO: owner moves it
    RD --> [*]: done or cancelled
```

The What happens diagram shows the main flow only; walls (slice 10), renewal (slice 11) and the upgrade unit (slice 13) are single steps described in their rules. A mandate's renewal is one move: active to revoked, with its successor published in the same commit. `work_status` adds no state.

## Acceptance criteria

| # | Criterion | Check |
|---|-----------|-------|
| AC-1 | The prompt a job gets carries BR-1's form, and a report written in it comes back whole | Integration, Node host with the fake claude: the prompt holds the four parts and the two rules; a scenario's report with a `decisions` part is printed by `zyggy report` unchanged |
| AC-2 | A hook refusal names its source and way out, for the tool-list rule and for a safety rule | Integration, the hook verb and a job round trip: stderr and the report's `blocked:` line end with BR-2's sentences; a run refused under both kinds carries both, the tools named once; the report quotes no command |
| AC-3 | A denial not made by the hook gets BR-3's line; with none, no line; a hook refusal that Claude Code also lists is not counted twice | Integration: fake-claude results with `permission_denials` and an empty blocked file, with one hook refusal of the same tool beside a project denial, and with only the hook's refusal listed |
| AC-4 | A worktree job's record carries commits, files and test numbers; a non-worktree job's does not; a secret in a tests line is withheld; the count takes no git lock | Integration, Node host and bare repo, the recorded git arguments; golden file for the record |
| AC-5 | A changed record is told once per `tellMinutes`, in BR-5's line, with no model-written text; an unchanged one, and one whose node publishes none of the new facts, is not told; 0 or 31 refuses the start | Integration through `zyggy work --hook prompt` with a fake clock |
| AC-6 | A done run whose finish fails reports `work_status: done`, is shown as BR-6 says by the three verbs and does not count toward the pause; a failed run has no `work_status` | Integration: the commit-failure harness; golden file; three such reports leave the mandate active |
| AC-7 | Bodies `-`, ` . ` and blank on the argument, and those and `--` on stdin, are refused; `a` and `é` are sent (any Unicode letter or digit counts) | Integration through `zyggy submit`: exit code, message, no file on the bus |
| AC-8 | A second submit for the same mandate, step and kind is refused while the first is open and accepted after its report; another kind or step is accepted | Integration through `zyggy submit --mandate` |
| AC-9 | A worktree job runs on `zyggy/<title>-<id>` from its description or step (unit rows: accents and symbols, leading and trailing `-`, a cut ending in `-`, a title empty after the rule); without both the submit is refused; `--continue` finds the titled branch and an old `zyggy/<id>` and is refused with none or two; a titled job's leftover worktree is recovered after a restart, and one whose id matches two branches is listed, not cleaned | Integration: submit and Node host against the bare repo |
| AC-10 | The merge step's task pushes `dev` and forbids a push of the default branch, which it names only as a source to merge from when `dev` is behind; a mandate granted before this spec gets the same task; an unnamed worktree job starts from `origin/dev` when it exists, else from the default branch | Integration: the submitted job's body, also under a mandate file in the old form; the pushed branch's parent commit |
| AC-11 | `--kind promote` is refused without the grant and submitted with it; its task says: open the pull request, merge it only when its checks are green, report the check otherwise, never push to the default branch. A mandate job's run has `ZYGGY_JOB_KIND` set to its kind | Integration through `zyggy mandate grant` and `zyggy submit`; the fake claude's recorded environment in a Node round trip |
| AC-12 | A provisional decision is signed with the flag, listed, closed by accept and by correct; `--provisional` with another kind or without `--undo` is refused; an accept or correct of a provisional decision from a job or a supervisor run is refused and the decision stays open | Integration through `zyggy decide` and `zyggy decisions`, attended and with `ZYGGY_HOOKS=off`; golden file |
| AC-13 | With an open provisional decision `promote` and `release` are refused with BR-12's message, other kinds are not, also after an unattended accept was tried; after the owner's attended accept both pass | Integration through `zyggy submit --mandate` |
| AC-14 | Discovery publishes `ask-rule` and `no-origin` for the projects that have them, also under `names` detail and on a work machine, and no rule text, as the list `walls`; a rule only in user-level settings publishes nothing; `zyggy submit` prints the note and submits; `zyggy walls` prints the list | Integration: discovery on prepared folders, the registry file searched for the rule's text, the two verbs; golden file for the registry form |
| AC-15 | A mandate within 24 hours of expiry is told once; `renew` publishes the successor with the remaining allowance and revokes the old; the allowance leaves out a job the ledger does not count; refused with an open job, with an open provisional decision (and `--kind promote` stays refused under the old mandate), paused, with no allowance left, after expiry and unattended | Integration with a fake clock; golden file for `renews` |
| AC-16 | A grant without the two options carries 30 and 8 in the signed mandate; a mandate signed earlier with 6 and 4 keeps them, and a hand-made one without the fields is still read as 6 and 4; a node without the key allows 60 supervisor runs | Integration through `zyggy mandate grant` and `zyggy mandate show`; unit test of the setting |
| AC-17 | `--request` accepts only a version; `--apply` refuses a request that is a symlink, has a second hard link, is too long, or holds a path, an address, `../`, a second line or a version not above the running one, and writes none of its text; it refuses an archive with an absolute, `..` or link entry, a file whose checksum differs and a file `SHA256SUMS` does not list, installs a release that passes, waits while `/health` shows a running job, gives up after 24 hours with nothing switched, and writes the outcome | Integration: the verb with the release served through the `HttpClient` handler the test replaces, a temporary install root and a fake clock; `systemctl`, ownership and the link switch through the process seam, so the test runs on both runners |
| AC-18 | With an M365 instance, reminders and follow-ups on: a waiting item, a due reminder and a bounced follow-up cause no `sendMail` request; the item is on `zyggy work --waiting`, the reminder is `due` in `zyggy remind list` and in the brief, the follow-up is in `zyggy followup list` and in the brief; a stored `notified` reminder is listed as due in the text list, its stored state and `--json` word unchanged. Without an M365 instance the reminder still becomes `due`. No `INotifier` is registered | Integration, Node host with the recording Graph handler and a fake clock: zero `sendMail` requests, the three verbs and the brief; the container resolves no `INotifier` |

## Slices

Ordered by value to the owner; none depends on a later one. Slice 14 was added last and depends on no other: it can be built first. Zyggy has no UI, so no stub slices.

| # | Slice | Criteria | Outer test | Human check | State |
|---|-------|----------|------------|-------------|-------|
| 1 | ⚠️ A report says in plain words what changed, what it means and what is to decide | AC-1 | The AC-1 round trip | Send any job; read `zyggy report <id>` | todo |
| 2 | ⚠️ A refusal says who refused and what unblocks it | AC-2, AC-3 | A job that calls a tool outside its list, and one denied by the project | Read the `blocked:` and `denied:` lines of such a report | todo |
| 3 | ⚠️ Central says, at the owner's next line and at most every five minutes, what a running job changed (O4, O5, O10) | AC-4, AC-5 | A worktree job that commits and reports tests; Central's frame after 5 minutes | Run a build job; after 5 minutes type any line in Central | todo |
| 4 | ⚠️ A job whose work is done is not shown as failed work | AC-6 | The commit-failure round trip | `zyggy status --id` of such a job | todo |
| 5 | A submit with an empty task is refused | AC-7 | The five bodies | `zyggy submit --to home-laptop --project x -` | todo |
| 6 | ⚠️ A mandate step is driven once | AC-8 | Two submits for one step | Repeat a `submit --mandate` line | todo |
| 7 | ⚠️ A job's branch carries a title (D2) | AC-9 | A described job, a mandate step, a continue, a submit without title | `git branch -r` on a test project after a job | todo |
| 8 | ⚠️ Zyggy merges into `dev` and opens the pull request to `main` (D1; O1, O2, O9) | AC-10, AC-11 | A job started from `dev`, the merge task, the promote grant | A mandate round on a test project | todo |
| 9 | ⚠️ An open decision no longer stops the work (O3) | AC-12, AC-13 | Decide provisionally, list, refuse promote, accept, pass | `zyggy decisions --provisional` | todo |
| 10 | ⚠️ Known walls are named before a job is sent (O8) | AC-14 | Discovery, then submit to a project with an ask rule | `zyggy walls`; submit to this repository | todo |
| 11 | ⚠️ A mandate asks for renewal a day before it ends | AC-15 | Clock to 23 hours before expiry, renew | `zyggy mandate renew` on a test mandate | todo |
| 12 | ⚠️ Default caps are high (O6) | AC-16 | Grant without the options | `zyggy mandate show` | todo |
| 13 | ⚠️ Central upgrades itself after one root step (O7) | AC-17 | Request, apply from a local release | Owner, once: install the unit; then a release upgrades Central | todo |
| 14 | ⚠️ Central's node sends the owner no mail (D4) | AC-18 | A waiting item, a due reminder and a bounced follow-up with the Graph handler recording | After the release: a test reminder comes due, no mail arrives, the brief shows it | todo |

## Scaffold

One table for the fourteen slices to stay inside the size budget; every file to modify was seen on the branch, `create` marks a new one. Tests: one integration class per slice under the area named, unit tests beside the changed class.

| Slice | File | Change | What changes and why |
|-------|------|--------|----------------------|
| 1 | `src/Zyggy.Core/Jobs/Prompts/job-prompt.md` | modify | BR-1's form replaces the one-line REPORT ask |
| 1 | `tests/Zyggy.Integration/Jobs/` report-form test | create | AC-1 |
| 2 | `src/Zyggy.Core/Jobs/Hook/HookDecision.cs`, `src/Zyggy.Core/Jobs/JobHookVerb.cs` | modify | source and way out per rule on the stderr line |
| 2 | `src/Zyggy.Core/Jobs/JobRunner.cs`, `src/Zyggy.Core/Models/StreamJsonReader.cs`, `ModelRunResult.cs` | modify | the `blocked:` ending; denied tool names carried to the `denied:` line |
| 2 | `tools/fake-claude/scenarios/` denial scenario; `tests/Zyggy.Integration/Jobs/` | create | AC-2, AC-3 |
| 3 | `src/Zyggy.Core/Envelope/ProgressFields.cs`, `EnvelopeParser.cs`, `Envelope.cs`, `src/Zyggy.Core/Jobs/RunProgress.cs`, `ProgressLines.cs`, `job-prompt.md` | modify | the four facts, the tests line, the git counts |
| 3 | `src/Zyggy.Core/Supervision/JobWatch.cs`, `src/Zyggy.Core/Configuration/SupervisionSettings.cs`, `NodeConfigurationReader.cs` | modify | the `changed` event and `supervision.tellMinutes` |
| 3 | `src/Zyggy.Cli/Commands/StatusCommand.cs`, `WorkCommand.cs` | modify | the facts on the progress line and in the frame |
| 3 | `tests/golden/progress-facts.*`; `tests/Zyggy.Integration/Node/` | create | AC-4, AC-5 |
| 4 | `src/Zyggy.Core/Envelope/ReportFields.cs`, `EnvelopeParser.cs`, `Envelope.cs`, `src/Zyggy.Core/Jobs/JobRunner.cs`, `src/Zyggy.Core/Bus/MandateRules.cs`, `BusInventory.Mandates.cs` | modify | `work_status`, carried to the mandate's report entries; not counted toward the pause |
| 4 | `StatusCommand.cs`, `WorkCommand.cs`, `ReportCommand.cs`, `JobWatch.cs` | modify | BR-6's wording |
| 4 | `tests/golden/report-work-status.*`; `tests/Zyggy.Integration/Jobs/` | create | AC-6 |
| 5 | `src/Zyggy.Core/Bus/JobRequest.cs` | modify | BR-7 beside "body is blank" |
| 5 | `tests/Zyggy.Integration/Cli/` | create | AC-7 |
| 6 | `src/Zyggy.Core/Bus/MandateRules.cs` | modify | limit `step_open` (a new public enum member) checked at submit |
| 6 | `tests/Zyggy.Integration/Cli/` | create | AC-8 |
| 7 | `src/Zyggy.Core/Envelope/JobBranchRules.cs`, `src/Zyggy.Core/Bus/JobRequest.cs`, `src/Zyggy.Core/Jobs/WorktreeRun.cs`, `LeftoverWorktrees.cs` | modify | the titled name, the refusal, the branch found by id in continue, finish, recovery and clean-up |
| 7 | `tests/Zyggy.Integration/Jobs/` | create | AC-9 |
| 8 | `src/Zyggy.Core/Jobs/WorktreeRun.cs`, `JobRunner.cs` | modify | an unnamed job starts from `origin/dev` when it exists; `ZYGGY_JOB_KIND` in the run's environment |
| 8 | `src/Zyggy.Core/Bus/MandateJobs/merge.md`, `MandateJobTemplates.cs`, `MandateBranches.cs`, `src/Zyggy.Core/Envelope/EnvelopeWire.cs`, `MandateFields.cs`, `src/Zyggy.Cli/Commands/MandateCommand.cs`, `SubmitCommand.cs` | modify | merge to `dev`; grant and kind `promote` (new public enum members) |
| 8 | `src/Zyggy.Core/Bus/MandateJobs/promote.md`; `tests/Zyggy.Integration/Jobs/`, `Cli/` | create | BR-11's task; AC-10, AC-11 |
| 9 | `src/Zyggy.Core/Envelope/EnvelopeParser.cs`, `Envelope.cs`, `src/Zyggy.Core/Bus/AskDecide.cs`, `src/Zyggy.Cli/Commands/DecideCommand.cs`, `src/Zyggy.Core/Bus/BusInventory.Decisions.cs` | modify | the flag, the list, a reply to a decision, attended only |
| 9 | `src/Zyggy.Core/Bus/MandateRules.cs`, `src/Zyggy.Core/Supervision/SupervisorSummary.cs`, `Supervision/Prompts/supervisor-step.md` | modify | limit `provisional_open`; the summary; the rule of BR-12 (O3) |
| 9 | `tests/golden/decision-provisional.*`; `tests/Zyggy.Integration/Cli/` | create | AC-12, AC-13 |
| 10 | `src/Zyggy.Core/Registry/DiscoveryScanner.cs`, `RegistryProject.cs`, `RegistryDocument.cs`, `SubmitCommand.cs` | modify | the list `walls` written, read and noted |
| 10 | `src/Zyggy.Core/Registry/KnownWalls.cs`, `known-walls.md` (embedded), `src/Zyggy.Cli/Commands/WallsCommand.cs`; `tests/golden/registry-walls.*`; `tests/Zyggy.Integration/Registry/` | create | the list and its verb; AC-14 |
| 11 | `JobWatch.cs`, `src/Zyggy.Core/Bus/BusInventory.Supervision.cs`, `MandateVerbs.cs`, `MandateFields.cs`, `EnvelopeParser.cs`, `Envelope.cs`, `MandateCommand.cs` | modify | the watch is given the active mandates; the expiry event; `renew` and its refusals; `renews` |
| 11 | `tests/golden/mandate-renews.*`; `tests/Zyggy.Integration/Cli/` | create | AC-15 |
| 12 | `MandateCommand.cs`, `SupervisionSettings.cs`; `tests/Zyggy.Integration/Cli/` test | modify, create | the grant writes 30 and 8; the setting defaults to 60; AC-16 |
| 13 | `src/Zyggy.Cli/Commands/NodeCommand.cs`; `deploy/README.md` | modify | `node upgrade` with `--request`, `--apply`, `--status`; the one root step |
| 13 | `src/Zyggy.Core/Setup/NodeUpgrade.cs`, `deploy/systemd/zyggy-upgrade.path`, `zyggy-upgrade.service`; `tests/Zyggy.Integration/Setup/` | create | the apply steps through `IProcessRunner` and `HttpClient`; AC-17 |
| 14 | `src/Zyggy.Core/Supervision/MailNotifier.cs` (with `LazyNotifier`), `OwnerNotifier.cs`, `src/Zyggy.Core/Reminders/ReminderDueNotices.cs`; `tests/Zyggy.Core.Tests/Supervision/OwnerViewNotifyTests.cs`, `OwnerViewMailTests.cs`, `Reminders/ReminderDueNoticeTextTests.cs`, `ReminderDueNoticesTests.cs` | delete | the mail edge, the waiting-item mail, the reminder notice and the tests of their text and timing |
| 14 | `src/Zyggy.Core/Reminders/ReminderDueCheck.cs`; `tests/Zyggy.Integration/Node/` no-owner-mail test | create | the due check without a channel (open to `due`), with its unit tests beside it; AC-18 |
| 14 | `src/Zyggy.Core/Bus/ServiceCollectionExtensions.cs`, `src/Zyggy.Core/Supervision/SupervisorWake.cs`, `INotifier.cs`, `OwnerMailOptions.cs`, `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs`, `Reminder.cs`, `src/Zyggy.Node/NodeHost.cs`, `ReminderNoticeTimer.cs` | modify | no notifier registered or taken; the tick keeps the decided file (`OwnerViewPaths` and the tick period stay in `OwnerMailOptions.cs`, only the mail window and retry go); the text list line shows `notified` as due; `told` set at the state change; the timer runs without an M365 instance; the seam's comment says it has no implementation |
| 14 | `src/Zyggy.Cli/README.md`, `src/Zyggy.Core/README.md`, `src/Zyggy.Node/README.md`; the existing reminder, follow-up and owner-view tests under `tests/` that expect a notice | modify | the settings rows say "becomes due", not "told by mail"; the five mail runbook rows and the mail line of "The owner's view" go; tests expect the state without a notice |

- **DI registrations and wiring**: slice 10 adds `WallsCommand` to the CLI's root command; slice 13 registers `NodeUpgrade` in the Setup registration; slice 14 removes the `INotifier` registration from `AddBusPickup`, the `OwnerNotifier` from `AddSupervisorWake`, and builds the timer in `NodeHost` without a notifier. No other slice adds a service.

## Out of scope

- Any channel to the owner but the bus and the brief: after D4 none exists; with no Central session open, the five-minute telling and every waiting item wait. A new channel (Telegram, deliverable 22) is its own spec.
- Mail the owner asks Zyggy to send (the m365 send tool, its guard rails, its `Mail.Send` role): untouched.
- Steering a running job, an unattended watch run (cut from spec 65, not reopened).
- MCP servers for jobs: spec 66 (draft on its own branch).
- Tailscale approval and other outside consoles; a report above `jobs.fetchMaxBytes`; cleaning up old branches.
- Edits to the founding spec, `PROTOCOL.md`, the kit and Central's session rules: proposed above, placed by the owner.

## Open questions

- [ ] O8, to confirm by the owner: "no same as home" is read as "no special rule for the work laptop: it publishes its wall ids as the home laptop does". If he meant "no, the work laptop publishes nothing": slice 10 leaves the two ids out on a work machine and its walls show only when hit. Only slice 10 waits for this.
