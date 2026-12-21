# Mutation check: feature (spec 70, reliability without a tuner)

<!-- Final-review mutation check, job 01MAC2RCSJ5SV9XQVN3H1YFF9E, 2026-12-21, on head 376f2b0. Run in two parts with
     scripts/mutation-check.mjs --files (the script has no project or time-limit option); each part had a 120-minute limit. -->

- Base: `6a15065` (`git merge-base origin/dev HEAD`)
- Threshold: 80%
- Test filter (both parts): unit folders `Zyggy.Core.Tests.Bus.`, `.Envelope.`, `.Jobs.`, `.Models.`, `.Registry.`, `.Supervision.` plus the integration classes the feature changed: Cli `AskDecideCommandTests`, `DecideDecisionIdTests`, `DecisionWriterFieldTests`, `MandateCorrectRefTests`, `MandateDefaultCapsTests`, `MandateExtendTests`, `MandateGrantBranchTests`, `MandateGrantCommandTests`, `MandateGrantToolsTests`, `MandateProveSubmitTests`, `MandateStepsTests`, `ProvisionalDecisionTests`, `SupervisorStepCapTests`; Jobs `TimeoutUsageTests`; Node `MandateExtendWakeTests`, `SupervisorIdleTests`, `SupervisorProofTests`, `SupervisorStepCapTests`; Registry `JobNeedsDiscoveryTests`.

## Part 1: Zyggy.Cli (finished)

mutation: score 94.6% (killed 20, survived 2, no coverage 3, timeout 67), above the 80% threshold
outside the feature's lines: 1265 (not scored)

The score is above the threshold, but the script reports the run as red because 3 mutants have no coverage.

Files mutated (only the lines the feature changed):

- `src/Zyggy.Cli/CliApplication.cs` lines 74-76
- `src/Zyggy.Cli/Commands/DecideCommand.cs` lines 133-138, 257-264, 268-270
- `src/Zyggy.Cli/Commands/DiscoverCommand.cs` line 160
- `src/Zyggy.Cli/Commands/MandateCommand.cs` lines 37, 40, 95-100, 181-234, 251-289, 494-495, 548, 551
- `src/Zyggy.Cli/Commands/SubmitCommand.cs` lines 35, 355

