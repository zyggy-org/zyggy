# Mutation check: 2

<!-- Committed with the slice. 'equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve. -->

mutation: not established — the script exits 4 (Stryker.NET's initial test run), as recorded for slice 1; 4 of 4 hand mutants killed

- Base: `6fe52ad`
- Threshold: 80%
- Report: none (Stryker wrote no report; its output is in `artifacts/mutation/2/Zyggy.Core/stryker-output.txt`, not committed)

## Validity (job 01M8HH8DHGHEVV4YDW8KP9GTFR, 2026-11-28)

- `node scripts/mutation-check.mjs --slice 2 --base 6fe52ad --feature 62-job-round-trip-friction` ran 15 minutes and exited 4: "Initial testrun has more than 50% failing tests" (it named `SupervisorWakeTests` and `DiscoveryLoopTests` among them; each passes on its own). The same tooling failure as slice 1 (`mutation-1.md`, Validity): the script's runner does not match the test projects. Fixing the tooling is outside this slice.
- The spec is a single file (`_specs/62-job-round-trip-friction.md`); the script needs `_specs/<Feature>/spec.md`, so a temporary pointer was created for the run and removed, as in slice 1. Not committed.
- In its place, each production line the slice changed was mutated by hand, the tests that guard it run, and the change reverted:

| Hand mutant (`src/Zyggy.Core/Jobs/WorktreeRun.cs`, Finish's other-branch guard) | Result |
|---|---|
| `AddNotChanged(keptLines, namedBranch, "worktree kept")` removed (no named-branch line) | killed: `WorktreeFinishRetryTests.RunAsync_NamedDoneWorktreeOnAnotherBranch_KeptNothingTouchedNamedBranchNotChanged` |
| failed step `"finish"` → `null` (a done run would stay done) | killed: the same unit test (status `Done`, reason null) |
| `KeptWhy = "finish: " + elsewhere` removed (folder not listed) | killed: both rows of `WorktreeCommitFailureTests.Finish_WorktreeOnAnotherRefWithModelCommit_KeptWholeListedNothingPushed` |
| `"a detached HEAD"` → `""` in the shared HEAD check | killed: the detached row of the same integration test |
| the guard absent (Finish as at the base) | killed: both integration rows — the run ended `done`, the folder was removed, nothing listed (the red run before the code) |

## Files changed

- `src/Zyggy.Core/Jobs/WorktreeRun.cs`: the HEAD check moved out of `NotOursAsync` into `CheckedOutElsewhereAsync` (same text, same git call), and called first in `FinishAsync`.

## Survivors

None of the hand mutants survived. Not mutated: the moved lines of `CheckedOutElsewhereAsync` other than the detached text are spec 61's, guarded by `LeftoverWorktreeTests.SameJobIdMetAgain_LeftoverNotOnItsBranchWithUncommittedWork_KeptListedWorkUntouched`.
