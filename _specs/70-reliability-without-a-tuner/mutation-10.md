# Mutation check: 10

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 67.7% (killed 86, survived 29, no coverage 12, timeout 0)
outside the slice: 4246 (not scored)

- Base: `300a5e9`
- Threshold: 80%
- Report: `artifacts/mutation/10/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/MandateCommand.cs` lines 40, 245-283, 488-489, 542, 545
- `src/Zyggy.Core/Bus/AskDecide.cs` lines 52-57, 241
- `src/Zyggy.Core/Bus/BusInventory.Mandates.cs` lines 120
- `src/Zyggy.Core/Bus/MandateRules.cs` lines 237-262, 637, 684
- `src/Zyggy.Core/Bus/MandateSteps.cs` lines 57
- `src/Zyggy.Core/Bus/MandateVerbs.cs` lines 294-385
- `src/Zyggy.Core/Envelope/Envelope.cs` lines 413-418
- `src/Zyggy.Core/Envelope/EnvelopeParser.cs` lines 1069-1080
- `src/Zyggy.Core/Envelope/QuestionFields.cs` lines 97-102
- `src/Zyggy.Core/Jobs/Hook/HookDecision.cs` lines 31-36
- `src/Zyggy.Core/Jobs/Hook/JobHookPolicy.cs` lines 88-93
- `src/Zyggy.Core/Jobs/Hook/ShellCommand.cs` lines 25, 248-264

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Cli/Commands/MandateCommand.cs:248 Object initializer mutation` | survived | accepted | Help text of `--step` (System.CommandLine description); no test reads `--help` output |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:248 String mutation` | survived | accepted | Same help text |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:249 Object initializer mutation` | survived | accepted | Help text and `Required` of `--jobs`; a missing `--jobs` binds 0 and is refused by the verb's 1-to-4 rule either way |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:249 String mutation` | survived | accepted | Help text |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:249 Boolean mutation` | survived | accepted | `Required = false` on `--step`: an empty step then has no job under the mandate and is refused; no test omits the option |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:250 Object initializer mutation` | survived | accepted | Help text of the `extend` command |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:250 String mutation` | survived | accepted | Help text |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:250 Boolean mutation` | survived | accepted | `Required = false` on `--jobs`: binds 0, refused by the 1-to-4 rule |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:251 String mutation` | survived | accepted | Help text |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:252 String mutation` | no coverage | accepted | Help text |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:272 String mutation` | survived | accepted | The unattended refusal line is asserted exactly by `MandateExtendTests.Extend_Unattended_Refused_NothingWritten` (integration, green in the slice gate); this Stryker run did not credit the integration tests to these mutants |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:542 String mutation` | no coverage | accepted | The "not pushed yet" branch of every mandate verb (a push deferred by a busy remote); not reached against the bare repo |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:545 Statement mutation` | no coverage | accepted | Same deferred-push branch |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:545 Null coalescing mutation (remove left)` | no coverage | accepted | Same deferred-push branch |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:545 String mutation` | no coverage | accepted | Same deferred-push branch |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:545 String mutation` | no coverage | accepted | Same deferred-push branch |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:309 Statement mutation` | survived | accepted | Null guards; now targeted by `MandateExtendVerbTests.ExtendAsync_NullStep_Throws` (added after this run; re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:310 Statement mutation` | survived | accepted | Same; targeted by `ExtendAsync_NullStep_Throws` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:311 Statement mutation` | survived | accepted | Null guard of the writer, the same shape as `ResumeAsync`'s (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:314 String mutation` | no coverage | accepted | Off-Central refusal; targeted by `ExtendAsync_OnALaptop_RefusedMachine_NothingRead` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:314 String mutation` | no coverage | accepted | Same |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:319 String mutation` | survived | accepted | `--jobs` refusal text; asserted exactly by `ExtendAsync_JobsOutsideOneToFour_Refused_NothingWritten` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:325 Boolean mutation` | survived | accepted | Lock failure; targeted by `ExtendAsync_LockHeld_FailedAtLock` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:329 String mutation` | no coverage | accepted | Not-found text; targeted by `ExtendAsync_NoSuchMandate_NotFound` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:332 Logical mutation` | survived | accepted | Absent or revoked; `ExtendAsync_NoSuchMandate_NotFound` covers the absent half (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:334 String mutation` | no coverage | accepted | Unverified file; targeted by `ExtendAsync_FileDoesNotVerify_Refused` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:339 String mutation` | no coverage | accepted | Not-active text; asserted by `ExtendAsync_MandateNotActive_Refused` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:339 String mutation` | no coverage | accepted | Same |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:348 Linq method mutation (Any() to All())` | survived | accepted | Step without a job; `ExtendAsync_StepWithoutAJob_Refused` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:350 String mutation` | survived | accepted | Same, its text asserted exactly |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:365 String mutation` | survived | accepted | Sum-above-8 text; asserted exactly by `ExtendAsync_SumAboveEight_RefusedNamingTheExtraJobs` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:365 String mutation` | survived | accepted | Same |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:365 String mutation` | survived | accepted | Same |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:366 String mutation` | survived | accepted | The decision's body text; asserted by `ExtendAsync_StuckStep_SignedNextWithStepJobs_ByTheSession_CapNowFour` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:374 Boolean mutation` | survived | accepted | The decision's fields (`by`, `step_jobs`); asserted by the same test (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:375 Negate expression` | survived | accepted | The log line on publish; asserted by the same test (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:377 Statement mutation` | survived | accepted | Same log line |
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs:1077 String mutation` | survived | accepted | The rejection detail of `step_jobs`; asserted by `DecisionStepJobsTests.Parse_StepJobsOnAnAccept_DetailSaysWhereItBelongs` (re-run pending) |
| `src/Zyggy.Core/Jobs/Hook/ShellCommand.cs:257 String mutation` | survived | accepted | The `\`+CRLF line continuation; row `zyggy mandate\`+CRLF+LF`+`extend` added to `JobHookMandateExtendTests` (re-run pending) |
| `src/Zyggy.Core/Jobs/Hook/ShellCommand.cs:258 String mutation` | survived | accepted | The `\`+LF line continuation; row `zyggy mandate\`+LF+LF`+`extend` added (re-run pending) |
| `src/Zyggy.Core/Jobs/Hook/ShellCommand.cs:259 String mutation` | survived | accepted | The second pass without backslashes; row `zyggy mandate ex\tend` added (re-run pending) |

**Not done in this job: the re-run.** The run above finished red (67.7% < 80%, 12 without coverage). After it, unit tests were added for the Core survivors (`MandateExtendVerbTests`, three hook rows, one parser row); they are green but were not yet seen by Stryker. The run took 35 minutes; a second one would not fit this job. Next job: `node scripts/mutation-check.mjs --slice 10 --base 300a5e9 --feature 70-reliability-without-a-tuner --test-filter "FullyQualifiedName~Zyggy.Core.Tests.Bus.|FullyQualifiedName~Zyggy.Core.Tests.Envelope.|FullyQualifiedName~Zyggy.Core.Tests.Jobs.Hook.|FullyQualifiedName~Zyggy.Integration.Cli.MandateExtendTests"`.