| Mutant | Status | Classification | Criterion | Why |
|---|---|---|---|---|
| `src/Zyggy.Cli/Commands/DecideCommand.cs:261` String mutation (×3) | no coverage | accepted, a test is missing | AC-5, a decision can be replied to (its printed line) | This is the confirmation line `(report <id> of job <id>)` printed when `decide` answers a job through its latest report (spec 64's branch, re-touched by BR-5). No class in the filter decides on a job that has reported. Covering it takes a new integration scenario (a job, its report, then `decide`), which is not a small, obvious test, so none was added in this job. |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs:35` String mutation | survived | equivalent | AC-2, the prove kind (the usage line) | This is the help `Description` of `--kind`. No test reads the help text. The usage line that AC-2 checks comes from the refusal path, not from this description. |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs:35` Object initializer mutation | survived | equivalent | AC-2 | Same option: dropping the initializer removes only the help description. |

### Part 1b: DecideCommand.cs rerun after the AC-5 test (job 01MACG24, 2026-12-21)

Test added: `DecideDecisionIdTests.Decide_ReplyToReportedJob_AnswersTheLatestReport_PrintsTheReportLine` (AC-5): a job with a signed report on the bus, then `zyggy decide --reply-to <job>`; asserts exit 0, the printed line `decided <id>  central→home-laptop  (report <report> of job <job>)` and that the decision written answers the report, to home-laptop. Green (slice gate: unit 10476 passed; `DecideDecisionIdTests` 11 passed).

`--files src/Zyggy.Cli/Commands/DecideCommand.cs`, filter: `AskDecideCommandTests`, `DecideDecisionIdTests`, `DecisionWriterFieldTests`, `ProvisionalDecisionTests`.

mutation: score 100% (killed 19, survived 0, no coverage 0, timeout 0). The 3 uncovered mutants at `DecideCommand.cs:261` are now killed. The two `SubmitCommand.cs:35` survivors of Part 1 stand, classed equivalent (help text).

## Part 2: Zyggy.Core (job 01MACG24, three runs, each finished well inside 120 minutes)

The earlier single Core run (31 files) stopped twice at 120 minutes; it was split by folder. Each run: `--base 6a15065 --feature 70-reliability-without-a-tuner`, the unit folders of its source folders plus the feature's changed integration classes that touch them. The `.md` prompt files under `Bus/MandateJobs/` and `Supervision/Prompts/` are not C# and have no mutants.

### Run 2a: Bus (`--slice feature-core-bus`)

Files: `Bus/AskDecide.cs`, `BusInventory.Decisions.cs`, `BusInventory.Mandates.cs`, `BusInventory.Supervision.cs`, `MandateBranches.cs`, `MandateRules.cs`, `MandateSteps.cs`, `MandateToolCheck.cs`, `MandateVerbs.cs`. Filter: `Zyggy.Core.Tests.Bus.` + Cli `AskDecideCommandTests`, `DecideDecisionIdTests`, `DecisionWriterFieldTests`, `MandateCorrectRefTests`, `MandateDefaultCapsTests`, `MandateExtendTests`, `MandateGrantBranchTests`, `MandateGrantCommandTests`, `MandateGrantToolsTests`, `MandateProveSubmitTests`, `MandateStepsTests`, `ProvisionalDecisionTests`; Node `MandateExtendWakeTests`.

mutation: score 100% (killed 212, survived 0, no coverage 0, timeout 145). Green.

### Run 2b: Envelope and Jobs (`--slice feature-core-envjobs`)

Files: `Envelope/Envelope.cs`, `EnvelopeParser.cs`, `EnvelopeWire.cs`, `MandateFields.cs`, `QuestionFields.cs`, `Jobs/Hook/HookDecision.cs`, `JobHookPolicy.cs`, `ShellCommand.cs`, `Jobs/JobRunner.cs`. Filter: `Zyggy.Core.Tests.Envelope.`, `Zyggy.Core.Tests.Jobs.` + Jobs `TimeoutUsageTests`, Cli `MandateGrantToolsTests`, `MandateExtendTests`.

mutation: score 91.1% (killed 72, survived 7, no coverage 0, timeout 0), above the 80% threshold.

| Mutant | Status | Classification | Criterion | Why |
|---|---|---|---|---|
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs:664` Linq Any→All (×2), Logical, Equality | survived | test missing | AC-11, the job's needs (a mandate's `missing_needs` field) | No parser test feeds a `missing_needs` entry that is empty, too long or holds a control character; the per-entry check is untested. |
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs:666` String | survived | test missing | AC-11 | The refusal text of an invalid `missing_needs` is not asserted. |
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs:1069` Boolean | survived | test missing | AC-6, who decided (`by`) | No test gives a `by` field of a wrong type (the `Text` read failing). |
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs:1077` String | survived | test missing | AC-6 | The refusal text of an unknown `by` value is not asserted. |

### Run 2c: Models, Registry and Supervision (`--slice feature-core-mrs`)

Files: `Models/ClaudeCodeCliRunner.cs`, `ModelRunResult.cs`, `StreamJsonReader.cs`, `Registry/DiscoveryLoop.cs`, `DiscoveryScanner.Content.cs`, `DiscoveryScanner.cs`, `RegistryDocument.cs`, `RegistryProject.cs`, `RegistryText.cs`, `ScanNotice.cs`, `Supervision/SupervisorStep.cs`, `SupervisorSummary.cs`, `SupervisorWake.cs`. Filter: `Zyggy.Core.Tests.Models.`, `.Registry.`, `.Supervision.` + Registry `JobNeedsDiscoveryTests`, Jobs `TimeoutUsageTests`, Node `SupervisorIdleTests`, `SupervisorProofTests`, `SupervisorStepCapTests`, `MandateExtendWakeTests`, Cli `SupervisorStepCapTests`.

mutation: score 90.1% (killed 82, survived 11, no coverage 0, timeout 18), above the 80% threshold.

| Mutant | Status | Classification | Criterion | Why |
|---|---|---|---|---|
| `src/Zyggy.Core/Registry/DiscoveryScanner.Content.cs:233` Logical (×2), `:234` Linq Any→All | survived | test missing | AC-11, the needs file | No test gives a needs file whose kind is not an array or holds a non-string entry. |
| `src/Zyggy.Core/Registry/DiscoveryScanner.Content.cs:266` String | survived | test missing | AC-11 | The path named in the refusal notice is not asserted. |
| `src/Zyggy.Core/Registry/RegistryText.cs:16` String (×2) | survived | test missing | AC-11 | Not every kind name (`build`, `prove`, `verify`, `correct`) is exercised as accepted. |
| `src/Zyggy.Core/Registry/RegistryText.cs:31` Linq All→Any (×2), Equality | survived | test missing | AC-11 | No test mixes a valid kind with an invalid one, nor a kind with more than 40 calls. |
| `src/Zyggy.Core/Supervision/SupervisorWake.cs:83` String | survived | test missing | AC-4, the supervisor's step tool (`Bash(zyggy mandate steps *)` in the run's tools) | No test asserts that this entry is in the supervisor run's allowed tools. |
| `src/Zyggy.Core/Supervision/SupervisorWake.cs:683` Statement | survived | equivalent | none | Removes the `LogStarted` call only; tests do not assert log text (test conventions). |

## Verdict

Every part is at or above the 80% threshold with no uncovered mutant: Cli 94.6% (`DecideCommand.cs` now 100%), Core Bus 100%, Core Envelope and Jobs 91.1%, Core Models, Registry and Supervision 90.1%. **Green.** 20 survivors remain: 3 equivalent (two help-text, one log call) and 17 where a test is missing (listed above, AC-4, AC-6, AC-11); per the job's scope no further tests were added.
