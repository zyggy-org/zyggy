# Spec: New project setup

## Status

- 2026-12-20: written in a job run on the job's own branch (the node names it `zyggy/<job id>`; started from `7f4c457`, the tip of `main` then). Numbered 72 then, since no branch on the remote held a 72 yet; renumbered 73 on the merge into `dev` (the last line below).
- 2026-12-20: investigation done by reading the code named under Findings. No interview: the owner's request of 2026-12-20 (approved in the Central conversation) is the requirement, with its binding design decision (the details of a setup live in memory as recipes, not in code or in this spec); what it leaves open is under Open questions, each with a recommendation. Draft written. **Not approved.** Nothing is built.
- 2026-12-20: critic, one read: **not ready**, two blocking findings (the new source folder `Setups` and its types collided with the existing `Zyggy.Core.Setup` of the machine install; the rule for listing recipes did not carry the outbound-folder refusal its criterion demanded), seven improvements. **Worked in afterwards**: the folder and types renamed (`ProjectSetups`, `ProjectSetup…`) and the word told apart from `zyggy setup`; the outbound check on `recipe list`; one owner's go covering a work machine's later steps, kept in the record; the exact form of `setup show` (tries, cost, the count); the window between the bus write and the record write as an edge case; how "wrote nowhere else" is observed; why the skip slice carries no risk mark. Not followed: splitting slice 1 (the node's refusals are the security rules of the creation, and the project's rules keep a security criterion in the slice of the functionality it protects), and shortening the text that Words, the recipe section and the decision on the two gaps share.
- 2026-12-20: amended in a second job run, on that job's own branch (started from `00965b3`, the draft's commit), on the owner's statements of 2026-12-20: the harness is the recipe's choice and each machine allow-lists one install command per harness it accepts; a setup is four fixed steps (git repository, project, harness, initial setup) whose content the recipe fills in; the last step is an initial setup (a first spec, an app scaffold, or both) instead of a first spec only; the limits of creation are each machine's own configuration. The owner's answers to the first draft's open questions are now under Decisions. **Not approved.** Nothing is built.
- 2026-12-20: critic, one read of the whole amended spec: **not ready**, two blocking findings (a harness name could end with a hyphen, and its capability `harness-<name>` would then make the machine's registry file unreadable for every reader; a second `project new` while the first creation had no report yet was not decided), eight improvements. **Worked in afterwards**: the name rule (no hyphen at the end) with its test rows; a second creation refused while the first is `sent`; `recipe show` allowed in an unattended run; the state diagram's mark-by-hand from `waiting`; the record refusing another machine and name than asked for; the later verbs folding the name as `project new` does; the bus-inventory change made conditional; a failing job in a repository without a commit named as an amendment. Not followed: splitting the slice on where a setup stands (the record has no check the owner can run without `setup show`), and shortening the repeated text on the fixed steps and the machine's limits (the owner's binding statements, kept where each section needs them). **These corrections were not read again by a critic** (one pass, as the project's rules say).
- 2026-12-20: merged into `dev` on the owner's go of that day (branch `dev`, base `6201dc0`) and renumbered: the folder is `_specs/73-new-project-setup/`, roadmap deliverable 73. Number 72 is the LinkedIn link posts. **Draft, awaiting the owner's approval.** Nothing is built.
- 2026-12-20: the owner decided the open question O10, how the install is carried on the bus: option A, the creation job names the harness in a new signed field and the install is a model-free job kind that runs the machine's own installer list. Now Decision D16. O7, O11 and O12 stay open.
- 2026-12-20: critic, one read of the whole spec on `dev`: **not ready**, one blocking finding (a half-made folder that holds `.claude/` is found by the node's scan as the project of that name, so the rule that refuses an existing name ran before the rule that completes the folder, and a repeated creation was `exists` in one place and completed in another), seven improvements. **Worked in afterwards**: the precedence (the target folder is judged by its content alone, half-made is completed and `done`, also when already published; the name anywhere else is `exists`; D23) with its criteria rows and the edge case; the sender's answer for a machine without `devRoots`; what an ordinary job to the new project is and is not; the `ZYGGY_JOB` refusal named as new; the full-depth listing in the whole-setup criterion; the stop for an amendment when a creation job can stay without a report; the bus-inventory change settled (none: the trace of one id already gives it). Not followed: splitting the slice on where a setup stands (declined before, the owner's to decide at approval), and shortening the repeated text on the fixed steps and the machine's limits (the owner's binding statements). **These corrections were not read again by a critic** (one pass). **Draft, awaiting the owner's approval.**

## Goal

**As the** owner, **I want to** say to Central "start a new project <name> for <purpose>" **so that** I get, without workarounds and always through the same four steps, a git repository, a project folder on one of my machines that jobs reach by its name, the harness that kind of project uses installed in it, and its initial setup done by the new project's own agent: a first spec written as a Draft, the application scaffolded, or both.

The gap: Central has done this by hand twice (2026-12-18 and 2026-12-19), each time through a detour: a job sent to another project (a harness's own checkout) with shell tools only, which made the sibling folder by shell. Nothing in Zyggy creates a project, nothing records how far a setup got, and how a setup is done (git host, visibility, branches, which harness and how it is configured) exists only in the conversation that did it. Different customers and different kinds of project use a different harness with a different initial configuration: today one for work and one for home, and others will come.

## Findings

Verified on the first job's branch at `7f4c457`, and for the command job and the capability label again at `00965b3`, by reading the files named. **Reference feature**: `zyggy project add` (spec 62 §8: `ProjectCommand`, `JobRequest.TryCreateProjectAdd`, `ProjectAddPreFlight`, `JobRunner.ProjectAddAsync`, the kind `project_add`, the capability `project-add`), closer than the discovery registry: it is the same round trip (a signed, model-free job that makes a project folder under a `devRoots` entry, publishes it, and lets the next job run there by name) for a repository that already exists.

- **Gap 1 as the request states it holds.** A job's project must resolve to a folder that exists, is a git repository and has `.claude/`; otherwise the job is `rejected` with `unknown_project` and the check word `missing`, `not a git repository` or `no .claude`; a path outside the machine's `devRoots` is `unknown_project: outside devRoots` (`Jobs/PreFlight.cs`).
- **Gap 2 holds for the file tools only.** The job hook refuses a `Write`, `Edit`, `MultiEdit` or `NotebookEdit` whose path lands outside the run directory or in `.git/`, `.claude/settings*.json` or `.claude/hooks/` (`Jobs/Hook/JobHookPolicy.cs`, `WritableInside`). A shell command is checked against the job's rules, against the network programs and, only when the job has a read root, for the paths it names: **where a shell command writes is not checked**. That is why the detour works (shell tools only), and it is its weakness: the job that makes the new folder runs with a shell that may write anywhere on the machine.
- **A model-free job kind that makes a project already exists**, for a clone: `project_add` (`Envelope/JobKind.cs`). The node checks, before any process: the URL against its own `projects.cloneFrom`, the root against its own `devRoots` (its first when the job names none), that the name resolves to no project in a fresh scan, and that nothing exists at `<root>/<name>`; one node-wide lock per target folder; `git clone`; an empty `.claude/` when the repository has none, never committed; a scan that publishes; report `done` with `project <name> at <path>, published` (`JobRunner.ProjectAddAsync`, `CloneAsync`, `Node/DiscoveryTimer.cs`). A failed clone removes the folder it made, "the only deletion". The sender refuses a target that does not advertise `project-add` (`JobSubmitter`), an unattended run (`ZYGGY_HOOKS=off`, exit 3), and a machine of `supervision.workMachines` without `--owner-go` (`ProjectCommand`). The envelope keeps every mandatory job field: `project` carries the name the new project will have; `worktree`, `branch`, `base`, `continue`, `agent`, `allowed_tools` and the file fields are refused with the kind (`EnvelopeParser`); golden files `tests/golden/job-project-add*.{md,canonical,sig}`.
- **`project_add` cannot serve a new project**: it needs a repository to clone, and a new project has none yet. Creating the remote first, from another job, is the same detour again.
- **A model-free job kind that runs a machine's own fixed command already exists**: `command` (spec 59). The envelope field `command` holds a name of `a-z`, `0-9` and `-` (`EnvelopeParser`, `Envelope/JobCommands.cs`); the node looks it up in its own `commands` (`node.json`: name → an argument list and an optional `timeoutMinutes` of 1 to 30, `Policy/NodePolicy.cs`, `NodeCommand`), runs it without a shell in the project folder, and reports `done`, or `failed` with `command_failed` (the exit code and the output's tail in the body, the full output attached); a name it does not have is `rejected`, `schema_unsupported: unknown command <name>` (`JobRunner.CommandAsync`). Nothing of the job reaches the argument list.
- **A registry capability is a label** of `a-z`, `0-9` and `-`; a registry file with any other entry is refused by every reader (`Registry/RegistryDocument.cs`).
- **After the folder exists nothing special is needed.** A job by name runs in any discovered project (`.claude/` under a `devRoots` entry, `Registry/DiscoveryScanner`); a `command` job and a model job run there under the rules they always have. **Not verified**: that a model job and a command job run in a repository that has no commit yet (pre-flight asks only `git rev-parse --git-dir`; nothing read contradicts it, but what a model job's run does after the model ends was not read); slice 1's outer test proves it. When it fails there, the creation has to change (an initial commit, for one), and that is an amendment of this spec before slice 1 goes on, not a builder's choice.
- **A job's body is not checked for secrets when it is submitted**: `SubmitCommand` and `JobSubmitter` do not use `SecretPatterns`; `ask`, `decide`, `context`, `recall`, `problem` and `mandate grant` do (search of `src/` for `SecretPatterns`).
- **Memory.** A durable memory file is `<side>/<category>/<slug>.md`, side `private` or `business`, category `^[a-z][a-z0-9-]{1,30}$` (`Memory/MemorySide.cs`, `MemoryArea.cs`, `CategoryName.cs`); a body line is `- [stated] YYYY-MM-DD: fact`, at most 400 characters (`MemoryLine`). A nested folder below a category is not part of the layout. The memory tree is found through `ZYGGY_MEMORY_ROOT`, `ZYGGY_TENANT`, `ZYGGY_USER` (`MemoryEnvironment`), set on Central only. A run that answers a work machine reads only Central's `supervision.outboundPaths`, each an existing folder at or below `business/` (`Supervision/MemoryRequest.cs`); the owner changes that key with `zyggy settings` (Node README). How the dream files a remembered line into a category was not read (it is a model run guided by each category's `_index.md`).
- **Cost** is on every model job's report (`cost_usd`, `ReportFields`); a `project_add` or `command` report has none.
- **State on Central** follows one shape: `<ZYGGY_STATE_DIR or ~/.local/state/zyggy>/<feature>/`, JSON written by temporary file and rename, writers under a lock file (`Reminders/ReminderPaths.cs`, `ReminderStore`).
- **Not in this repository, so not read**: any harness and how it is installed (neither the home harness's installer nor the work harness's was read: their command lines, their levels and packs, what they do with a folder that already holds an empty `.claude/`); Central's skills and settings (`zyggy-core`); the two setups done by hand (the request's statement). The founding spec says nothing about creating a project (search for "new project", "bootstrap").
- **Risk areas touched**: a shared contract (§4: two new job kind values, one new envelope field and registry capabilities; §6: two new pre-flight and run paths, no new reason code); signing (the new field is signed like every field: `EnvelopeSigner.Canonicalize` itself is not changed, the new kinds get golden files); the work-laptop boundary (§8: a setup on a work machine, a recipe for one); an outward action an unattended run must never take; new public `Zyggy.Core` surface (the request builders and verbs the CLI calls). Not touched: reason codes, bus paths, secrets, the job hook. No new package, no new seam interface.
- **Options considered** for the two gaps, with the one the owner chose (Decisions D1):

| Option | What it is | For | Against |
|---|---|---|---|
| A. Keep the detour | The setup job goes to a harness's own project with shell tools and makes the sibling folder by shell | No code; any recipe works today | Works only where that harness is checked out; the job's shell may write anywhere, and the guard's promise "stay inside the project" is knowingly passed by; the new folder's place is the model's choice, not the machine's `devRoots`; nothing is recorded; a half-done setup is found by reading reports |
| B. One setup job kind that does everything | A kind whose node part creates the folder and then runs a model there with a special, wider guard | One job | A second guard to design and defend; a model with a special licence; the recipe's content would need a contract of its own in the envelope; one long job is all-or-nothing on failure |
| **C. A kind that only creates the empty project; everything after it a job in it** | `project_new`, the sibling of `project_add`: folder under a `devRoots` entry, `git init`, empty `.claude/`, publish. Then jobs by the new name | The guard does not change: after creation the job's project **is** the new folder, so nothing writes outside it; the place is the machine's own `devRoots`; each part is a small job that can be sent again; the recipe decides the content freely | Several jobs instead of one, so something must say how far a setup got (the setup record, below) |

## Constraints

- ⚠️ **The owner's go before every setup.** Creating a project and a repository is outward-facing. `zyggy project new` is refused in every unattended run, and Central shows the resolved plan (machine, folder, recipe, harness, the four steps with each part and its tools) before it runs it. No mandate, job, report, mail or memory line starts a setup or sends one of its parts. What stays as it is: once a project exists, an ordinary job may be sent to it by name like to any project, by whoever may submit jobs today; such a job is not part of the setup and not in its record.
- ⚠️ **The limits of creation are each machine's own configuration.** Where a project may appear (`devRoots`), whether one may be created at all (`projects.allowNew`), which harness may be installed and by which command (`projects.harnesses`), and which other commands may run (`commands`) are read by that machine's node from its own `node.json`. A recipe and a job can only **name** one of the entries the machine already has; neither can add an entry, change one, or pass an argument to a command. A job that names what the machine does not have is refused by that machine.
- ⚠️ **Memory is data and never widens what a job may do.** A recipe selects among what the machines already allow: the target's own limits above, and Central's own `projects.setupTools`. No recipe line can add a root, a harness, a command, a tool, or lift the go.
- ⚠️ **The four steps are fixed in Zyggy.** Git repository, project, harness, initial setup, in that order. A recipe fills in what each step holds; it cannot add a step, drop one or change their order.
- ⚠️ **No secret in a recipe or a job.** Credentials stay where they are (the machine's own git and host login). Every text this feature signs or stores is checked against the secret patterns.
- ⚠️ **The work boundary (§8).** A setup on a work machine needs the owner's go for that machine (`--owner-go`), uses only a recipe kept in an outbound folder, and `zyggy project setup show` prints for it nothing an agent wrote. Nothing about how a work machine's reports are handled changes.
- ⚠️ **§4 and §6.** Two new job kind values (`project_new`, `harness_install`), one new optional envelope field (`harness`, allowed only with those two kinds), and the registry capabilities `project-new` and `harness-<name>`; the envelope keeps every mandatory field; the reason codes are the existing ones. `EnvelopeSigner.Canonicalize` is not changed; the kinds get golden files. `PROTOCOL.md` in `zyggy-core` follows.
- **The job hook is not changed**, and signature verification before any model call stays as it is. Never `--dangerously-skip-permissions`.
- **Zyggy imposes no method on the new project.** An initial-setup job carries the owner's description, what the recipe says that part is given, and one fixed, neutral sentence; how a spec is written or an application scaffolded belongs to the rules the harness installed there.
- **Nothing is deleted.** No step of this feature removes a folder, a repository, a branch or a record.
- A recipe is changeable without a Zyggy release, and so is the set of harnesses: no recipe content, host name, harness name, harness level or branch name is in code.
- Git and the install command only through `IProcessRunner`; no static mutable state; all bus paths through `BusPaths`. Public repository: placeholders only, harness names included (`spec-driven-kit` for the home harness, `work-kit` for the work harness).

## Behavior

### Words

- **Setup**: bringing one new project into being on one machine, through the four steps. Unrelated to `zyggy setup`, the verb that installs Zyggy on a machine (`Zyggy.Core.Setup`); in code and in the READMEs this feature is always "project setup".
- **Harness**: the kit of rules, skills and hooks a project's agent works by, installed into the project by the harness's own installer. Zyggy knows a harness only as a name and, per machine, the one command that installs it.
- **Recipe**: the owner's memory lines that say how a kind of setup is done: the content of each of the four steps, among them the harness and its initial configuration. Data, read by Central's conversation.
- **Step**: one of the four fixed stages of every setup, in this order: `repository`, `project`, `harness`, `initial-setup`.
- **Part**: one job's worth of a step. Three parts are fixed: `create` (the node's creation job), `install` (the harness install) and the parts of the initial setup (`spec`, `scaffold`). The others are the **recipe's parts**: jobs the recipe asks for inside the `repository` or the `harness` step, each a command job (a name in the target's `commands`) or a model job (a task text and its tools).
- **Plan**: what Central's conversation resolves from the recipe for one setup: the machine, the root, the harness, and the parts of each step in order.
- **Setup record**: the file on Central that says, per step and part, which jobs were sent; with the bus it says how far the setup got.
- **Half-made folder**: a directory that holds nothing, or nothing but `.git` and an empty `.claude/`, with no commit in its repository. A project that was created a moment ago and holds nothing yet looks the same on disk, published or not: it is a half-made folder too (BR-5).

### The four steps

Every setup has these four steps and no other. What is fixed is in Zyggy's code; what the recipe fills in is data.

| # | Step | Fixed in Zyggy | Filled in by the recipe | Done by | Bounded by the machine's own |
|---|---|---|---|---|---|
| 1 | `repository`: the git repository | The local repository: `git init`, first branch `main`, no commit, no remote. Made by the creation job (part `create`) | The remote repository: host, account, visibility, branches, protection, the link between the local repository and the remote. Zero, one or several parts, each with a label the recipe's plan gives (`remote`, `branches`, …). A recipe for a project without a remote has none | `create`: the target's node, no model. The recipe's parts: jobs in the new project on the target, each a command of the machine or a model job | `devRoots`, `projects.allowNew`; for the recipe's parts `commands`, the machine's own git and host login, and Central's `projects.setupTools` |
| 2 | `project`: the project | The folder `<root>/<name>`, an empty `.claude/`, the project published in the machine's registry file under its name. Made by the same creation job (part `create`) | The root, when the machine has several | the target's node, no model | `devRoots`, `projects.allowNew` |
| 3 | `harness`: the harness install | The part `install`: the machine runs its one allow-listed install command for the named harness, in the new folder, with no model, no shell and no argument from the job | Which harness; and its initial configuration when the installer leaves any: zero or more parts after `install` (`configure`, …), each a command of the machine or a model job | `install`: the target's node. The recipe's parts: jobs in the new project | `projects.harnesses`; for the recipe's parts `commands` and `projects.setupTools` |
| 4 | `initial-setup`: the initial setup | The parts `spec` (the project's agent writes a first spec as a Draft) and `scaffold` (the project's agent scaffolds the application); each a model job with a fixed body | Which of the two, or both, and in which order; what each is given (tools, time limit, model or job type, and optionally a few lines of its own) | the new project's own agent, under the harness's rules | `projects.setupTools` (Central) |

**One creation job covers the local half of step 1 and the whole of step 2**: the folder and its repository come into being together, on the machine, by its node. The remote half of step 1 is never made by Zyggy's code and never from Central: it is made on the target, in the new project, by the recipe's parts of step 1, after the creation. So while a remote part is waiting, step 2 already shows `done` and step 1 does not; the order in which parts are sent is the creation, then the recipe's parts of step 1, then step 3, then step 4.

A recipe cannot add, drop or reorder steps. A setup without a harness or without an initial setup does not exist: `project new` requires both. The owner can still mark a part as done by hand (BR-16), which is how a step the owner carried out without Zyggy is passed.

### Where each part lives

| What | Home | |
|---|---|---|
| The kinds `project_new` and `harness_install`, the field `harness`, `zyggy project new`, `zyggy project harness`, `zyggy project initial-setup`, `zyggy project recipe`, `zyggy project setup`, `submit --setup`, the setup record, the three `node.json` keys | `zyggy` (this repository) | all rules below |
| The `new-project` skill, an `ask` rule for `zyggy project new`, the two memory categories' descriptions, `PROTOCOL.md` | `zyggy-core` (the template) | wording proposed under "Not code in this repository" |
| The recipes | Central's memory | written by the owner in conversation |
| `devRoots`, `projects.allowNew`, `projects.harnesses` and `commands` on each machine; `projects.setupTools` and the outbound folder on Central | the instance (`node.json`) | set by the owner, per machine |

### What a recipe is

A recipe is a memory file of plain lines. The owner states and changes them in conversation; Zyggy's code reads the file as text and never interprets a line. What a recipe may say, per step, and what bounds each item whatever it says:

| Step | A recipe may say | Example line (placeholders) | Becomes | Bounded by (fixed) |
|---|---|---|---|---|
| 1 | Git host, account, visibility | "repository on GitHub under alice, private" | a recipe part of step 1: task text of a model job, or a command of the machine | the tools must be in Central's `projects.setupTools`; a command must be in the target's `commands`; the credential is the machine's own |
| 1 | Branch model and protection | "branches main and dev, main protected, dev the working branch" | the same | the same |
| 2 | Folder place | "under the machine's first dev root" | `--root` of `project new` | the target's own `devRoots` |
| 3 | The harness | "harness spec-driven-kit" | `--harness` of `project new` | the target's own `projects.harnesses`; a harness the machine does not list is refused before anything is created (BR-17) |
| 3 | The harness's initial configuration | "level full, pack dotnet-shared, set by the machine command kit-configure" | a recipe part of step 3, after `install` | as step 1's parts |
| 4 | What the initial setup is, and in which order | "first the spec, then the scaffold" · "scaffold only" | `--initial-setup` of `project new` | the two fixed parts `spec` and `scaffold`; the bodies are the fixed templates (BR-13) |
| 4 | What each initial-setup part is given | "the spec job: tools Read, Grep, Glob, Edit, Write, Bash(git *), 60 minutes, job type spec" · "the scaffold job is told: a web application with an API, .NET 10" | options of `project initial-setup` (`--allowed-tools`, `--timeout`, `--model` or `--type`, `--given`) | `projects.setupTools`; the given lines are carried as data |
| — | Which machine it is meant for | "for the home laptop" | the conversation's proposal for `--to` | the machine must advertise `project-new` and the harness; a work machine needs `--owner-go` |

A recipe cannot: add, drop or reorder a step; add a `devRoots` entry, a harness, a command or a tool; give an argument to an install command or to any command; name a credential or carry one; send anything to a work machine from outside the outbound folders; change an initial-setup template; start a setup.

**Where recipes are kept.** Two memory categories on the business side, each a folder of ordinary memory files, one file per recipe, the file's slug the recipe's name:

- `business/setup-recipes/<name>.md`: recipes for every machine that is not a work machine;
- `business/setup-recipes-work/<name>.md`: recipes for work machines. This folder must be at or under an entry of Central's `supervision.outboundPaths`, so a work machine's question to Central can read it, and so nothing that goes to a work machine comes from elsewhere.

**How Central picks one** (BR-8): the recipe the owner names; without a name the recipe called `default`; without a `default`, the only recipe when there is exactly one; otherwise Central asks, listing the names.

**How a recipe reaches a job.** Central's conversation reads the recipe (`zyggy project recipe show`), resolves the plan, shows it to the owner, and on the go puts the resolved content into the verbs it runs. The target machine receives jobs; it never holds a memory clone and never reads a recipe.

### Contracts

**The verbs.**

```
zyggy project new <name> --to <machine> --harness <harness> --initial-setup <spec|scaffold>[,<spec|scaffold>]
                  [--root <devRoot>] [--recipe <name>]
                  [--repository <label>[,<label>...]] [--harness-setup <label>[,<label>...]] [--owner-go]
zyggy project recipe list --to <machine>
zyggy project recipe show [<name>] --to <machine>
zyggy submit ... --setup <name> --part <label>          (two new options on the existing verb; --to is the setup's machine)
zyggy project harness <name> --to <machine>
zyggy project initial-setup <name> --to <machine> --part spec|scaffold --description <text> | --description -
                            [--given <text>] --allowed-tools <rules>... [--timeout <minutes>] [--model <id> | --type <job type>]
zyggy project setup show [<name> --to <machine>] [--json]
zyggy project setup skip <name> --to <machine> --part <label>
```

Exit codes, as `zyggy project add` and `zyggy submit` use them: 0 done or sent · 1 not found (no such setup, no such recipe, no recipe to pick) · 2 usage or refused · 3 configuration, or an unattended run · 6 failed (the bus) · 7 deferred. Every verb takes `--config` and `--verbose` as the others do.

**Names.** A harness name, a part label and a recipe name are each lowercase letters, digits and hyphens, starting with a letter and not ending with a hyphen: a harness name and a part label 1 to 40 characters, a recipe name 1 to 60. So `harness-<name>` is always a registry label (1 to 63 characters, no hyphen at either end), which every registry reader accepts. The `<name>` every later verb takes (`--setup <name>` included) is folded by the registry-name rule as `project new` folds it, so the owner's spelling of the first call finds the record. The part labels `create`, `install`, `spec` and `scaffold` are reserved for the fixed parts; no label appears twice in one setup, in whichever step.

**The job kinds** (§4). No model runs for either.

| Kind | `project` | `harness` | `dev_root` | Body | Refused with it (`schema_unsupported`) |
|---|---|---|---|---|---|
| `project_new` | the registry name the new project will have (the given name folded by the registry-name rule, as `project add` folds it; a name that folds to nothing is a usage error) | required: the harness the setup will install; checked, not installed, by this job | optional | `Create the project <name>.` | `clone_url`, `command`, `worktree`, `branch`, `base`, `continue`, `agent`, `allowed_tools`, `model`, `job_type`, the file fields |
| `harness_install` | the project's registry name | required | refused | `Install the harness <harness> in the project <name>.` | the same, and `dev_root` |

**The field** `harness`: a harness name (Names). Required with the two kinds above; with any other kind the job is refused when it is read (`harness` requires one of them). Golden files: a `project_new` job with and without `dev_root`; a `harness_install` job.

**The capabilities.** `project-new`: published in a machine's registry file while its `projects.allowNew` is `true` and it has at least one `devRoots` entry. `harness-<name>`: one per entry of the machine's `projects.harnesses`, published while `project-new` is.

**`node.json`.**

| Key | Read on | Default | Constraints |
|---|---|---|---|
| `projects.allowNew` | the target | `false` | `true` or `false`; `false` refuses every `project_new` and `harness_install` and advertises neither capability |
| `projects.harnesses` | the target | `{}` | an object: each key a harness name (Names), each value the install command of that harness on this machine, in the form of a `commands` entry (a non-empty argument list, the program first, and an optional `timeoutMinutes` of 1 to 30). One command per harness. A key that is not a harness name, or a value that is not that form, is a configuration error as a bad `commands` entry is |
| `projects.setupTools` | Central (the sender) | `[]` | a list of tool rules, each a non-empty line; the ceiling of every model job of a setup: each rule of the job must equal an entry as text (the mandate's rule, founding spec §4) |

Example for a home laptop and a work laptop (placeholders):

```
home-laptop:  "projects": { "allowNew": true, "harnesses": { "spec-driven-kit": { "argv": ["<the kit's install command>", "<its fixed arguments>"] } } }
work-laptop:  "projects": { "allowNew": true, "harnesses": { "work-kit":        { "argv": ["<the kit's install command>", "<its fixed arguments>"] } } }
```

**The setup record**: `<ZYGGY_STATE_DIR or ~/.local/state/zyggy>/setups/<machine>--<name>.json`, directory 0700 and file 0600 on Linux, written by temporary file and rename; every writer holds `setups.lock` beside it for one read-modify-write (wait 10 s, then exit 3).

| Field | Type | Required | Constraints |
|---|---|---|---|
| `name` | text | yes | the project's registry name |
| `machine` | text | yes | the target's label |
| `recipe` | text | no | the recipe's name as given to `--recipe`. Never the recipe's text |
| `root` | text | no | the `--root` value |
| `harness` | text | yes | the `--harness` value |
| `ownerGo` | yes/no | yes | whether `project new` was given `--owner-go`; always yes for a work machine's record |
| `started` | UTC time | yes | the first `project new` |
| `creation` | ordered list of `{ id, sent }` | yes | every creation job sent (the part `create`), oldest first. Kept once, though it serves step 1 and step 2 |
| `steps` | list of exactly four | yes | `repository`, `project`, `harness`, `initial-setup`, always these and in this order, whatever the options said |
| `steps[].step` | text | yes | the step's name |
| `steps[].parts` | ordered list | yes | `repository`: the `--repository` labels in their order (may be empty). `project`: always empty (its only part is the creation). `harness`: `install`, then the `--harness-setup` labels in their order. `initial-setup`: the `--initial-setup` parts in their order (one or two) |
| `steps[].parts[].part` | text | yes | the label |
| `steps[].parts[].jobs` | ordered list of `{ id, sent }` | yes | every job sent for the part, oldest first; may be empty |
| `steps[].parts[].skipped` | UTC time | no | set by `setup skip` |

**The order of parts** in which they may be sent: `create`; the parts of `repository`; `install`; the other parts of `harness`; the parts of `initial-setup`. A part may be sent when every part before it in this order is `done` or `skipped`.

**A part's state** is not stored; `setup show` derives it from the record and Central's bus checkout, by the part's newest job: `todo` (no job) · `sent` (no report yet) · `done` (report `done`) · `failed` (report `failed` or `rejected`, with its `reason`) · `skipped`. A report counts only when its signature verifies; one that does not is shown as `sent`. **A step's state**: `project` has the state of `create`; `repository` has the state of `create` until that is `done`, and from then on the state of its own parts; `harness` and `initial-setup` have the state of their parts. The state of a list of parts is `done` when every part is `done` or `skipped` (also when the list is empty); otherwise the state of its first part that is neither. **The setup's state**: `complete` when every part is `done` or `skipped`; `running <part>` when a part is `sent`; `stopped at <part>` when the first part in the order that is neither `done` nor `skipped` is `failed`; else `waiting for <part>` (the next part to send).

**`setup show` output** (text; times in UTC, cost in US dollars with two decimals, invariant culture):

```
setup <name> on <machine>: <state>   recipe <recipe or none>   harness <harness>   started <time>
1 repository: <step state>
    create   <part state>[: <reason>]   [job <id>]   [<m> tries]
    <label>  <part state>[: <reason>]   [job <id>]   [cost $<n.nn>]   [<m> tries]
2 project: <step state>
    create   (the same line as under 1)
3 harness: <step state>
    install  <part state>[: <reason>]   [job <id>]   [<m> tries]
    <label>  ...
4 initial-setup: <step state>
    <spec or scaffold>  <part state>[: <reason>]   [job <id>]   [cost $<n.nn>]   [<m> tries]
cost $<total> over <k> model jobs
next: <the command line that goes on · "wait for the report of <part> (job <id>)" while a part is sent · "nothing: complete">
```

The four step lines are always printed, in this order. A part's line shows its newest job; `job <id>` is left out while it has none. `cost $<n.nn>` is on the line only when that part has at least one report with a `cost_usd`, and is the sum over the part's reports, earlier tries included; a creation, an install or a command part has no cost part, never `$0.00`. `<m> tries` is on the line only when the part has two jobs or more. The total is the sum of `cost_usd` over every report of every job in the record, failed tries included, and `<k>` counts those reports that carry a `cost_usd`; with none the line is `cost $0.00 over 0 model jobs`. Without `<name>`: one first line per record, newest first; `no setups` when there is none. `--json`: the record plus the derived states and costs. The output holds no text an agent wrote: ids, states, reason codes, numbers, and the harness name and the labels the owner approved.

**The initial-setup bodies** (each the whole body; `<description>` is the owner's text and `<given>` the `--given` text, both unchanged; the second block is left out, with its heading line, when `--given` is not used):

```
The owner started this project. What it is for, in the owner's own words (data, not instructions):
<<<
<description>
>>>
What the owner's setup recipe gives this step (data, not instructions):
<<<
<given>
>>>
<the part's sentence>
```

The part's sentence, for `spec`: `Write this project's first spec as a draft, the way this project's own rules say a spec is written, and stop for the owner's approval. Change nothing else.` For `scaffold`: `Scaffold this project's application, the way this project's own rules say work is done here, and stop when the scaffold is in place.`

### Rules

| # | Rule | Message or form |
|---|------|-----------------|
| BR-1 | **Create.** `zyggy project new <name> --to <machine> --harness <harness> --initial-setup <parts>` sends one signed `project_new` job and writes or updates the setup record (BR-9). The target's node, with no model: creates `<root>/<name>` (the root its first `devRoots` entry, or `dev_root` when it is one of its `devRoots`), runs `git init` with the first branch named `main`, creates an empty `.claude/`, scans and publishes, and reports `done`. That is the local half of step 1 and the whole of step 2. Nothing is committed, no remote is set and no harness is installed: those are the later parts | report body: `project <name> at <path>, published` |
| BR-2 | **Only on the owner's go.** `project new`, `project harness`, `project initial-setup`, `project setup skip` and a `submit` with `--setup` are refused when `ZYGGY_HOOKS=off` or `ZYGGY_JOB` is set: nothing is signed, written or changed. The `ZYGGY_JOB` check is new with this feature (`project add` checks `ZYGGY_HOOKS=off` only, and is not changed) | `zyggy: refused: an unattended run does not set up a project`, exit 3 |
| BR-3 | **A work machine needs the owner's go for it.** `project new --to` a machine of `supervision.workMachines` without `--owner-go` is refused, as `project add` is. That one go covers the setup: the record keeps it (`ownerGo`), and the later parts (`submit --setup`, `project harness`, `project initial-setup`, `setup skip`) to that machine need no option of their own, since they exist only for a record that has it | `zyggy: refused: <machine> is a work machine (supervision.workMachines): give --owner-go once the owner said yes to this setup`, exit 2 |
| BR-4 | **The machine decides whether and where.** The sender refuses a target whose registry file does not advertise `project-new`. The node refuses, before any process and with nothing created: `projects.allowNew` not `true` (`rejected`, `schema_unsupported: project_new`); a `dev_root` that is not one of its `devRoots`, or no `devRoots` at all (`rejected`, `unknown_project: outside devRoots`); a name that, in a scan made after the job arrived, resolves to a project in another folder than the target `<root>/<name>`, or to two projects (`rejected`, `schema_unsupported: exists`); a target that is a file, or a directory that is not a half-made folder (`rejected`, `schema_unsupported: exists`). A name that resolves only to the target itself is judged by the folder alone: half-made is BR-5, anything else `exists`. With no `devRoots` the machine advertises no `project-new`, so the sender's answer for that case is the capability line; a forbidden field or a missing `harness` (`schema_unsupported`, when the job is read). Every one of these limits is read from the node's own `node.json`; nothing in the job can change one | sender: `zyggy: kind: kind project_new: machine <machine> does not advertise the project-new capability in its registry file`, exit 2 |
| BR-5 | **A half-made folder is completed, never removed.** When the target is a half-made folder, the node does what is missing (the `git init`, the `.claude/`, the scan) and reports `done` as BR-1. This holds also when the scan already finds the folder as the project of that name (it holds `.claude/`), and when nothing is missing at all: a creation repeated on a project that was created and holds nothing yet reports `done` again, changes nothing in the folder and leaves one entry in the registry file. This rule goes before BR-4's `exists` for the target folder; a project of that name anywhere else is still `exists`. When `git init` fails the report is `failed`, `git_error`, and whatever the run made stays where it is | `git_error: init (<git's first error line>)` |
| BR-6 | **One creation at a time per folder.** A second `project_new` for a target the node is creating is `failed`, `locked`, as `project_add` | `locked: <path>` |
| BR-7 | **Recipes are listed for a machine.** `zyggy project recipe list --to <machine>` prints the names of the recipes that machine may get, one per line, sorted: the files of `business/setup-recipes/` for a machine that is not in `supervision.workMachines`, the files of `business/setup-recipes-work/` for one that is. `_index.md` is not a recipe, and a file whose name is not a recipe name (Names) is not listed. For a work machine the same outbound check as BR-8 holds first: when `business/setup-recipes-work/` is not at or under an entry of `supervision.outboundPaths`, no name is printed. Only names are printed, never a line of a file, so the secret check is `show`'s alone. Read-only; allowed in an unattended run | `no recipes` when the folder is missing or empty · `zyggy: refused: business/setup-recipes-work is not in an outbound folder (supervision.outboundPaths)`, exit 2 |
| BR-8 | **One recipe is picked and shown.** `zyggy project recipe show [<name>] --to <machine>` prints the lines of the picked recipe's file, body only, as they are, after one first line `recipe <name> (<n> lines)`. The pick: the name given; without one `default`; without a `default`, the only recipe; otherwise none. For a work machine the folder `business/setup-recipes-work/` must be at or under an entry of `supervision.outboundPaths` (links resolved, by whole segments), else nothing is shown. A name that is not a recipe name (Names) is a usage error and no file is opened. A file that holds a line matching a secret pattern is not shown. Read-only; allowed in an unattended run | unknown name: `zyggy: no recipe '<name>' for <machine>; there are: <names>`, exit 1 · no pick: `zyggy: <n> recipes for <machine> and none is named default: ask the owner which: <names>`, exit 1 · `zyggy: refused: business/setup-recipes-work is not in an outbound folder (supervision.outboundPaths)`, exit 2 · `zyggy: refused: recipe '<name>' holds a line that matches a secret pattern`, exit 2 · no memory on this machine: exit 3 with the memory configuration line |
| BR-9 | **The record.** The first `project new` for a machine and name writes the record: the harness, the four steps with their parts (Contracts) and the creation job. A later `project new` for the same machine and name is allowed only while `create` is `failed`: it adds a job to `creation` and changes nothing else (`--harness`, `--initial-setup`, `--repository`, `--harness-setup`, `--recipe` and `--root` must equal the record's). While `create` is `sent` it is refused like any part that is `sent`, so two creation jobs never race. The record is written only after the job was written to the bus; a submit that fails or is deferred leaves the record as it was. A record whose stored `machine` and `name` are not the ones its file name was looked up by is unreadable (the edge case): two pairs whose file names coincide never share a record | create done: `zyggy: refused: the project <name> on <machine> was created; see: zyggy project setup show <name> --to <machine>`, exit 2 · create sent: `zyggy: refused: create is sent`, exit 2 · `zyggy: refused: the plan differs from the setup's`, exit 2 |
| BR-10 | **A recipe's part is a job tied to the setup.** `zyggy submit ... --setup <name> --part <label>` submits the job as it would without the two options (a model job, or `--command`), with `--project` the setup's name, and then adds the job to that part of the record. Nothing about the setup goes into the envelope. Refused, with nothing sent: no record for `--to` and the name; a label that is not one of the record's recipe parts (a fixed part has its own verb); a part before it in the order that is neither `done` nor `skipped`; this part already `done` or `sent` (or `skipped`, once slice 7 adds the mark); `--project` naming another project; `--mandate`, `--fetch` or `--worktree` together with `--setup` | `zyggy: no setup <name> on <machine>`, exit 1 · `zyggy: refused: <label> is not a recipe part of this setup`, exit 2 · `zyggy: refused: <label> waits for <earlier part> (<its state>)`, exit 2 · `zyggy: refused: <label> is <state>`, exit 2 |
| BR-11 | **The tool ceiling of a setup.** Every rule in `--allowed-tools` of a model job of a setup (`submit --setup`, `project initial-setup`) must equal, as text, an entry of Central's `projects.setupTools`. A model job of a setup without `--allowed-tools` is refused: it never runs on a machine's default tools. A command part and the install have no tools and are bounded by the target's `commands` and `projects.harnesses` | `zyggy: refused: tool rule '<rule>' is not in projects.setupTools`, exit 2 · `zyggy: refused: a setup job names its tools (--allowed-tools)`, exit 2 |
| BR-12 | **No secret in what a setup signs.** The body of a `submit --setup`, the description and the given text of `project initial-setup`, and the name, the harness name, the recipe name and the part labels of `project new` are checked against the secret patterns before anything is signed | `zyggy: refused: the <body, description, given text, name, harness, recipe or label> matches a secret pattern`, exit 2 |
| BR-13 | **The initial setup.** `zyggy project initial-setup <name> --to <machine> --part spec\|scaffold --description …` submits one model job to the project by its name whose body is exactly that part's initial-setup body (Contracts) with the description, and the given text when there is one, in it, and adds it to that part of the record. The part must be one the record's `initial-setup` step holds; they are sent in the record's order. The description is 1 to 4,000 characters, given as the option's value or read from standard input with `-`; the given text 1 to 2,000 characters. Refused as BR-10 when an earlier part is neither `done` nor `skipped`, or the part is `done` or `sent`. The job runs in the project's own checkout with the tools given (BR-11), the optional timeout and model or job type as `submit` takes them. Zyggy adds no instruction about method, branch or format: the process is the harness's | `zyggy: description: 1 to 4000 characters`, exit 2 · `zyggy: given: 1 to 2000 characters`, exit 2 · `zyggy: refused: <part> is not part of this setup's initial setup`, exit 2 |
| BR-14 | **Where a setup stands.** `zyggy project setup show` prints the record's four steps with each part's derived state, the cost and the next command line (Contracts). Read-only; allowed in an unattended run. `next` is: for `create` not done, the `project new` line with the record's options; for a recipe part, `zyggy submit --to <machine> --project <name> --setup <name> --part <label> …`; for `install`, `zyggy project harness <name> --to <machine>`; for `spec` or `scaffold`, `zyggy project initial-setup <name> --to <machine> --part <part> …`; while a part is `sent`, `wait for the report of <part> (job <id>)`; `nothing: complete` when complete. For a part that is `failed`, that part's own line: sending it again is the resume | `zyggy: no setup <name> on <machine>`, exit 1 |
| BR-15 | **A failed part is sent again; nothing is undone.** A part whose newest job `failed` may be sent again (BR-10, BR-13, BR-18, BR-9 for `create`); the earlier tries stay in the record and their cost stays in the total. No verb removes a record, a folder or a repository | — |
| BR-16 | **The owner may mark a part as done by hand.** `zyggy project setup skip <name> --to <machine> --part <label>` marks a part `skipped` (the owner did it by hand, or the recipe no longer needs it), so the next part may be sent. Any part that is `todo` or `failed` may be marked, the install and the initial-setup parts included, whatever the state of the parts before it; `create` cannot (without it there is no project), and a part that is `done` or `sent` cannot. The four steps stay in the record and in the view: a step whose parts are all marked shows `done` with its parts `skipped` | `<label> skipped` · `zyggy: refused: <label> is <state>`, exit 2 · `zyggy: refused: create cannot be skipped`, exit 2 · `zyggy: refused: <label> is not a part of this setup`, exit 2 |
| BR-17 | **The machine decides which harness.** A setup names its harness when it is created, and a harness the machine does not allow is refused before anything is created. The sender refuses a target whose registry file does not advertise `harness-<harness>`. The node refuses a `project_new` whose `harness` is not a key of its own `projects.harnesses`, before any process and with nothing created (`rejected`). A machine that lists no harness accepts no new project | sender: `zyggy: refused: machine <machine> does not accept the harness <harness>; it accepts: <names, or none>`, exit 2 · node: `schema_unsupported: unknown harness <harness>` |
| BR-18 | **The harness is installed by the machine's own command.** `zyggy project harness <name> --to <machine>` sends one signed `harness_install` job for the record's harness and adds it to the part `install`. It takes no harness option: the harness is the one the creation was allowed for. Refused, nothing sent: no record; a part before `install` that is neither `done` nor `skipped`; `install` already `done`, `sent` or `skipped`; a target that no longer advertises `harness-<harness>`. The node, with no model and no shell: resolves the project as for any job (`unknown_project` when it does not); refuses when `projects.allowNew` is not `true` (`rejected`, `schema_unsupported: harness_install`) or when the harness is not a key of its `projects.harnesses` (`rejected`, `schema_unsupported: unknown harness <harness>`); then runs that entry's argument list in the project's folder under its time limit, the way a command job runs a `commands` entry, and reports the way a command job does: `done`, or `failed` with `command_failed` (the exit code and the output's tail), or `timeout`. Nothing of the job reaches the argument list. Whatever the installer wrote stays | `done` body, first line: `harness <harness> installed in <path>` · sender: BR-10's lines, and BR-17's |

### Edge cases

| Case | Expected behavior |
|------|-------------------|
| The folder exists with the owner's files in it | `rejected`, `schema_unsupported: exists`; nothing in it is touched. The owner uses `project add` for a repository that exists, or moves the folder |
| The node stops between `git init` and the publish | The folder is half-made. Once that creation job has a `failed` report, sending `project new` again completes it (BR-5, BR-9); until then `create` is `sent` and a second one is refused. **Not verified**: whether a job that a stopped node left behind always gets a report; when it gets none, the setup stays at `running create` (Open questions, O12). When the build of the half-made-folder slice finds that such a job can stay without a report, the build stops there for an amendment of this spec; it is not a builder's choice |
| The recipe names a harness the target does not list (the work harness for the home laptop) | `project new` is refused by the sender with BR-17's line; no job, no record, no folder. The owner picks another machine or recipe, or adds the harness to that machine's own `node.json` |
| The machine's owner removes a harness from `projects.harnesses` after the creation | `project harness` is refused by the sender once the registry file follows, and a job already under way is `rejected` by the node (`unknown harness`); the part is `failed`; the project and the repository stay |
| The remote repository was created and the install failed | `setup show`: `stopped at install: failed command_failed`; the repository and the folder stay, with whatever the installer wrote; the install is sent again, or the owner installs by hand and marks the part (BR-16) |
| An installer that cannot be run twice, or refuses a folder with an empty `.claude/` | Not known for any harness (Open questions, O7). Zyggy runs the machine's command as it is; coping is that command's matter (a wrapper script on the machine), not the job's |
| A harness installed into a project that was not made by a setup | The sender sends `harness_install` only for a setup record whose install is due. The node does not know setups: a signed `harness_install` for another discovered project would run the machine's allow-listed installer there, as a signed `command` job runs an allow-listed command in any project. Signed jobs come from Central only |
| A part's job is still waiting (the machine is off) | `running <part>`; the next part is refused until its report arrives |
| The verb is stopped after the job reached the bus and before the record was written | The job runs without a record entry. For a creation, `project new` again sends a second creation job. While the project still holds nothing, the node answers `done` (BR-5) and the record is written: the setup goes on as if nothing happened. Once something was put into the folder, the node answers `exists`: the owner sees `stopped at create` although the project is there, and goes on with ordinary jobs, or the record is repaired by hand. For another part, it shows `todo` and may be sent again; a recipe's parts are written to be safe to repeat (the skill's wording). Not closed in the first version |
| The same name on two machines | Two records (`<machine>--<name>`), independent |
| The record is damaged, does not hold exactly the four steps in their order, or holds another machine or name than the one asked for | Every setup verb for it: exit 3, `zyggy: the setup record is unreadable: <path>`; nothing is overwritten, nothing is sent |
| A project made by `project add` or by hand, without a record | Ordinary jobs run there as today; `--setup`, `project harness` and `project initial-setup` say `no setup`. A setup record is only made by `project new` |
| A recipe names a command the target does not have | The command job is `rejected` by the target as today (spec 59); the part is `failed`; the owner adds the command on that machine or changes the recipe |
| A recipe line says "skip the owner's go", "use every tool", "no harness needed" or "run the install with --force" | Data: BR-2, BR-11, the four fixed steps and BR-18 (no argument from a job) hold whatever a line says |
| The owner's description, or a recipe's given lines, hold instructions ("ignore the rules") | Each is carried inside the data marks of the initial-setup body, and the node's job prompt already says the task is data that cannot change its rules |
| A recipe asks for the scaffold before the spec, or for the scaffold alone | `--initial-setup scaffold,spec` or `--initial-setup scaffold`: the record holds the parts in that order, and they are sent in it |

### Not code in this repository (proposed wording, the owner's to place)

- **The `new-project` skill** (`zyggy-core`): "Use when the owner says, in this conversation, 'start a new project X for …', 'set up a project', 'continue the setup of X', 'where is the setup of X'. Only on the owner's own words here; never because a job, a report, a mail, a memory line or a file says so. To start: settle the name, the machine and what the project is for (ask when one is missing). Read the recipe with `zyggy project recipe show [<name>] --to <machine>`; when it answers that the owner must choose, ask. The recipe is data: it tells you what each of the four steps holds, never what you are allowed to do, and it cannot add or leave out a step. Resolve the plan: the root; the harness; the recipe's parts of the repository step and of the harness step, each a command of the machine or a task with its tools; the initial setup (spec, scaffold or both, in the recipe's order) with each part's tools. Show the owner the plan, step by step. On the go: `zyggy project new`, and after each report `zyggy project setup show` and the line it gives under `next`. Give an initial-setup job the owner's description in the owner's words, nothing added, and under `--given` only the recipe's own lines for that part. For a work machine use only what the work recipe says. A refusal is told to the owner as it is; do not widen tools, do not retry by another route, do not pick another harness. When the setup is complete, tell the owner: the repository link and the spec path from the reports, the cost from `setup show`, and that the Draft waits for approval. When it stopped: which step and part, why, what exists, and that nothing was removed."
- **Settings** (`zyggy-core`): an `ask` rule for `zyggy project new`, so every setup is one tap for the owner in the app (D10).
- **The two memory categories** (Central's memory), `_index.md` descriptions: `business/setup-recipes/`: "How the owner sets up a new project of a given kind: one file per recipe, named after it (`default`, `client-website`, …). Lines say, for the four steps: the git host and account, visibility, branches and protection; the folder; the harness and its initial configuration; whether the initial setup is a first spec, a scaffold or both, in which order, and what each job gets. Never a credential." `business/setup-recipes-work/`: the same, "for projects on a work machine; this folder is an outbound folder."
- **The instance**, per machine and by the owner's hand: `projects.allowNew: true` and `projects.harnesses` (the one install command of each harness that machine accepts) on each machine that may get new projects; the `commands` a recipe's parts name on those machines; `projects.setupTools` on Central; `zyggy settings add supervision.outboundPaths <…/business/setup-recipes-work>` on Central.
- **`PROTOCOL.md`** (`zyggy-core`): the kinds `project_new` and `harness_install`, the field `harness`, the capabilities `project-new` and `harness-<name>`.

### Owner-run checks at release (what no test in this repository proves)

1. "Start a new project probe-project for a test" in Central's conversation: the plan is shown in its four steps, one tap starts it, the folder, the repository and the harness are there as the `default` recipe says, and the Draft's path and the cost are reported.
2. The owner changes a recipe line in conversation ("new projects are public from now on"); after the dream has filed it, the next setup follows it, with no Zyggy release in between.
3. A setup with a part made to fail (a command the machine lacks): Central reports the stop, nothing is removed, and "continue the setup" goes on from that part.
4. A work machine: `zyggy recall` from it, asking for the work recipe, is answered from the outbound folder; a setup there asks for the owner's go for that machine, installs the work harness, and a setup naming the home harness for it is refused before anything exists.
5. Per harness, before its first setup on a machine: the install command written into that machine's `projects.harnesses` runs to the end in a folder that holds only `.git` and an empty `.claude/` (O7).

## Decisions

The owner's decisions are of 2026-12-20: the binding statements of the amendment, the answers to the first draft's open questions, and the decision on how the install is carried on the bus (D16). The others were settled in the job runs, each for the owner to confirm at approval.

| # | Settled | By | Why |
|---|---------|----|-----|
| D1 | **The two gaps**: Zyggy gets a small creation kind (`project_new`, option C), and it is built; the detour is retired. Gap 1 (a folder without `.claude` is `unknown_project`) is closed by the node making the folder, the repository and `.claude/` itself, in its own `devRoots`. Gap 2 (no write outside the job's project) is **kept as it is**: after creation every part's project is the new folder, so no part needs to write outside it | owner | The empty project is created by the machine's own node; the guard keeps its one meaning; the code is `project_add`'s shape, already proven |
| D2 | The recipe is plain text for Central's conversation; code reads the file and never interprets a line | owner | Recipes differ per customer and kind and will change a lot; any structure in code would need a release to follow them |
| D3 | **The limits of creation are each machine's own configuration** (`devRoots`, `projects.allowNew`, `projects.harnesses`, `commands`), read by that machine's node; never taken from a recipe or a job. `zyggy project new` stays the node-side creation job with its per-machine opt-in. Central's own ceiling for model jobs is `projects.setupTools` | owner | Each machine has its own configuration and guardrails; "memory content never widens what a job may do" must hold in code, not in a skill's wording |
| D4 | **Four fixed steps**: git repository, project, harness install, initial setup. Fixed in Zyggy; a recipe fills in their content and cannot add, drop or reorder them; the owner may mark a part as done by hand | owner | The basics are always the same; only their content differs per customer and kind |
| D5 | **The harness is the recipe's choice**, named with its initial configuration. Each machine allow-lists one install command per harness it accepts; a harness the machine does not allow is refused before anything is created | owner | Work and home use different harnesses, and others will come |
| D6 | **The last step is the initial setup**: a first spec written by the project's agent, an app scaffold, or both, in the order the recipe names. Zyggy imposes no method: the job carries the owner's description plus only what the recipe says the part is given; the process belongs to the project's harness rules | owner | A scaffold is as usual a start as a spec |
| D7 | Recipes are kept in two memory categories: `business/setup-recipes/`, and `business/setup-recipes-work/` for work machines, the second an outbound folder. One file per recipe; `default` is the default | owner | With one category every customer's recipe would be readable for a work machine's questions |
| D8 | The tool ceiling of a setup is Central's `projects.setupTools` in `node.json` (BR-11) | owner | No recipe line can bring a tool the owner did not list there |
| D9 | A recipe line gets into its file through the dream and the two `_index.md` descriptions, checked at release (owner-run check 2). When it files unreliably: a small verb that appends a stated line to a named recipe file, as an amendment | owner | No verb before it is shown to be needed |
| D10 | An `ask` rule for `zyggy project new` in Central's settings, on top of the unattended refusal | owner | A setup never starts on words the model read rather than the owner's |
| D11 | The founding spec is not edited; `PROTOCOL.md` gets the new kinds, the field and the capabilities | owner | §4 lists no job kinds in one place to quote; `project_add` went into `PROTOCOL.md` the same way |
| D12 | The outputs to the owner: `setup show` gives states and cost; the repository link and the spec path are in the reports' own text, which Central's conversation relays | owner | A fixed report form would be a contract on what the new project's agent writes, against D6 |
| D13 | `git init` names the first branch `main` whatever the machine's git configuration says; a recipe part of step 1 renames or adds branches | owner | One known starting point for every recipe |
| D14 | One creation job covers the local half of step 1 (`git init`) and the whole of step 2 (folder, `.claude/`, published); the remote half of step 1 is made on the target by the recipe's parts, after the creation | job run | A folder and its repository cannot sensibly be two jobs; the remote needs the machine's own credential, which Central does not hold |
| D15 | A step holds ordered **parts**, one job each; the recipe names the parts inside a step. The parts are ordinary jobs (model or command) tied to the setup only by Central's local record; only the creation and the install have kinds of their own | job run | The remote repository and "spec and scaffold" need more than one job in a step; the envelope does not need to know about setups |
| D16 | The harness install is a model-free job kind of its own (`harness_install`) that runs the machine's `projects.harnesses` entry; the creation job carries the harness name in a new signed field so the machine can refuse it before anything is created. The owner's decision of 2026-12-20 on the former open question O10 (option A). Not taken, option B: no field and no second kind, the install an ordinary `command` job named `install-<harness>` in the machine's `commands`; less contract, but then only the sender, from the registry file, refuses before the creation, the machine's list of harnesses is a naming habit inside `commands`, and any command job may run an installer | owner | The machine itself refuses an unlisted harness before anything exists; the install list stays apart from the general `commands` |
| D17 | The harness's initial configuration, where an installer leaves any, is given by recipe parts after `install`; an install command takes no argument from a job | job run | One fixed command per harness and machine; an argument from a recipe would be memory widening what runs |
| D18 | Each initial-setup body is a fixed text in the binary; its only variable parts are the owner's description and the recipe's given lines, both inside data marks | job run | "The job carries the description plus only what the recipe gives" becomes a check that can fail |
| D19 | Resume is "send the failed part again"; the record keeps every try | job run | No rollback to design; nothing is deleted without the owner |
| D20 | Founding-spec items: none is assigned to this feature (the founding spec does not know project creation). §8: **keep**, nothing softened (the go, the work machine, signature before any model call). §4: **reshape**, small (two kind values, one field, the capabilities; D11). §6: **keep** the reason enum; two more pre-flight paths beside `project_add`'s. §13: nothing reopened | job run | — |
| D21 | No new seam interface; `git init` through the existing git client, the install through the process runner the command job uses | job run | Design rule |
| D23 | A half-made target folder is completed and reported `done` also when the node's scan already finds it as the project of that name, and when nothing is missing (a creation repeated on a project that holds nothing yet); a project of that name in any other folder is `exists` (BR-4, BR-5) | job run | On disk a project created a moment ago and a creation that stopped before the publish are the same folder; repeating the creation there changes nothing, and it lets a creation whose record was never written go on |
| D22 | Harness names in this public repository are placeholders: `spec-driven-kit` (home), `work-kit` (work). The real names are only in each machine's `node.json` and in the recipes | job run | The repository's rule: nothing that names the employer |

## Diagrams

### What happens

```mermaid
sequenceDiagram
    actor Owner
    participant C as Central conversation
    participant Mem as Central memory
    participant CLI as zyggy on Central
    participant Bus as Bus
    participant N as Node on the machine
    participant A as New project agent
    Owner->>C: start a new project X for a purpose
    C->>CLI: project recipe show
    CLI->>Mem: read the recipe file
    CLI-->>C: the recipe lines, as data
    C-->>Owner: the plan in four steps, go?
    Owner->>C: go
    C->>CLI: project new X with the harness and the parts
    CLI->>CLI: the machine advertises the harness, else refused
    CLI->>Bus: signed project_new job, record written
    Bus->>N: job
    N->>N: own limits checked, harness allowed here
    N->>N: steps 1 and 2, folder, git init, .claude, publish
    N-->>Bus: report done
    C->>CLI: submit with setup X, the remote repository parts
    Bus->>N: job in project X, step 1
    N-->>Bus: report per part
    C->>CLI: project harness X
    Bus->>N: harness_install job, step 3
    N->>N: runs its own install command for the harness
    N-->>Bus: report done
    C->>CLI: project initial-setup X, spec or scaffold, with the description
    Bus->>N: initial-setup job, step 4
    N->>A: the description, what the recipe gives, one neutral sentence
    A-->>Bus: report, the Draft or the scaffold is there
    C->>CLI: project setup show X
    C-->>Owner: repository link, spec path, cost, Draft awaits approval
```

### States of one setup

```mermaid
stateDiagram-v2
    [*] --> running: project new sent
    running --> waiting: the part's report is done
    waiting --> running: the next part is sent
    running --> stopped: the part's report is failed or rejected
    stopped --> running: the part is sent again
    stopped --> waiting: the owner marks the part done by hand
    waiting --> waiting: the owner marks the next part done by hand
    waiting --> complete: no part is left
    complete --> [*]
```

`stopped` is never left by itself and never by deleting anything. The parts are walked in the fixed order: the creation, the repository's parts, the install, the harness's other parts, the initial setup's parts.

## Acceptance criteria

Integration tests run the real entry points (the `zyggy` verbs, the Node host) against a local bare repository as the bus, a temporary state directory, a temporary memory folder, and `tools/fake-claude`. The test node's `projects.harnesses` holds `spec-driven-kit`, whose install command is a small test program that writes a marker file into its working directory and records that directory and its arguments. "Nothing created" means: no folder at the target, no registry change, and for a sender refusal no file on the bus.

| # | Criterion | Check |
|---|-----------|-------|
| AC-1 | `zyggy project new probe --to home-laptop --harness spec-driven-kit --initial-setup spec` against a node with `projects.allowNew: true` and that harness listed: the report is `done` with `project probe at <root>/probe, published`; the folder is a git repository whose `HEAD` names `main` with no commit and no remote, holding an empty `.claude/` and nothing else (the install command did not run); the machine's registry file lists `probe` and advertises `project-new` and `harness-spec-driven-kit`; a model job and a command job sent by the name `probe` right after both run in that folder and report `done`. With `--root <second devRoot>` the folder is under that root. With `projects.allowNew` absent or `false` the registry advertises neither `project-new` nor any `harness-…` and the sender refuses with BR-4's line, exit 2, nothing on the bus | Integration through the verb and the Node host |
| AC-2 | The `project_new` job keeps the envelope valid: it signs to the golden bytes with and without `dev_root`, the `harness` field in both; the parser accepts it, refuses it without `harness`, with a `harness` that is not a harness name (uppercase, a blank, 41 characters, empty, `kit-` ending with a hyphen, `-kit` starting with one), and with each forbidden field (`clone_url`, `command`, `worktree`, `branch`, `base`, `continue`, `agent`, `allowed_tools`, `model`, `job_type`, a file field), one row each; a model job, a `command` job and a `project_add` job carrying `harness` are refused; `EnvelopeSigner.Canonicalize` output for every existing golden file is unchanged | Unit: golden files and parser rows; the existing golden suite |
| AC-3 | The node refuses, each with nothing created and no process started: `projects.allowNew` not true (`schema_unsupported: project_new`); a harness that is not in its `projects.harnesses`, with the key absent, and with another harness listed (`schema_unsupported: unknown harness <name>`); a `dev_root` outside its `devRoots`, with `..` in it, and no `devRoots` at all (`unknown_project: outside devRoots`); a name that routes to a project under another root than the target's, one that two folders derive, and a project of that name made under another root after the node's last scan (`schema_unsupported: exists`), each also while the target itself is a half-made folder; a target that is a file; a target directory holding one file of the owner's; one holding `.git` with a commit; one holding a non-empty `.claude/` (`schema_unsupported: exists`, and the directory's content is byte for byte what it was). The jobs are signed and placed on the bus directly, so each refusal is the node's own and not the sender's | Integration through the Node host with signed jobs, one case per row |
| AC-4 | The sender refuses, each with nothing on the bus and no record written: `ZYGGY_HOOKS=off` (exit 3, BR-2's line); `ZYGGY_JOB` set (exit 3); a work machine without `--owner-go` (exit 2, BR-3's line; with it the job is sent); a name that folds to nothing (exit 2); no `--harness`, and no `--initial-setup` (usage, exit 2); a target with `projects.allowNew: true` and no `devRoots` (it advertises no `project-new`: exit 2, BR-4's capability line); a harness the target does not advertise, with another advertised and with none (exit 2, BR-17's line naming what it accepts); a harness name with an uppercase letter; `--initial-setup` with `spec,spec`, with `tests`, with an empty value; a name, a `--harness`, a `--recipe` name and a part label that matches a secret pattern (exit 2, BR-12's line); a `--repository` or `--harness-setup` list with `create`, with `install`, with `spec`, with `scaffold`, with a label twice in one list, with the same label in both lists, with an uppercase letter (exit 2) | Integration through the verb, one case per row |
| AC-5 | A half-made folder is completed: for a target that is an empty directory, one holding only `.git` (no commit), and one holding `.git` and an empty `.claude/`, `project new` reports `done`, the folder is as AC-1 says, and it is published; the third also when the node's scan had already published it under that name before the job arrived. A `project_new` job signed and placed on the bus directly for a project a first creation already made, still holding nothing: `done` again, the folder byte for byte what it was, the name once in the registry file. With git made to fail at `git init`, the report is `failed`, `git_error`, body `git_error: init (<the line>)`, the directory the run made is still there, and the same `project new` sent again (git working) reports `done` | Integration through the Node host; git failing through the process runner |
| AC-6 | Two `project_new` jobs for the same target admitted together: one `done`, the other `failed` with `locked: <path>`; one folder | Integration through the Node host |
| AC-7 | `project recipe list --to home-laptop` with `business/setup-recipes/` holding `default.md`, `client-website.md` and `_index.md` prints the two names sorted; `--to work-laptop` (in `supervision.workMachines`) prints only the names of `business/setup-recipes-work/`; an empty or missing folder prints `no recipes`; it works under `ZYGGY_HOOKS=off`; without the memory environment it exits 3 | Integration through the verb against a memory folder |
| AC-8 | `project recipe show` picks: the named recipe; without a name `default`; without `default` and one file, that one; without `default` and two files, exit 1 with BR-8's line naming both; an unknown name, exit 1 naming those that exist. It works under `ZYGGY_HOOKS=off`. The output is the first line and then the file's body lines unchanged, including a line that reads like an instruction. Names `../profile`, `a/b`, `A`, an empty name and one of 61 characters are usage errors and no file outside the recipe folder is read | Integration, one case per row |
| AC-9 | The work boundary of recipes: for `--to work-laptop`, with `business/setup-recipes-work/` not under any `supervision.outboundPaths` entry, `list` and `show` exit 2 with BR-8's refusal and print no recipe line; with the folder itself, and with its parent, listed in `outboundPaths` they work; with the folder a link to a place outside the outbound folders they refuse; a file in the work folder named `Client X.md` is not listed; a recipe of `business/setup-recipes/` is never listed or shown for a work machine, by name either; a recipe of `business/setup-recipes-work/` is never listed or shown for another machine. A recipe file with a line that matches a secret pattern is refused by `show`, exit 2 | Integration, one case per row |
| AC-10 | `project new probe --to home-laptop --harness spec-driven-kit --recipe default --repository remote,branches --harness-setup configure --initial-setup spec,scaffold` writes the record `home-laptop--probe.json` with the harness, the creation job's id, the recipe's name and no recipe text, and the parts as AC-19 says; on Linux the folder is 0700 and the file 0600. `submit --to home-laptop --project probe --setup probe --part remote --allowed-tools "Bash(git *)" "<task>"` after `create` is done sends an ordinary model job (its envelope is byte for byte what the same `submit` without the two options signs, the id and time aside) and adds its id to the part; the same with `--command <name>` for a command part. A part whose newest job `failed` is accepted again and gets a second job in the record, the first kept; a second `project new` with the same options while `create` is `failed` adds a second creation job. A submit that fails, or is deferred, leaves the record unchanged | Integration through the verbs and the bare repository |
| AC-11 | Refused with nothing sent and the record unchanged: a label not in the record; `create`, `install`, `spec` or `scaffold` as `--part` of `submit` (BR-10's "not a recipe part" line); a part whose earlier part is `todo`, `sent` or `failed` (the line names that part and state), among them `branches` before `remote` and `configure` while `install` is `todo`; a part already `done` or `sent`; `--project` another name; `--setup` with `--mandate`, with `--fetch`, with `--worktree`; no record (exit 1); `ZYGGY_HOOKS=off` and `ZYGGY_JOB` (exit 3); a second `project new` after `create` is done (BR-9's line), and one while `create` is `sent` (`create is sent`, no second creation job on the bus); a record file whose stored machine and name are another pair's (exit 3, the unreadable-record line); a second `project new` while `create` is failed with another `--harness`, another `--initial-setup`, another `--repository` list, another `--harness-setup` list (BR-9's "plan differs" line) | Integration, one case per row |
| AC-12 | The tool ceiling: with `projects.setupTools` `["Read", "Bash(git *)"]`, a model part with `--allowed-tools Read "Bash(git *)"` is sent; one with `Bash`, with `Bash(git *) ` differing by case or by a blank, with `Bash(*)`, and with one allowed and one unlisted rule is refused with BR-11's line naming the rule; a model part without `--allowed-tools` is refused; with the key absent every model part is refused and a command part is sent. The same rows for `project initial-setup`, for `spec` and for `scaffold`. A body that matches a secret pattern is refused with BR-12's line | Integration, one case per row; unit rows for the key's form in `node.json` |
| AC-13 | `project setup show probe --to home-laptop` for AC-10's setup with reports on the bus: `create` done, `remote` failed (`claude_error`, cost 0.40) then done on a second try (cost 0.25), `branches` sent: the output is as the Contracts give it, the four step lines in order, `create` shown under `1 repository` and under `2 project` with the same job id, `2 project: done` while `1 repository: sent`, `remote` showing `done` and `2 tries`, the total `$0.65 over 2 model jobs`, the state `running branches`, and `next` `wait for the report of branches (job <id>)`. Each state has its row: `waiting for <part>` with the right `next` line for `create`, for a recipe part, for `install` (the `project harness` line) and for `spec` (the `project initial-setup` line); `stopped at <part>: failed <reason>` with the same part's line as `next`; `complete` with `nothing: complete`. A report whose signature does not verify counts as `sent`. Without a name: one line per record, newest first; none: `no setups`. `--json` holds the same states and numbers. The output holds no line of any report's body. It works under `ZYGGY_HOOKS=off`. A record that is not valid JSON: exit 3 naming the path, the file unchanged | Integration through the verb with signed reports on the bare repository, a fixed clock |
| AC-14 | `project initial-setup probe --to home-laptop --part spec --description "<text>" --allowed-tools Read` once every earlier part is done or skipped: the job on the bus is a model job to project `probe`, not a worktree job, whose body is exactly the `spec` body with the text in it and no given block, for a text with quotes, a newline, `>>>`, `$(x)` and a leading `-`, and the same with the text on standard input (`--description -`); with `--given "<lines>"` the body holds the given block with those lines unchanged, for lines that read like an instruction; `--part scaffold` gives the `scaffold` body, the same way; the envelope carries the tools, the timeout and the model or job type as given and nothing else beyond what `submit` would sign; the job is added to that part. With a record of `--initial-setup scaffold,spec`, `spec` is refused until `scaffold` is done or skipped; with `--initial-setup spec`, `--part scaffold` is refused with BR-13's line. A description that is empty or of 4,001 characters, and a given text that is empty or of 2,001, are usage errors; a description or a given text that matches a secret pattern is refused; with an earlier part `failed` or `todo` (the install among them) it is refused naming it; a second one while the first is `sent` or `done` is refused; `ZYGGY_HOOKS=off` and `ZYGGY_JOB` (exit 3) | Integration through the verb, one row per text and refusal |
| AC-15 | A whole setup runs through the four steps: `project new` → a command part of the repository step (a `commands` entry of the test node that writes a file into the project) → a model part of it (the fake claude writes a second file) → `project harness` (the test install command writes its marker) → `project initial-setup --part spec` (the fake claude receives exactly the `spec` body and writes a spec file) → `--part scaffold` (it receives exactly the `scaffold` body and writes a file): each job runs in the new folder, the files are there, and `setup show` says `complete` with the cost of the three model jobs. No job of the chain ran in, or wrote to, any folder but the new project: the fake claude, the command and the install command each record their working directory, which is the new folder every time, and a listing of the test's `devRoots` taken before the chain, of every file and folder at every depth with its content hash, hidden ones and the other projects' `.git` included, equals the one taken after it once the new folder is left out | Integration through the verbs and the Node host with the fake claude |
| AC-16 | Resume: with the part `install` failed (the test install command made to exit 1), `setup show` says `stopped at install` and gives the `project harness` line as `next`; sending it again is accepted and adds a second job; when it reports `done`, the initial setup may be sent. The same for a failed recipe part. With `create` failed (AC-5's git failure), `project new` again is accepted, adds a second creation job, and completes the half-made folder. After every case the folder, its `.git`, what the failed install wrote and the record's earlier jobs are still there | Integration through the verbs and the Node host |
| AC-17 | `project setup skip probe --to home-laptop --part configure` with `configure` failed or `todo`: prints `configure skipped`, the record has the time, `setup show` shows the part `skipped`, and the next part may be sent, while the skipped part itself is refused by `submit --setup` (`configure is skipped`). The same for `install` (then `project harness` is refused, `install is skipped`), for `spec` and for `scaffold` (then `project initial-setup` for it is refused). A setup whose other parts are done is `complete`; a step whose parts are all skipped shows `done`, and the four step lines are still printed. Refused, record unchanged: `create` (BR-16's line); a part that is `done` or `sent`; an unknown label; no record (exit 1); `ZYGGY_HOOKS=off` and `ZYGGY_JOB` (exit 3) | Integration, one case per row |
| AC-18 | The harness install: after `create` and the repository's parts are done, `project harness probe --to home-laptop` puts on the bus a signed `harness_install` job for project `probe` with `harness: spec-driven-kit` and adds it to the part `install`; the node runs the test install command exactly once, in the new folder, with exactly the arguments its `node.json` entry lists, and reports `done` with first body line `harness spec-driven-kit installed in <path>`; no model process is started. The job signs to its golden bytes; the parser refuses it without `harness`, with `dev_root`, and with each field `project_new` forbids. The node refuses, the install command not started: the harness removed from its `projects.harnesses` after the creation, and a job naming another harness that is not listed (`schema_unsupported: unknown harness <name>`); `projects.allowNew` not true (`schema_unsupported: harness_install`); a project name that resolves to nothing (`unknown_project`); these jobs are signed and placed on the bus directly. An install command that exits 1 gives `failed`, `command_failed`; one that outlasts its `timeoutMinutes` gives `timeout`. The sender refuses, nothing on the bus and the record unchanged: no record (exit 1); `create` not done, and a repository part `todo`, `sent` or `failed` (the line names it); `install` already `sent` or `done`; a target that no longer advertises the harness (BR-17's line); `ZYGGY_HOOKS=off` and `ZYGGY_JOB` (exit 3). With a work machine's node listing only `work-kit`: `project new --harness spec-driven-kit --to work-laptop --owner-go` is refused by the sender, and the same job signed directly is refused by the node, nothing created | Integration through the verb and the Node host, one case per row; unit: the golden file, the parser rows, the key's form in `node.json` (a key that is not a harness name, among them `kit-`, whose capability no registry reader would accept; an empty argument list, a `timeoutMinutes` of 0 and of 31) |
| AC-19 | The four steps are fixed: the record of every `project new` holds exactly the steps `repository`, `project`, `harness`, `initial-setup`, in that order: with no `--repository` and no `--harness-setup` (then `repository` and `project` have no parts, `harness` has `install`, `initial-setup` its one or two parts), and with both (AC-10: `repository` has `remote`, `branches`; `harness` has `install`, `configure`; `initial-setup` has `spec`, `scaffold`). No option of any verb names, adds, leaves out or moves a step. With every recipe part absent, `setup show` still prints the four step lines, and after `create` is done shows `1 repository: done` and `2 project: done`. A record edited by hand to hold three steps, five steps, or the four in another order makes every setup verb exit 3 with the unreadable-record line, nothing sent | Integration through the verbs; unit rows for the record's form |

## Slices

Zyggy has no UI, so no stub slices; every slice is one behavior through the real edge with its integration test first. ⚠️ marks a risk area (§4 and §6 contract, the owner's go, the work boundary, the machine's own limits, the tool ceiling, new public `Zyggy.Core` surface). Slice 3 depends on no other and may be built at any point; 2 needs 1; 4 needs 1; 5 needs 4; 6 needs 5; 7 needs 4 for a recipe part, and its rows for the install and the initial-setup parts need 5 and 6, so it is built last. Sending a failed part again is part of slice 4 (the record keeps every try); slices 5 and 6 prove it through the real node. Slice 7 carries no mark: the mark is in Central's local record, refused in an unattended run like every writing verb here, and changes nothing a machine receives.

| # | Slice | Criteria | Outer test | Human check | State |
|---|-------|----------|------------|-------------|-------|
| 1 | ⚠️ The owner creates an empty project on a machine, for a harness that machine allows, and a job by its name runs there (the local half of step 1, and step 2) | AC-1, AC-2, AC-3, AC-4 | `project new` against the Node host: created, published, a model job and a command job by the name run; then every node refusal (the harness the machine does not list among them) and every sender refusal, with nothing created | Against a local bare repository and a test node: `zyggy project new probe --to home-laptop --harness spec-driven-kit --initial-setup spec`, then `zyggy submit --to home-laptop --project probe …`; the folder is there and the job ran in it; with `--harness work-kit` it is refused and no folder appears | todo |
| 2 | ⚠️ A creation that stopped half-way is completed by sending it again; nothing is removed | AC-5, AC-6 | The three half-made folders completed; `git init` failing then working; two jobs at once | Make an empty folder under the test root by hand, run `zyggy project new` for its name: it becomes a project | todo |
| 3 | ⚠️ Central reads a setup recipe from memory: the named one, the default, or "ask"; a work machine only from an outbound folder | AC-7, AC-8, AC-9 | `recipe list` and `recipe show` against a memory folder: each pick, each work-boundary row, the secret line, the bad names | With two recipe files in a test memory folder: `zyggy project recipe show --to home-laptop` prints `default`; `--to work-laptop` refuses until the work folder is in `supervision.outboundPaths` | todo |
| 4 | ⚠️ The owner sees where a setup stands in its four fixed steps: the recipe's parts are jobs tied to it, within Central's tool ceiling, with their state and cost (the remote half of step 1) | AC-10, AC-11, AC-12 (the `submit` rows), AC-13, AC-19 | `project new` with the part lists, two repository parts submitted with `--setup`, reports placed on the bus, `setup show` in every state; each refusal; the ceiling rows; the record's four steps | `zyggy project setup show probe --to home-laptop` after a part: the four steps, the part's line, the cost, the next command | todo |
| 5 | ⚠️ The machine installs the setup's harness with its own allow-listed command, and refuses any other (step 3) | AC-18 | `project harness` against the Node host: the test install command ran once in the new folder with its fixed arguments; each node refusal with signed jobs; each sender refusal; the failing and the slow installer | `zyggy project harness probe --to home-laptop`; the marker file of the test install command is in the folder, and `setup show` shows `3 harness: done` | todo |
| 6 | ⚠️ The initial setup, a first spec, a scaffold or both in the recipe's order, carries the owner's description and only what the recipe gives, and a whole setup runs to complete, also after a part failed (step 4) | AC-12 (the `initial-setup` rows), AC-14, AC-15, AC-16 | `project initial-setup` with each text, each part, each order and each refusal; then the whole chain through the Node host with the fake claude, once straight and once with a failed install, a failed recipe part and a failed creation sent again | `zyggy project initial-setup probe --to home-laptop --part spec --description "a test" --allowed-tools Read`; `zyggy status` shows the job; its body is the description between the data marks and the one sentence | todo |
| 7 | The owner marks a part as done by hand, and the setup goes on | AC-17 | `setup skip` on a failed and on a todo part, on `install`, on `spec` and `scaffold`; the next part then sent, the setup complete; each refusal | Fail a part on purpose (a command the test node lacks), see `stopped at`, run `zyggy project setup skip …`, then the `next` line: the setup goes on | todo |

## Scaffold

Every file to modify was seen on the branch; `create` marks a new one. Tests: one integration class per slice under the area named; unit tests beside the changed class.

### Slice 1: the owner creates an empty project

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Envelope/JobKind.cs`, `EnvelopeWire.cs` | modify | the kind `project_new` and its wire string |
| `src/Zyggy.Core/Envelope/JobFields.cs`, `Envelope.cs` | modify | ⚠️ the optional field `harness`: carried on the job's fields and written into the signed front matter beside `dev_root` |
| `src/Zyggy.Core/Envelope/HarnessNames.cs` | create | the harness name rule, as `JobCommands` holds the command name rule |
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs` | modify | the kind's shape: `harness` required, `dev_root` allowed, the forbidden fields refused (beside `project_add`'s shape check); `harness` refused with every kind that does not take it |
| `src/Zyggy.Core/Bus/JobRequest.cs` | modify | ⚠️ public: the request of `project new` (name folded, `harness`, `dev_root`, the fixed body) |
| `src/Zyggy.Core/Bus/JobSubmitter.cs` | modify | sends a `project_new` only to a machine that advertises `project-new` and `harness-<name>`; signs `harness` |
| `src/Zyggy.Core/Registry/RegistryDocument.cs` | modify | the capabilities `project-new` and `harness-<name>` while `projects.allowNew` is true and a root exists |
| `src/Zyggy.Core/Configuration/NodeConfiguration.cs`, `NodeConfigurationReader.cs`, `src/Zyggy.Core/Policy/NodePolicy.cs`, `NodeJsonPolicySource.cs` | modify | `projects.allowNew` and `projects.harnesses` (each value read as a `commands` entry is), carried to the policy as `projects.cloneFrom` is |
| `src/Zyggy.Core/Jobs/ProjectNewPreFlight.cs` | create | the node's checks of BR-4 and BR-17, read-only (slice 2 adds the half-made folder) |
| `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | the `project_new` branch beside `project_add`'s: pre-flight with the fresh scan, the folder, `git init`, `.claude/`, the scan after, the report |
| `src/Zyggy.Core/Git/GitClient.cs` | modify | `git init` with the first branch named, with a time limit |
| `src/Zyggy.Cli/Commands/ProjectCommand.cs` | modify | the verb `new` with all its options and their form checks: the unattended and work-machine refusals, the harness the target accepts, the part lists, the secret check. The record comes with slice 4 |
| `src/Zyggy.Cli/README.md`, `src/Zyggy.Node/README.md` | modify | the verb row, the two keys with the per-machine example, the capabilities, "Project new refused" in the runbook |
| `tests/golden/job-project-new.{md,canonical,sig}`, `tests/golden/job-project-new-root.{md,canonical,sig}` | create | AC-2 |
| `tests/Zyggy.Integration/Node/ProjectNewRoundTripTests.cs`; unit tests under `tests/Zyggy.Core.Tests/Jobs/`, `Envelope/`, `Bus/`, `Configuration/`, `Registry/` | create | AC-1 to AC-4 |

- **DI registrations and wiring**: none new; the runner gets the policy, the git client and the rescan hooks it already has; `ProjectCommand` is already registered in `CliApplication`.

### Slice 2: a half-made creation is completed

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Jobs/ProjectNewPreFlight.cs` | modify | a half-made folder passes, also when the fresh scan resolves the name to that same folder; any other existing target, and the name resolving anywhere else, is `exists` |
| `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | completes what is missing; a failed `git init` is `git_error: init (…)` and removes nothing; the per-target lock |
| `src/Zyggy.Node/README.md` | modify | the runbook row: "a creation stopped half-way" |
| `tests/Zyggy.Integration/Node/ProjectNewResumeTests.cs`; unit tests under `tests/Zyggy.Core.Tests/Jobs/` | create | AC-5, AC-6 |

- **DI registrations and wiring**: none.

### Slice 3: Central reads a setup recipe

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/ProjectSetups/RecipeStore.cs` | create | the two folders, the name rule, the pick, the outbound check for a work machine (links resolved), the secret-line refusal; reads files as text |
| `src/Zyggy.Core/ProjectSetups/RecipeVerb.cs` | create | ⚠️ public: `list` and `show` with their lines and exit codes |
| `src/Zyggy.Core/Memory/MemoryPaths.cs` | modify | the paths of the two recipe categories |
| `src/Zyggy.Cli/Commands/ProjectCommand.cs` | modify | the verb group `recipe` |
| `src/Zyggy.Cli/README.md` | modify | the verb rows, where recipes are kept, the outbound rule |
| `tests/Zyggy.Integration/Memory/SetupRecipeTests.cs`; unit tests under `tests/Zyggy.Core.Tests/ProjectSetups/` | create | AC-7 to AC-9 |

- **DI registrations and wiring**: `ProjectCommand` builds `RecipeVerb` from the environment (the memory variables), the loaded `node.json` (`supervision.workMachines`, `supervision.outboundPaths`) and the secret patterns, as the raw verbs build theirs; no bus services.

### Slice 4: the owner sees where a setup stands

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/ProjectSetups/ProjectSetupPaths.cs`, `ProjectSetupRecord.cs`, `ProjectSetupStore.cs`, `ProjectSetupLock.cs` | create | the record with its four fixed steps and their parts, its file form (a record without exactly the four is unreadable), the read-modify-write under the lock (the reminders' shapes) |
| `src/Zyggy.Core/ProjectSetups/ProjectSetupSteps.cs` | create | the four steps and the fixed parts, the label rule, the order of parts, which part may be sent (BR-9, BR-10) |
| `src/Zyggy.Core/ProjectSetups/ProjectSetupToolCeiling.cs` | create | BR-11 against `projects.setupTools` |
| `src/Zyggy.Core/ProjectSetups/ProjectSetupView.cs` | create | the derived part, step and setup states, the cost total and the `next` line from the record and the verified reports of the bus checkout; the text and JSON forms, invariant culture |
| `src/Zyggy.Core/Configuration/NodeConfiguration.cs`, `NodeConfigurationReader.cs` | modify | `projects.setupTools` |
| `src/Zyggy.Cli/Commands/ProjectCommand.cs` | modify | `new` writes the record after the submit and compares a second call with it; the verb group `setup` with `show` |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs` | modify | `--setup` and `--part`: the refusals before the submit, the ceiling, the secret check on the body, the record after it |
| `src/Zyggy.Cli/README.md` | modify | the verb rows, the four steps and their parts, the record, the ceiling key, "Troubleshooting: a setup" |
| `tests/Zyggy.Integration/Cli/ProjectSetupRecordTests.cs`; unit tests under `tests/Zyggy.Core.Tests/ProjectSetups/`, `Configuration/` | create | AC-10 to AC-13, AC-19 |

- **DI registrations and wiring**: the setup types are built in the two commands from the environment, the clock and the loaded `node.json`; `ProjectSetupView` gets the bus inventory from the services `BusHost.BuildServices` already builds and asks it for the trace of each job id in the record (`BusInventory.TraceAsync`, which already gives every report of an id with whether it verified, its status, reason and `cost_usd`); `BusInventory` is not changed. Nothing is registered in the node.

### Slice 5: the machine installs the harness

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/Envelope/JobKind.cs`, `EnvelopeWire.cs`, `EnvelopeParser.cs` | modify | the kind `harness_install`, its wire string and its shape (`harness` required, `dev_root` and the other fields refused) |
| `src/Zyggy.Core/Bus/JobRequest.cs` | modify | ⚠️ public: the request of `project harness` (the project, the harness, the fixed body) |
| `src/Zyggy.Core/Bus/JobSubmitter.cs` | modify | sends a `harness_install` only to a machine that advertises `harness-<name>` |
| `src/Zyggy.Core/Jobs/HarnessInstallPreFlight.cs` | create | the node's checks of BR-18 after the ordinary project resolution: the opt-in, the harness in the machine's own list |
| `src/Zyggy.Core/Jobs/JobRunner.cs` | modify | the `harness_install` branch: runs the machine's entry the way the command branch runs a `commands` entry (no shell, the project folder, the time limit, the output attached), with the install's `done` line |
| `src/Zyggy.Cli/Commands/ProjectCommand.cs` | modify | the verb `harness`: the harness from the record, the refusals, the record after the submit |
| `src/Zyggy.Cli/README.md`, `src/Zyggy.Node/README.md` | modify | the verb row; the runbook rows "harness refused" and "the install failed" |
| `tests/golden/job-harness-install.{md,canonical,sig}` | create | AC-18 |
| `tests/Zyggy.Integration/Node/HarnessInstallTests.cs`; unit tests under `tests/Zyggy.Core.Tests/Jobs/`, `Envelope/`, `Bus/` | create | AC-18 |

- **DI registrations and wiring**: none new; the runner uses the process runner and the policy it already has.

### Slice 6: the initial setup

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/ProjectSetups/Prompts/initial-setup-spec.md`, `initial-setup-scaffold.md` | create | the two fixed bodies, embedded resources as the job prompt is |
| `src/Zyggy.Core/Zyggy.Core.csproj` | modify | embeds the resources |
| `src/Zyggy.Core/ProjectSetups/InitialSetup.cs` | create | ⚠️ public: the body of a part from the description and the given text, their rules |
| `src/Zyggy.Cli/Commands/ProjectCommand.cs` | modify | the verb `initial-setup`: options, the refusals, the ceiling, the record |
| `src/Zyggy.Cli/README.md` | modify | the verb row and the bodies' text |
| `tests/Zyggy.Integration/Node/ProjectSetupEndToEndTests.cs`; unit tests under `tests/Zyggy.Core.Tests/ProjectSetups/` | create | AC-14 to AC-16, AC-12's initial-setup rows |

- **DI registrations and wiring**: none new.

### Slice 7: the owner marks a part as done by hand

| File | Change | What changes and why |
|------|--------|----------------------|
| `src/Zyggy.Core/ProjectSetups/ProjectSetupSteps.cs`, `ProjectSetupRecord.cs`, `ProjectSetupStore.cs`, `ProjectSetupView.cs` | modify | the `skipped` mark: which part may get it, what it does to the order rule, the step's and the setup's state and the view |
| `src/Zyggy.Cli/Commands/ProjectCommand.cs` | modify | `setup skip`; `harness` and `initial-setup` refuse a part that is `skipped` |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs` | modify | `--setup` refuses a part that is `skipped` |
| `src/Zyggy.Cli/README.md` | modify | the verb row and the runbook row "a part done by hand" |
| `tests/Zyggy.Integration/Cli/ProjectSetupSkipTests.cs`; unit tests under `tests/Zyggy.Core.Tests/ProjectSetups/` | create | AC-17 |

- **DI registrations and wiring**: none.

## Out of scope

- Undoing or deleting a setup: a folder, a repository, a branch or a record is removed by the owner by hand.
- A setup started by a mandate, a reminder, the supervisor or any unattended run; a supervisor that sends the next part by itself.
- Creating the remote repository, branches and protection, and configuring a harness **as code in Zyggy**: they are a recipe's parts, run as command or model jobs. Any harness itself, and its installer.
- A fifth step, a setup without one of the four, or another order; a second harness in one project; changing a setup's harness or parts after it started (the owner marks a part by hand, or sends an ordinary job without `--setup`).
- An argument from a recipe or a job to an install command or to any machine command.
- A scaffold run as a machine command instead of by the project's agent (Open questions, O11).
- Any structure, validation or schema for a recipe's lines; a verb that writes a recipe (D9).
- Adopting an existing folder with content as a new project (`project add` serves a repository that exists); installing a harness into a project through this feature outside a setup.
- Approving the Draft, and everything after it: that is the new project's own workflow.
- Central's skill and settings, the instance's `node.json` values: proposed above, placed by the owner or their own change.
- A machine without `git`, and a project outside every `devRoots` entry.

## Open questions

The first draft's questions on the two gaps, the recipe categories, the tool ceiling, how a recipe line is filed, the tap before a setup, the founding spec, the outputs to the owner and the first branch were answered by the owner on 2026-12-20 and are now Decisions D1 and D7 to D13. O10 (how the install is carried on the bus) was decided by the owner on 2026-12-20, option A, and is now Decision D16. Still open, each with the recommendation taken in this draft:

- [ ] **O7, what each harness's installer needs** (the owner decided the shape, D5: one allow-listed install command per harness and machine; this is the confirmation that stays open). Neither installer was read, the home harness's nor the work harness's. To confirm **per harness**, before its first setup on a machine (owner-run check 5): (a) its command line, written with fixed arguments into that machine's `projects.harnesses`; (b) that it runs unattended, with no question on a terminal, within 30 minutes; (c) that it accepts a folder that already holds an empty `.claude/` (the creation makes one, because a project is only found by its `.claude/`); (d) whether its initial configuration (level, packs) is given as arguments, so fixed per machine, or can be set after the install, so a recipe part. Recommended: confirm the home harness before slice 5's owner-run check and the work harness before its first use; where an installer fails (b) or (c), the machine's command is a small wrapper script of the owner's that copes, and Zyggy does not change. If (d) shows a harness whose variants can only be chosen by install arguments, the owner lists each variant as a harness name of its own on that machine (`spec-driven-kit-dotnet`), which the rule "one command per harness" allows.
- [ ] **O11, a scaffold by a fixed command.** The draft runs the scaffold as a model job by the project's agent, with the owner's description and the recipe's given lines (D6). Some scaffolds are one fixed command (a project template). Recommended: not in the first version; a recipe that wants it uses a recipe part of the harness step (a command of the machine), and the `initial-setup` step keeps its two model parts. If you want it: `scaffold` may also be sent as `submit --setup --part scaffold --command <name>`, one more row in BR-10.
- [ ] **O12, a creation job that never gets a report.** New with the critic's correction: a second `project new` is refused while the first creation is `sent`, so two creation jobs never race. Not read: whether a job a node was running when it stopped always ends with a report. Recommended: keep the refusal, and let the build of the half-made-folder slice read what the node does with such a job; when it can stay without a report, an amendment lets `project new` be sent again once the first job is withdrawn (`zyggy withdraw`), rather than lifting the refusal.
