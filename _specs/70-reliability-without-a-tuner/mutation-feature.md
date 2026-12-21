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

## Part 2: Zyggy.Core (not finished)

The run on the feature's 31 changed Core files (Bus, Envelope, Jobs/Hook, Jobs/JobRunner, Models, Registry, Supervision) was stopped at its 120-minute limit before Stryker.NET wrote a report. **There is no Core score.** No survivor or uncovered mutant is known, and none is claimed. Together with the earlier job (01MABSDJ), Core has now failed to finish twice on this filter.

Command for the next attempt (it needs a smaller `--files` set per run, for example Bus alone, then Envelope with Jobs, then Models, Registry and Supervision):

```
node scripts/mutation-check.mjs --slice feature-core --base 6a15065 --feature 70-reliability-without-a-tuner --files <subset of src/Zyggy.Core files> --test-filter "<the filter above>"
```
