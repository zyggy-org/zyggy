# Mutation check: 11

<!-- Committed with the slice. 'equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve. -->

mutation: not established by the script — the same tooling failure as slices 1 to 10; 15 of 15 hand mutants killed, 3 lines accepted, 1 equivalent

- Base: `febc25c`
- Threshold: 80%
- Report: none

## Validity (job 01M8J2JHVXB43RRFS93ZTK6FYS, 2026-11-28)

- `node scripts/mutation-check.mjs --slice 11 --base febc25c… [--feature 62-job-round-trip-friction]` exits 2 at once (`name the feature whose spec the slice builds: --feature <FeatureName> (_specs/<FeatureName>/spec.md must exist)`): the spec is the single file `_specs/62-job-round-trip-friction.md`. Fixing the tooling is outside this slice.
- Instead, each changed production line with a decision in it was mutated by hand, in three batches; in each batch every mutant had its own expected killing test, and the failure messages were read to tie each failure to its mutant. Batches A (6 mutants) and B (5) ran against the slice's unit tests (`FullyQualifiedName~ProjectAddCloneTests|FullyQualifiedName~FromScan_CloneFromList`, 8 tests); batch C (4) against those and the slice's integration class `ProjectAddRoundTripTests` (4 tests). Each batch was built with `-p:TreatWarningsAsErrors=false`, then every mutant was reverted by hand and `src/` searched for every mutant pattern (none left). The slice gate then ran green on the restored code.

| # | Hand mutant | Result |
|---|---|---|
| 1 | `RegistryDocument.FromScan`: `project-add` advertised with an empty `projects.cloneFrom` | killed: `FromScan_CloneFromList_*` (empty-list row) |
| 2 | `RegistryDocument.FromScan`: `project-add` never advertised | killed: `FromScan_CloneFromList_*` (non-empty row) |
| 3 | `GitClient.RunOnceAsync`: the clone's own limit ignored (git's 2 minutes) | killed: `RunAsync_ProjectAddPassesChecks_RunsOneGitCloneInRootWithTenMinuteLimit` (`Timeout` 2m) |
| 4 | `GitClient.CloneAsync`: the URL without `--` before it | killed: the same test (`Arguments` 3 items) |
| 5 | `JobRunner.ProjectAddAsync`: the folder lock ignored | killed: `RunAsync_SecondJobWhileFirstClones_*` (`done`, 2 clones) |
| 6 | `JobRunner.ProjectAddAsync`: the folder lock never released | killed: `RunAsync_SameJobAgainAfterFailedClone_ClonesAgain` (1 clone) |
| 7 | `JobRunner.CloneAsync`: git's first stderr line instead of its error line | killed: `RunAsync_CloneFailsAfterMakingFolder_*` (body: `Cloning into …`) |
| 8 | `JobRunner.CloneAsync`: a timed-out clone not named as such | killed: `RunAsync_CloneTimesOut_*` (body `git clone failed`) |
| 9 | `JobRunner.CloneAsync`: the half-made folder not removed | killed: `RunAsync_CloneFailsAfterMakingFolder_*`, `RunAsync_CloneTimesOut_*` (`TargetExists`) |
| 10 | `JobRunner.RemoveTree`: read-only files not cleared first | killed: the same two tests (`TargetExists`: the read-only pack file stops the delete) |
| 11 | `JobRunner.CloneAsync`: no `.claude/` added | killed: `RunAsync_CloneSucceeds_*` (`Claude` false) |
| 12 | `JobRunner.CloneAsync`: no scan after the clone | killed: `RunAsync_CloneSucceeds_*` (`Rescans` 0) |
| 13 | `DiscoveryTimer`: `RescanAfterAdd` not wired | killed: `ProjectAdd_AllowedSource_ClonedPublishedAndNextJobByNameRuns` (body without `, published`; the next job still ran through the rescan on a miss of spec 62 §5) |
| 14 | `ProjectCommand.AddAsync`: the work-machine check off | killed: `ProjectAdd_ToWorkMachineWithoutOwnersGo_RefusedNothingOnTheBus` |
| 15 | `ProjectCommand.AddAsync`: the unattended-run check off | killed: `ProjectAdd_UnattendedRun_RefusedNothingOnTheBus` (exit 2 capability, not 3) |

Seen failing before the code existed, so not mutated by hand: the integration class's first three tests (verb missing: `Required command was not provided`; the node refused `schema_unsupported: project_add`; no node advertised `project-add`), the five first unit tests of `ProjectAddCloneTests` (each `rejected` / `schema_unsupported`) and the non-empty row of `FromScan_CloneFromList_*`. Written after the code and proven by mutants only: `RunAsync_SameJobAgainAfterFailedClone_ClonesAgain` (6), the read-only file of the clone stub (10), `ProjectAdd_UnattendedRun_RefusedNothingOnTheBus` (15). Green from its first run: the empty-list row of `FromScan_CloneFromList_*` (today's behaviour, the guard of mutant 1).

## Files changed

- `src/Zyggy.Core/Git/GitClient.cs`: `CloneAsync` (URL after `--`, its own limit).
- `src/Zyggy.Core/Jobs/JobRunner.cs`: the clone of a `project_add` that passed every check — one lock per target folder, 10-minute clone, `.claude/` when absent, the scan, the report; a failed clone removes the folder it made.
- `src/Zyggy.Core/Registry/RegistryDocument.cs`: `project-add` advertised while `projects.cloneFrom` is not empty.
- `src/Zyggy.Node/DiscoveryTimer.cs`: `RescanAfterAdd` wired to the discovery loop.
- `src/Zyggy.Cli/Commands/ProjectCommand.cs` (new), `CliApplication.cs`, `SubmitCommand.cs` (`RenderAsync` shared): `zyggy project add`.
- `src/Zyggy.Node/README.md`, `src/Zyggy.Cli/README.md`: the runbook rows.

## Survivors

- `JobRunner.CloneAsync`: the second existence check of the target after the lock (not mutated): accepted. It closes the window between pre-flight and the lock (another process making the folder); observable only in that race, which no test drives.
- `JobRunner.CloneAsync`: `, published` left out when `RescanAfterAdd` is null (not mutated): accepted. Every node wires it (mutant 13); only a runner outside a node has none.
- `JobRunner.CloneAsync`: the cancelled clone's folder removal through the same `finally` (not mutated separately): accepted. Covered by the shape of mutant 9; a cancellation mid-clone is not driven by a test.
- `JobRunner.ProjectAddAsync`: the lock key upper-cased on Windows: equivalent. The target is always built from the node's own `devRoots` entry (pre-flight returns the policy's string) and a lowercase registry label, so two jobs for one folder give the same string in every case.
