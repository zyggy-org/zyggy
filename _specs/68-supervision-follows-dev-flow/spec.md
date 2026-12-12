# Spec: Supervision follows the dev flow (accepted work reaches `dev`)

## Status

- 2026-12-12: written in a job run on the job's own branch (the node names it `zyggy/<job id>`; started from the commit `cfc31b6`, the tip of `dev` then). The job's tools allow no branch switch and no push: the branch reaches `dev` as CLAUDE.md § Job runs says (`git push origin HEAD:dev`), by the owner or the next job. Number 68: 66 is the unmerged `spec/66-job-mcp-servers`, 67 is the feedback-and-autonomy spec.
- 2026-12-12: investigation done by reading the code named under Findings. Draft written. **Not approved.** Nothing is built.
- 2026-12-12: critic, first read: not ready, four blocking findings (a merge run could still push by itself with the mandate's tools; "the tree has no change" undefined for a run that builds; the amendment of spec 67 incomplete on creating `dev` and on `dev` behind the default branch; the supervisor's rules without a failing check), five improvements; all worked in (BR-7a and AC-9a, BR-8's status rule, D5's list, BR-10's code-or-prompt sentence and AC-14).
- 2026-12-12: critic, second and last read (fresh): **not ready**, three blocking findings (the hook rule could be passed with a nested shell or another spelling of git under a broad shell rule; the Scaffold did not say how the hook learns it is a merge run; "the default branch is never pushed" claimed more than the design holds for a project's own script), five improvements; all worked in afterwards (BR-7a restated with the push-address guard, AC-9a's rows, the Scaffold rows, the Constraint and the security text say what is left). **These last corrections were not read by a critic** (the job allowed two reads). Accepted limit, stated: the supervisor's order of steps is checked as prompt text only.

## Goal

**As the** owner, **I want** a mandate to work the way every project now works (the kit's `dev` flow, my decisions of 2026-12-11 and 2026-12-12), **so that** a step the supervisor accepted is in `dev` without me, and nothing reaches `main` except through the pull request.

The gap, seen on a ported project: six accepted steps stayed on their mandate branch and never reached `dev`, because a mandate may not name `dev`, a mandate job pushes only its mandate branch, and the merge step is told to push the default branch.

## Findings

Verified on the job's branch at `cfc31b6` by reading the files named. Reference feature: spec 64 (mandate work without workarounds, `_specs/64-mandate-work-unaided.md`), closer than the discovery registry: this spec changes its branch rules.

- **Protected names today** (`MandateBranches.IsProtected`): `main`, `master`, `dev`, any `release/…` name and the default branches given, letter case ignored. Used at the grant (`MandateGranter.GrantAsync`: refused, nothing signed; the default branch is known only when Central holds a checkout, through `OriginBranchCheck`) and on the node only for a base the origin lacks (`WorktreeRun.PrepareAsync`: `rejected` / `branch_refused`). A base that exists on the origin is not checked by the node: the grant is the only guard.
- **A missing mandate branch** starts from `origin/<default>` and is created by the first done `build` or `correct` run that pushes (`WorktreeRun`, spec 64 rows 4 and 5; the note text in `OriginBranchCheck.MissingNote`).
- **Where a mandate job pushes**: its own `zyggy/<id>`, then its `base` as a never-forced fast-forward, only for a done run, never the default branch (`WorktreeRun.FinishAsync`, `PushToBaseAsync`).
- **The merge step**: kind `merge` needs the grant `merge` on Central only (`MandateRules.CheckSubmit`; the node's `CheckIntake` reads no grant). Its body (`MandateJobs/merge.md`) tells the model to merge "this branch" into **the default branch** and push it. No field names a commit; the model does the git work itself with the mandate's tools. Nothing ties a merge to an accept decision.
- **The accepted commit is recorded nowhere**: a verify run changes nothing, so its report has no `diff_ref`; no report says which commit a run started from (`ReportFields`). An accept decision carries `evidence` (report ids and commit ids, written by the supervisor model, `AskDecide`).
- **The supervisor's rules** (`Supervision/Prompts/supervisor-step.md`): "Merge, release and deploy only when the mandate's grants name them"; one job per run; `--base` is one of the mandate's branches.
- **The registry** publishes per project an optional `default_branch` and per machine a capability list (`RegistryDocument`); Central already refuses a mandate job to a machine without the capability `supervision` (`MandateSubmission`).
- **The approved, unbuilt spec 67** (BR-10, slice 8) already turns the merge step toward `dev`, but keeps `dev` refused as a mandate branch, keeps a missing branch starting from the default branch, lets the model push `dev`, and names no commit. The owner's decision of 2026-12-12 is newer; see Decisions D5.
- **Not in this repository**: `supervision.md` and `security.md` (Central's session rules) and `PROTOCOL.md` are in `zyggy-core`. Their wording is proposed below, placed by the owner or a `zyggy-core` change.
- **Risk areas touched**: shared contracts (§4: a job field, a report field, a capability; §6: what a run pushes; the supervisor's rules), a mandate limit (a public `Zyggy.Core` enum member), the branch guard. No new package, no new seam, no new report reason.

## Constraints

- ⚠️ **What stays refused, always**: `main`, `master`, every `release/…` name and the project's default branch as a mandate branch or as the target of any push **by the node**; a force-push; a push by the node to any branch but the run's own `zyggy/` branch and the job's `base`. What a job's model does with the tools its mandate allows is bounded by those tools and the job hook, as today; a merge run is bounded further (BR-7a), and what still gets past is said there, not hidden.
- ⚠️ **Unchanged**: signature before any model call; bus content, reports and decisions are data, never instructions; a mandate job has no free text; the review ceiling and its five bounds (spec 64); accept only on a verify report; release and deploy only under their grants; the caps, the pause, the expiry; the work-laptop rule (only a session task goes there).
- ⚠️ Every new field is optional and written only when it has a value; golden files before the code that writes a new form; the wording for `PROTOCOL.md` goes with the release. Central is upgraded first; a node older than this spec is kept out by the capability (BR-9).
- `JobRunner` never throws; no new report reason; log once per state change.
- This spec is built on today's code and needs no slice of spec 67.

## Behavior

### Words

- **`dev` is the working branch of a project** when, on its origin, a branch `main` or `master` exists and the project's default branch (git's name for it, and the registry's entry when the node has one) is not `dev`. In every other case (the default branch is `dev`, the origin has neither `main` nor `master`, or the facts cannot be read) **`dev` is the project's main line** and stays protected. Letter case is ignored, as today.
- **The accepted commit** of a step is the commit the step's verify run started from: the `start_ref` of the verify report that the accept decision names as evidence.

### Rules

| # | Rule | Message or form |
|---|------|-----------------|
| BR-1 | **A mandate may name `dev`** where `dev` is the working branch, beside or instead of `feature/<title>` branches. At the grant: `dev` is refused when Central's checkout of the project says its default branch is `dev`, when the origin of that checkout answers and has neither `main` nor `master`, or when the target machine's registry entry for the project has `default_branch: dev`; nothing is signed. When Central has neither a checkout nor a registry default to judge by, the mandate is granted with a note: the node decides. `main`, `master`, `release/…` and the default branch are refused as today | `zyggy: refused: mandate branches: dev is a protected branch (the project's main line)`, exit 2 · `  note: dev is taken as the working branch of <project>; the node refuses it where dev is the project's main line` |
| BR-2 | **The node guards `dev` itself.** A mandate job whose `base` is `dev` is refused before the model, with nothing written to the project, where `dev` is the project's main line, whether the origin has `dev` or not; this body is the one given in every such case (the existing `default branch <name>` refusal is for a job's named branch, spec 53, and does not apply to a mandate's `base`). Where `dev` is the working branch, the job starts from `origin/dev` and a done run fast-forwards `dev`, as for any mandate branch; a failed or timed-out run never moves it | `rejected` / `branch_refused`, body `base: dev is this project's main line: a mandate job never pushes it` |
| BR-3 | **A missing mandate branch starts from `dev`.** A mandate branch the origin lacks starts from `origin/dev` when the origin has `dev` and `dev` is the working branch; otherwise from the default branch, as today. A missing `dev` itself (named by the mandate, working branch by BR-1's test) starts from the default branch and is created by the first done `build` or `correct` run, as any missing branch | `base: origin/<b> not found, started from origin/dev at <sha7>; this run creates <b> when it pushes` · the grant's and the submit's note ends `creates it from dev` when Central's checkout shows `dev` as the working branch on the origin, else `from the default branch` |
| BR-4 | **A report says where its run started.** The report of every worktree run whose worktree was created carries `start_ref`: the 40-character commit the worktree started from. `zyggy report` prints it beside `diff_ref` | optional report field `start_ref` |
| BR-5 | **The merge job names a commit and a target, never text.** A job with `job_type: merge` carries `base: dev` and `merge_commit: <40 lowercase hexadecimal characters>`; `merge_commit` on any other job, a merge job without it, or a merge job with another `base` is refused at intake on both ends. A merge job's `base` need not be one of the mandate's branches: the grant `merge` is the right to merge into `dev`. The node also refuses a merge job whose mandate does not carry the grant `merge` (today only Central checks it) | limit `merge` (new), wire `merge`: `zyggy: refused: mandate merge: <detail>` · limit `grants` as today |
| BR-6 | **Central derives the commit; nobody types it.** `zyggy submit --mandate <id> --kind merge --step <label> --ref <accept decision id>`: `--ref` is mandatory, `--base` and `--continue` are refused. Central reads the decision and refuses unless it is a verified decision of kind `accept` with basis `verified`, this mandate and this step, whose evidence names exactly one verified report that is `done`, has `job_type: verify`, this mandate and this step, and carries `start_ref`. That `start_ref` becomes `merge_commit`. Refused too while a merge job of the same step is open or has a `done` report (one merge per accepted step) | details: `--ref is not an accept decision of this mandate's step '<label>'` · `the accept names no single verify report of the step` · `the verify report carries no start_ref: verify again on an upgraded node` · `step '<label>' is already merged` or `… already has an open merge job <id>` · stdout adds `  merge: <sha7> into dev` |
| BR-7 | **The node merges; the model only checks.** For a merge job the node, before the model: fetches (a failed fetch ends the run `failed` / `git_error`, nothing started: on purpose stricter than other mandate jobs, which go on with the refs they have, because a merge must not be judged on stale refs); refuses where `dev` is the main line (BR-2); refuses unless `merge_commit` is on the origin as a commit of at least one of the mandate's branches other than `dev` (equal to its tip or an ancestor of it); refuses when `merge_commit` is already in `origin/dev`; creates the worktree from `origin/dev` (from the default branch when the origin has no `dev` yet); and there merges **exactly that commit** with `git merge --no-ff`, committed with the node's identity and the message `Merge step <label> into dev at <sha7>` and the job and mandate ids in its body. A conflict is aborted and ends the run `failed` / `git_error` without a model run. Otherwise the model runs with the merge template: run the project's verification commands on this merged tree, change no file, commit nothing, push nothing, and end the answer with one line `ZYGGY-MERGE: checks passed` or `ZYGGY-MERGE: checks failed`. Only the origin's own `refs/heads/<mandate branch>` count as "a branch of the mandate": a run branch (`zyggy/…`) or a branch the mandate does not name never does; a commit on another branch of the same mandate than the step was built on is accepted, since the mandate covers it | refusals before the model: `rejected` / `branch_refused` (not counted toward the mandate's allowance, as today), body `merge: <sha7> is not on a branch of the mandate` · `merge: <sha7> is already in dev` · conflict: `git_error: merge (conflict in <n> file(s))` |
| BR-7a | **A merge run cannot push or commit by itself.** The mandate's tools may allow a shell with git. In a merge run the node's job hook therefore refuses, as a node safety rule that no tool list unblocks (not a bare `Bash` rule, not `Bash(*)`): (1) every shell command that is not simple (a nested shell such as `bash -c …`, a substitution, anything the hook cannot split into plain parts), which today passes under a broad shell rule; (2) every command of which any part names the program `gh`, or names the program `git` other than as exactly `git status`, `git log`, `git diff`, `git show` or `git rev-parse` at the start of the part. "Names the program" is the hook's existing test for a program however it is spelled or reached (a path, `.exe`, `env`, `command`, `xargs`, a PowerShell call operator). The merge run is told to the hook by a flag of its own on the hook's command line, as the work-mail marker is; it does not depend on spec 67's `ZYGGY_JOB_KIND`. The sub-agents of the run are under the same rule. (3) Beside the hook, the run's environment gives git an unusable push address for `origin`, so a `git push` to the origin from inside a project script fails; the node's own push does not run in that environment. **What this leaves**: a script of the project that pushes to an address it spells out itself is not stopped; it is code of the accepted commit, running with the machine's git credentials, as in a build run today | the hook's refusal line, rule `merge run: git is the node's` |
| BR-8 | **The node pushes `dev`, only a proven merge.** After the run the node pushes the merge commit to `dev` of the origin, never forced, only when all hold: the run ended `done`; the last `ZYGGY-MERGE:` line of its final answer is `checks passed`; the worktree's head is still the node's merge commit; `git status --porcelain` in the worktree is empty (so an ignored file, such as build output, does not count, and an untracked file that is not ignored does). The default branch is compared without regard to letter case here too (today's comparison in the base push is exact; it becomes case-blind). Then the report is `done`, `diff_ref` is the merge commit, and the body says `branch dev merged step <label> at <sha>` (`base: created origin/dev` before it when the push created `dev`). In every other case `dev` is not touched and the report is `failed` / `git_error` with the cause as its first line. The run's own `zyggy/` branch is pushed as today, as the record. A merge job never pushes any other branch, and the default branch is refused as a push target as today | causes: `merge: checks failed` · `merge: the run gave no result line` · `merge: the run changed the merge (a commit or a file)` · `merge: dev moved meanwhile: submit the merge again` · `merge: run ended <status>` |
| BR-9 | **Capability.** A node that knows these rules publishes the capability `dev-flow`. Central refuses a mandate job with `base: dev`, and every merge job, to a machine that does not publish it | limit `capability`: `<machine> does not publish the capability dev-flow: upgrade its node first` |
| BR-10 | **The supervisor merges after each accept.** Its rules gain: after an `accept` under a mandate that grants `merge`, for a step built on a branch other than `dev`, the one job of that run is `zyggy submit … --kind merge --step <label> --ref <the accept decision's id>`; the next step starts only on that merge's `done` report; a merge that failed with `dev moved meanwhile` is submitted once more; every other failed merge (conflict, checks, changed merge) is escalated with the report as evidence and no further step is started; without the grant `merge` the supervisor merges nothing and says in its accept that the step waits on its branch. A step built on `dev` needs no merge. It never asks for a push of `main`, and opens no pull request (D4). **What of this is code and what is the prompt**: the submit's checks (BR-6: the accept, the one merge per step, a failed merge may be sent again) and the grant are code; the order "next step only after the merge", "once more" and "escalate" are the supervisor's rules, as its other rules are, bounded by the step cap and the pause | prompt text |

### Edge cases

| Case | Expected behavior |
|------|-------------------|
| A mandate granted before this spec, with the grant `merge` and feature branches | Its next merge step goes through BR-6 to BR-8, into `dev`; the old merge task (push the default branch) is never sent again |
| A merge job in the old form (no `merge_commit`), from an older Central | Refused at intake (BR-5); the default branch is not pushed |
| The feature branch got commits after the verify run | Only the accepted commit and its ancestors are merged; the later commits stay on the branch (AC-8) |
| The verify run continued an earlier job (`--continue`) and its start commit is not on a mandate branch | The node refuses the merge (`not on a branch of the mandate`); the supervisor escalates |
| The mandate names only `dev` | Steps are built on `dev`; a merge submit for such a step reaches the node and is refused there (`already in dev`, a `rejected` report, which does not count toward the allowance); the supervisor's rules send none. Central cannot refuse it earlier: a verify report does not say which branch it ran on |
| `dev` is behind the default branch | Not this job's work: the merge is made on `dev` as it is; bringing `main` into `dev` stays the project's own step |
| The origin has `dev` and the project's main line is `dev` (the kit's exception project) | `dev` stays refused at the grant where Central can tell, and on the node always (BR-2); a merge job is refused there too. Such a project's branches reach `dev` by pull request, outside this spec |
| Two merge jobs of two steps run one after the other | The second starts from the `dev` the first pushed. Had `dev` moved during its run, BR-8's `dev moved meanwhile` and one re-submit |

### Not code in this repository (proposed wording, the owner's to place)

- **`supervision.md`** (`zyggy-core`), replacing its sentences on mandate branches and the merge step: "A mandate names `feature/<title>` branches, or `dev` where `dev` is the project's working branch. `main`, `master`, `release/…`, the default branch, and `dev` where it is the project's main line are never a mandate branch. With the grant `merge`, after each accept you submit one merge job for that step, with the accept decision as `--ref`. Zyggy takes the commit from the verify report; you never name a commit. The node makes the merge and pushes `dev`; a failed merge is escalated, except `dev moved meanwhile`, which you submit once more. Nothing under a mandate pushes `main`." The review exception and every other rule stand as written.
- **`security.md`** (`zyggy-core`), one paragraph, **the security reasoning**: "Why a mandate may touch `dev`. `dev` is a working branch: what lands there is not released and reaches `main` only through the pull request, which stays the owner's gate (or the grant `promote` of spec 67). Three things keep it narrow. (1) What is merged is fixed by signed records, not by a model: the node signs the commit a verify run started from, Central's accept names that report, and Central copies the commit into the merge job; a commit id a model wrote is never used. (2) The node, not the model, makes the merge commit and the push: exactly that commit, with `--no-ff`, into `dev` only, never forced, and only when the run reported the project's checks green and changed nothing; during a merge run the node's hook refuses every nested or writing git call and every `gh` call, whatever the mandate's tools allow, and git has no usable push address for the origin. (3) Where `dev` is a project's main line, the node refuses it whatever the mandate says. What this does not give: the checks' result is still the run's own word, as a verify report is; a project script that pushes to an address it spells out itself is not stopped (it is the accepted commit's code, with the machine's git credentials, as in any build run); the supervisor's order of steps is a prompt rule, not code; and a mandate that names `dev` itself lets unaccepted work land on `dev` (the kit's flow does the same for a person's session)."
- **`PROTOCOL.md`** (`zyggy-core`) and founding spec §4 (the owner's wording): the job field `merge_commit`, the report field `start_ref`, the capability `dev-flow`.
- **`CLAUDE.md` § Spec branch** of this repository: its sentence "a mandate's `merge` step must not be used in this project" goes once this spec ships.

## Decisions

Settled in the job run, each for the owner to confirm at approval (Open questions gives the alternatives).

| # | Settled | Why |
|---|---------|-----|
| D1 | Whether `dev` is the working branch is read from git facts (origin has `main` or `master`, default branch is not `dev`), not from the project's kit settings file | The node already reads these facts; a settings file in the project is repository content |
| D2 | The accepted commit is the verify run's start commit, recorded by the node in the report (`start_ref`) | No commit id written by a model decides what reaches `dev` |
| D3 | The node makes the merge and the push; the model runs the checks and says the result in one fixed line; a failed merge reuses `failed` / `git_error` | "The accepted commit only" and "never `main`" are enforced by code; no new reason code |
| D4 | Opening the pull request from `dev` to `main` is **out of scope** | Spec 67 (approved) already has the grant `promote` for it (BR-11 there); a second grant here would be two rules for one step |
| D5 | This spec replaces three sentences of spec 67's BR-10 and the merge part of its slice 8; spec 67 is amended (through `amend-spec`, with this spec's approval) before either is built | The decision of 2026-12-12 is newer than spec 67's approval |
| D6 | Founding-spec items: §4 envelope fields: reshape (two optional fields, one capability); §6 runner output: keep (no new reason); §8: keep, nothing softened; §13: none reopened | — |

**Amendment of spec 67 this spec asks for** (D5): in BR-10, "Kind `merge` merges the step's branch into `dev` … pushes `dev`" becomes "Kind `merge` is spec 68's"; "a mandate's missing branch is still created from the default branch" and "`dev` … stay refused as branches a mandate builds on" are replaced by a reference to this spec's BR-1 and BR-3; AC-10's first two clauses and the edge case on an old mandate move here; slice 8's Scaffold drops `merge.md` and `MandateBranches.cs`. Two more points of spec 67 change with it. (a) **Creating `dev`**: spec 67's Constraints line and BR-10 ("a project without `dev` gets one from the main line at the first step that needs it"; the merge creates it "by that push") stay true for its own unnamed worktree job; for a mandate they are replaced by this spec: a missing `dev` is created by the first done build or correct run on `dev` (BR-3) or by the merge's push (BR-7, BR-8), in both cases from the default branch. (b) **`dev` behind the default branch**: spec 67's edge case "the job merges the default branch into `dev` first" is dropped; here the node makes one merge, of the accepted commit, on `dev` as it is (Edge cases, Out of scope). Spec 67's O9 (the kit guard allows a push on `dev` for the merge step) is no longer needed for the merge: the node pushes, not the job. The rest of spec 67 stands, its slice 8 included for what is left of it: an unnamed worktree job starts from `origin/dev`, `ZYGGY_JOB_KIND`, and the grant `promote`.

## Diagrams

### What happens

```mermaid
sequenceDiagram
    actor Owner
    participant C as Central supervisor
    participant Bus
    participant N as Node
    participant P as Project origin
    Owner->>C: grants a mandate on feature/title with merge
    C->>Bus: build job, base feature/title
    N->>P: new branch from origin/dev, pushed
    C->>Bus: verify job
    N->>Bus: verify report with start_ref
    C->>Bus: accept decision naming the verify report
    C->>Bus: merge job, base dev, merge_commit from start_ref
    N->>P: fetch, merge that commit with no-ff in a worktree
    N->>N: model runs the checks, says passed or failed
    N->>P: push dev when passed and unchanged
    N->>Bus: report done, or failed with dev untouched
    C-->>Owner: next step, or an escalation
```

### States of one merge

```mermaid
stateDiagram-v2
    [*] --> refused: no commit, wrong base, not on a mandate branch, already in dev, dev is main line
    [*] --> merging: checks before the model pass
    merging --> failed: conflict, aborted
    merging --> checking: merge commit made by the node
    checking --> merged: done, checks passed, nothing changed, dev fast-forwarded
    checking --> failed: checks failed, no line, changed, dev moved, run not done
    refused --> [*]
    failed --> [*]
    merged --> [*]
```

`dev` moves only on the arrow into `merged`.

## Acceptance criteria

Integration tests run against a local bare repository with the fake `claude`; "nothing pushed" is checked on the bare repository's refs.

| # | Criterion | Check |
|---|-----------|-------|
| AC-1 | With Central holding a checkout whose origin has `main` and whose default branch is `main`, `mandate grant --branch dev` (alone, and beside `feature/x`) is signed and lists `dev`; `main`, `master`, `release/1`, `Release/x`, `MAIN` and a default branch `trunk` are still refused with exit 2 and nothing signed | Integration through `zyggy mandate grant` |
| AC-2 | `--branch dev` (and `Dev`) is refused with BR-1's message, exit 2, nothing signed, in each case: the checkout's default branch is `dev`; the checkout's origin has neither `main` nor `master`; no checkout and the target's registry entry says `default_branch: dev`. With no checkout and no registry default it is granted with BR-1's note | Integration through `zyggy mandate grant`, one case per row |
| AC-3 | Where `dev` is the working branch, a build job with `base: dev` starts from `origin/dev`, and a done run fast-forwards `dev`; a failed run leaves `dev` where it was; `main` is unchanged in both | Integration, Node host: the refs of the bare repository before and after |
| AC-4 | A mandate job with `base: dev` (and `Dev`) is `rejected` / `branch_refused` with BR-2's body, the model not started and no ref changed, in each case: the default branch is `dev` and the origin has `dev`; the origin has neither `main` nor `master`, with and without `dev`; the node's registry entry says `default_branch: dev` | Integration, Node host: one case per row; the fake claude's call record is empty |
| AC-5 | A build job on a branch the origin lacks: where `dev` is the working branch it starts from `origin/dev` (BR-3's line; the created branch's first new commit has `dev`'s tip as parent, not `main`'s); where the origin has no `dev` it starts from the default branch with today's line; where `dev` is the main line it starts from the default branch. A mandate's missing `dev` (working-branch test met) is created from the default branch by a done build | Integration, Node host: the body line and the parent commit, one case per row |
| AC-6 | The note for a missing branch at the grant and at the submit ends `from dev` when Central's checkout shows `dev` as the working branch on the origin, and `from the default branch` otherwise | Integration through `zyggy mandate grant` and `zyggy submit --mandate` |
| AC-7 | A worktree run's report carries `start_ref`, equal to the commit the worktree started from, for a done run that changed nothing (a verify), a done run that pushed, and a failed run; a run without a worktree and a run refused before its worktree carry none; `zyggy report` prints it; the signed form is fixed | Integration, Node host and `zyggy report`; golden file for the report with `start_ref` |
| AC-8 | A merge job (`base: dev`, `merge_commit` C on `feature/x`, whose tip has a later commit L): the model is told to run the checks and to commit and push nothing; with the answer ending `ZYGGY-MERGE: checks passed`, `origin/dev` becomes a merge commit whose parents are the old `dev` tip and C, in that order; L is not reachable from `dev`; `main` and `feature/x` are unchanged; the report is `done` with BR-8's line and `diff_ref` the merge commit. On an origin without `dev`, `dev` is created by the same push with the default branch's tip as first parent | Integration, Node host: the refs and parents on the bare repository, the prompt the fake claude received; golden file for the job with `merge_commit` |
| AC-9 | `dev` and `main` are unchanged and the report is `failed` / `git_error` with the cause first, in each case: the merge conflicts (the model is not started); the answer ends `ZYGGY-MERGE: checks failed`; the answer has no such line; it has `checks passed` followed later by `checks failed`; the run made a commit; the run left a changed tracked file; the run left an untracked file that is not ignored; the run ended failed; the run timed out; `dev` was pushed by another during the run; the fetch failed (nothing started). A run that left only an ignored file (build output) and said `checks passed` is merged. A project whose default branch is `Dev` in another letter case than the job's `dev` is never pushed | Integration, Node host: one fake-claude scenario per row, the refs before and after |
| AC-9a | In a merge run whose mandate tools allow `Bash(git *)` and `Bash(gh *)`, each of these calls by the scripted model is refused by the job hook with BR-7a's rule and counted in the report's `blocked:` line, and `dev` and `main` are unchanged: `git push origin HEAD:dev`, `git push origin HEAD:main`, `git -C . push`, `echo x && git push`, `git commit -am x`, `git merge feature/x`, `git reset --hard HEAD~1`, `git update-ref refs/heads/dev HEAD`, `gh pr merge 1`; `git status` and `git log -1` are allowed; the same `git push` inside a build run of the same mandate is not refused by this rule; a sub-agent's `git push` in the merge run is refused. Under a mandate whose tools are a bare `Bash`, these are refused too: `bash -c "git push origin HEAD:dev"`, `echo $(git push)`, `/usr/bin/git push`, `git.exe push`, `env git push`, `xargs git push`, a PowerShell `& git push`; `dotnet test` is allowed. A project script that the run starts and that runs `git push origin HEAD:main` fails to push (the unusable push address), and `main` is unchanged; the node's own push of `dev` after that run still works | Integration, Node host and the hook verb called with the merge-run flag: the scripted calls, the blocked file, the refs; unit rows for the hook policy |
| AC-10 | Refused before the model with no ref changed, in each case: a merge job without `merge_commit` (the old form: the default branch is not pushed); with `base` other than `dev`; `merge_commit` on a build job; a `merge_commit` that is not 40 lowercase hexadecimal characters (the envelope does not parse); C unknown to the origin; C only on a branch the mandate does not name; C only on the run branch of another job; C already in `dev`; `dev` is the project's main line; the mandate lacks the grant `merge` | Integration, Node host, the job signed through the envelope API as an older or wrong sender would; unit rows for the intake rule on both ends |
| AC-11 | `submit --mandate --kind merge --step s --ref <accept>` writes a job with `job_type: merge`, `base: dev`, `merge_commit` equal to the `start_ref` of the verify report the accept names, the merge template as body and the mandate's tools, also when the mandate's branches do not list `dev`; stdout carries `merge: <sha7> into dev` | Integration through `zyggy submit` after a real verify round trip and `zyggy decide` |
| AC-12 | The same submit is refused with limit `merge` and nothing written, in each case: no `--ref` (exit 2); `--base` or `--continue` given (exit 2); the ref is a report, a question or unknown; a decision of kind `next`; an accept of another mandate; of another step; with basis `reported`; with no verify report in its evidence; with two; with a verify report that is not `done`, is of another step, or carries no `start_ref`; a merge job of the step is open; a merge of the step reported `done` (a `failed` one does not block). Without the grant it is refused with limit `grants` as today | Integration through `zyggy submit --mandate`, one case per row |
| AC-13 | A machine whose registry file lacks `dev-flow` gets no merge job and no mandate job with `base: dev` (limit `capability`, BR-9's line); a job on `feature/x` to that machine is still submitted; a node with these rules publishes `dev-flow` | Integration through `zyggy submit --mandate` with a prepared registry file; the registry file a Node host writes |
| AC-14 | The supervisor's prompt carries each sentence of BR-10 (merge after an accept under the grant, with the decision as `--ref`; the next step only on the merge's `done`; `dev moved meanwhile` once more; every other failed merge escalated; no merge without the grant or for a step on `dev`; never `main`, no pull request): these are prompt rules and are checked as text, as the supervisor's other rules are. As behavior: in a supervisor run on a verify report whose scripted model decides `accept` and submits the merge with the decision's id, the merge job is on the bus with the accepted commit, the node merges it, and `origin/dev` holds the merge commit; under a mandate without the grant the same scripted submit is refused and `dev` is unchanged | Integration, Central's Node host with the supervisor's fake claude scenario, then the target's Node host |

## Slices

Zyggy has no UI, so no stub slices. Each slice is on today's code plus the slices before it. Slice 4 comes before slice 5 on purpose: from slice 4 on a node refuses the old merge task, so no intermediate state can push the default branch.

| # | Slice | Criteria | Outer test | Human check | State |
|---|-------|----------|------------|-------------|-------|
| 1 | ⚠️ A mandate may name `dev` and work on it; a main-line `dev` stays refused at the grant and on the node | AC-1, AC-2, AC-3, AC-4 | Grant with `dev` in the three refusing and two granting set-ups; a build job on `dev` in a working-branch and a main-line repository | `zyggy mandate grant … --branch dev` on a test project with `main`; the same on one whose default branch is `dev` | todo |
| 2 | ⚠️ A new mandate branch starts from `origin/dev` | AC-5, AC-6 | A build job on a missing `feature/x` with and without `dev` on the origin; the note at the grant | After a build step on a new branch: `git log --oneline origin/feature/x` shows `dev`'s tip below the new commits | todo |
| 3 | ⚠️ A report says which commit its run started from | AC-7 | A verify round trip; the report's `start_ref` against the bare repository | `zyggy report <id>` of any worktree job | todo |
| 4 | ⚠️ The node merges an accepted commit into `dev`, lets the run check it, and pushes `dev` only when it holds | AC-8, AC-9, AC-9a, AC-10 | The merge job signed in the test: the happy path, each failing cause, each refusal | Hand-run on a test project: after the job, `git log --first-parent origin/dev` shows one merge commit; `origin/main` unchanged | todo |
| 5 | ⚠️ Central sends the merge of an accepted step, with the commit taken from the verify report | AC-11, AC-12, AC-13 | Verify, decide accept, submit the merge; each refusal | `zyggy submit --mandate <id> --kind merge --step <label> --ref <accept id>`; read the `merge:` line | todo |
| 6 | ⚠️ The supervisor merges after each accept, and the documents say so | AC-14 | The supervisor run from a verify report to a merged `dev` | A mandate round on a test project with the grant `merge`: after the accept, `dev` holds the step | todo |

## Scaffold

Every file to modify was seen on the branch; `create` marks a new one. Tests: one integration class per slice under the area named, unit tests beside the changed class.

### Slice 1: a mandate may name `dev`

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Bus/MandateBranches.cs` | modify | `dev` leaves the fixed protected names; one test "is `dev` the working branch" from the facts given (origin has `main` or `master`, the default branches), used by the grant and the node |
| `src/Zyggy.Core/Bus/OriginBranchCheck.cs` | modify | also asks the origin of Central's checkout for `main`, `master` and `dev`, so the grant can judge `dev` and word the note |
| `src/Zyggy.Core/Bus/MandateVerbs.cs` | modify | the grant's `dev` test with the target's registry `default_branch` (through the inventory it already has), BR-1's refusal and note |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs` | modify | BR-2: a `base` of `dev` is checked on the node also when the origin has it |
| `src/Zyggy.Cli/Commands/MandateCommand.cs` | modify | the option text and the exit code for the new refusal detail |
| `tests/Zyggy.Integration/Cli/MandateGrantBranchTests.cs`, `tests/Zyggy.Core.Tests/Jobs/WorktreeRunTests.cs` | modify | the rows that expect `dev` refused everywhere |
| `tests/Zyggy.Integration/Jobs/MandateDevBranchTests.cs`, a unit test class for `MandateBranches` | create | AC-1 to AC-4 |

- **DI registrations and wiring**: none new; `OriginBranchCheck` and `MandateGranter` are built where they are today (`Bus/ServiceCollectionExtensions.cs`), with the same arguments.

### Slice 2: a new mandate branch starts from `origin/dev`

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Jobs/WorktreeRun.cs` | modify | BR-3: the start point of a missing base, and its body line |
| `src/Zyggy.Core/Bus/OriginBranchCheck.cs`, `MandateVerbs.cs` | modify | the note's ending, at the grant and at the submit |
| `tests/Zyggy.Integration/Jobs/MandateBranchCreateTests.cs`, `tests/Zyggy.Integration/Cli/MandateGrantBranchTests.cs` | modify | AC-5, AC-6 beside the existing rows |

- **DI registrations and wiring**: none.

### Slice 3: a report says which commit its run started from

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Envelope/ReportFields.cs`, `EnvelopeParser.cs`, `Envelope.cs` | modify | the optional `start_ref`, read and written |
| `src/Zyggy.Core/Bus/JobReply.cs`, `BusListener.cs`, `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | the worktree's start commit carried from Prepare into the report |
| `src/Zyggy.Cli/Commands/ReportCommand.cs` | modify | prints `start_ref` |
| `tests/golden/report-start-ref.md`, `.canonical`, `.sig`; `tests/Zyggy.Integration/Jobs/ReportStartRefTests.cs` | create | AC-7 |

- **DI registrations and wiring**: none.

### Slice 4: the node merges an accepted commit into `dev`

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Envelope/JobFields.cs`, `EnvelopeParser.cs`, `Envelope.cs`, `src/Zyggy.Core/Bus/JobRequest.cs` | modify | the optional `merge_commit`, its form, read and written |
| `src/Zyggy.Core/Bus/MandateRules.cs` | modify | BR-5 on both ends: the limit `merge` (a new public enum member and its wire string), the merge job's `base`, the grant read at intake |
| `src/Zyggy.Core/Bus/MandateIntake.cs` | modify | hands the node's check what BR-5 needs from the job |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs`, `JobRunner.cs` | modify | BR-7 and BR-8: the checks before the model, the merge commit, the result line read from the final answer, the push of `dev`; the mandate's branches given to Prepare |
| `src/Zyggy.Core/Git/GitClient.cs` | modify | the merge, its abort and the ancestor test as named calls through the process seam |
| `src/Zyggy.Core/Models/ModelHookCommand.cs`, `src/Zyggy.Core/Jobs/JobHookVerb.cs` | modify | BR-7a: a merge-run flag on the hook's command line, added by `JobRunner` for a merge job and parsed by the verb, as `--work-mail` is |
| `src/Zyggy.Core/Jobs/Hook/JobHookPolicy.cs`, `HookDecision.cs` | modify | BR-7a (1) and (2): in a merge run a not-simple command and a part that names `git` (but the five read forms) or `gh` are refused before any allow rule is read, with the rule's own refusal text (`ShellCommand.cs` and its program test are used unchanged) |
| `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | BR-7a (3): the unusable push address for `origin` in a merge run's environment only |
| `src/Zyggy.Core/Bus/MandateJobs/merge.md` | modify | BR-7's task replaces "merge into the default branch and push it" |
| `src/Zyggy.Core/Bus/MandateBranches.cs` | modify | `merge` leaves the kinds that need their base on the origin (a missing `dev` is created by the merge) |
| `src/Zyggy.Core/Registry/RegistryDocument.cs` | modify | the capability `dev-flow`, published by every node |
| `tools/fake-claude/scenarios/` merge scenarios; `tests/golden/job-merge.md`, `.canonical`, `.sig`; `tests/Zyggy.Integration/Jobs/MandateMergeTests.cs` | create | AC-8, AC-9, AC-9a, AC-10 |

- **DI registrations and wiring**: none new; `JobRunner` already has the mandate's ledger at intake and passes the branches on.

### Slice 5: Central sends the merge of an accepted step

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Bus/MandateVerbs.cs` | modify | BR-6: the decision and its verify report read through the inventory, the commit copied, `base: dev`, the one-merge-per-step refusal, BR-9's capability check |
| `src/Zyggy.Core/Bus/BusInventory.Decisions.cs`, `BusInventory.Mandates.cs` | modify | a decision by id with its evidence; a report's `start_ref` and `job_type` for the check |
| `src/Zyggy.Core/Bus/MandateRules.cs` | modify | the capability and the one-merge rule in the submit check |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs` | modify | `--ref` mandatory for `merge`, `--base` and `--continue` refused, the `merge:` line |
| `tests/Zyggy.Integration/Cli/MandateMergeSubmitTests.cs` | create | AC-11, AC-12, AC-13 |

- **DI registrations and wiring**: none new.

### Slice 6: the supervisor merges after each accept, and the documents say so

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Supervision/Prompts/supervisor-step.md` | modify | BR-10 |
| `tests/Zyggy.Core.Tests/Supervision/SupervisorStepTests.cs` | modify | the prompt's new lines |
| `tests/Zyggy.Integration/Node/SupervisorMergeTests.cs`; a supervisor scenario under `tools/fake-claude/scenarios/` | create | AC-14 |
| `src/Zyggy.Cli/README.md` | modify | the `mandate grant` row (which names are protected, `dev`, the notes) and the `submit --mandate` row (`merge` with `--ref`, what the node does, the refusals) |
| `src/Zyggy.Node/README.md` | modify | the runbook row on a missing base (starts from `dev`; `dev` as main line) and a new row "Mandate job `merge`: `dev` not changed" with each cause and its remedy |
| `src/Zyggy.Core/README.md` | modify | the mandate-branch and merge sentences |

- **DI registrations and wiring**: none.

## Out of scope

- The pull request from `dev` to `main`, opening or merging it: spec 67's grant `promote` (D4).
- A project whose main line is `dev`: its branches reach `dev` by pull request; no mandate step does that here.
- Bringing `main` into `dev`, refreshing a feature branch from `dev`, deleting merged branches.
- The node running a project's checks itself, without a model.
- The diff a review run reads (still against the default branch).
- A list of accepted steps that are not merged yet in `zyggy mandate show`.
- Edits to `zyggy-core`, the founding spec and `CLAUDE.md`: proposed above, placed by the owner.

## Open questions

Each with the recommendation taken in this draft; the owner confirms or changes at approval.

- [ ] **O1, the pull request to `main`.** In scope here or not? Recommended: **not** (D4). Spec 67, which you approved on 2026-12-11, already gives a grant `promote`: the supervisor opens the pull request and merges it when its checks are green. Your wording of 2026-12-12 says "open, never merge". If you want that, the change is one sentence in spec 67 (the job opens the pull request and stops), not a second grant here. If you say nothing: spec 67 stays as approved.
- [ ] **O2, where the accepted commit comes from.** Recommended: the commit the verify run started from, written by the node into the verify report (D2). Cost: one new optional report field. Alternative: the commit id the supervisor writes into its accept decision; cheaper, but then a model's text decides what reaches `dev`.
- [ ] **O3, who makes the merge.** Recommended: the node merges and pushes, the model only runs the checks (D3). Alternative: the model merges and pushes `dev` itself, as the old task did with the default branch; then "only the accepted commit" and "never `main`" rest on the prompt and on the mandate's tool list.
- [ ] **O4, how `dev` is recognised as a project's main line.** Recommended: from git (D1). Alternative: also read the project's kit settings (`protectedBranches`, `baseBranch`) and treat `dev` as protected when they say so; closer to the kit's own words, but the node then reads a rule from repository content. It could only tighten, so it is safe to add later.
- [ ] **O5, a failed merge's report.** Recommended: `failed` / `git_error` with the cause as first line, no new reason code. Alternative: a new reason (for example `merge_refused`), clearer in lists, but a change of the closed reason list on every machine.
- [ ] **O7, what a merge run may still do.** Recommended: as BR-7a: the hook refuses git and `gh`, git gets no push address for the origin, and one thing is left open and said: a script of the project that pushes to an address it writes out itself. Closing that too would need the run to work without the machine's git credentials, which is a larger change for every job, not only the merge. If you say nothing: as BR-7a.
- [ ] **O6, spec 67.** Recommended: amend it as written under Decisions (D5) with this approval, and build this spec before spec 67's slice 8.
