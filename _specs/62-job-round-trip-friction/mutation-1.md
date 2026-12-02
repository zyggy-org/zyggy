# Mutation check: 1

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 9% (killed 6, survived 61, no coverage 0, timeout 0)
outside the slice: 863 (not scored)

- Base: `09ba404`
- Threshold: 80%
- Report: `artifacts/mutation/1/` (not committed)

## Validity: the score above is not a valid measure (job 01M8HBFTVAWYJMSCFJWWEET9FV, 2026-11-28)

- `node scripts/mutation-check.mjs --slice 1 --base 09ba404 --feature 62-job-round-trip-friction` exits 4 in this repository: it runs Stryker.NET with `-t mtp`, but the test projects set `IsTestingPlatformApplication=false` (`tests/Directory.Build.props`), and Stryker refuses the initial test run ("more than 50% failing tests"). The same happens with `Zyggy.Core.Tests` alone.
- Run the script's way otherwise (the same changed-line `--mutate` spans, json/html reporters) but with Stryker's default VSTest runner and `Zyggy.Core.Tests` as the only test project, Stryker completes. It logs "test coverage capture failed", and it scores almost every slice mutant as surviving, with no test listed as covering it. The rows below are that run's output, written by the script's own `evidence()` function.
- That verdict is wrong. Four mutants were applied by hand, each followed by `dotnet test tests/Zyggy.Core.Tests/Zyggy.Core.Tests.csproj --filter "FullyQualifiedName~WorktreeFinishRetry"`, then reverted. **All four were killed:**

| Hand mutant | Matches Stryker row | Result |
|---|---|---|
| `WorktreeRun.cs:264` step name `"status"` → `""` | `264 String mutation` | killed: `RunAsync_StatusFailsTwice_StatusStepNamedCommitsPushed` |
| `WorktreeRun.cs:390` `if (first.Succeeded)` → `if (true)` (no retry) | close to `389`/`390` | killed: `RunAsync_FinishStepFailsOnce_RetriedAndDoneAsIfNothingFailed` (status, add, commit), `RunAsync_CommitFailsOnce_SecondTryAfterFiveSeconds` |
| `WorktreeRun.cs:423` `Ahead: > 0` → `Ahead: >= 0` (push when not ahead) | close to `423` | killed: `RunAsync_AddFailsTwiceNothingCommitted_KeptNoPush` |
| `JobRunner.cs:330` `RecordKept(…)` removed | `330 Statement mutation` | killed: `RunAsync_CommitFailsTwice_FolderListedInKeptWorktrees` |

- Conclusion: the threshold is **not established** for this slice. The tooling has to be fixed (a runner that matches the test projects, and working coverage capture) before a valid score exists. That is outside slice 1 and was not done here.

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Jobs/JobRunner.cs` lines 327-332
- `src/Zyggy.Core/Jobs/WorktreeRun.cs` lines 259-261, 264, 269, 271, 275, 279-286, 288, 383-443, 531-532

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Jobs/JobRunner.cs:330 Statement mutation` | survived | killed by hand | Stryker verdict wrong: removing RecordKept fails RunAsync_CommitFailsTwice_FolderListedInKeptWorktrees (see Validity) |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:261 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:264 String mutation` | survived | killed by hand | Stryker verdict wrong: "status" → "" fails RunAsync_StatusFailsTwice_StatusStepNamedCommitsPushed (see Validity) |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:264 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:269 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:271 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:275 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:275 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:279 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:280 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:282 Statement mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:282 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:283 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:288 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:288 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:389 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:390 Negate expression` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:391 Block removal mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:395 Statement mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:396 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:402 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:402 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:402 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:403 LogicalNotExpression to un-LogicalNotExpression mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:408 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:408 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:408 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:408 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:420 Null coalescing mutation (remove left)` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:420 Null coalescing mutation (remove left)` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:420 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:420 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:421 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:421 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:423 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:423 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:423 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:425 Conditional (true) mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:425 Conditional (false) mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:425 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:425 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:425 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:428 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:428 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:431 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:431 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:435 Conditional (true) mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:435 Conditional (false) mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:435 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:435 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:435 Null coalescing mutation (remove left)` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:435 Null coalescing mutation (remove left)` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:435 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:436 Statement mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:436 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:436 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:436 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:440 Statement mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:440 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:441 Object initializer mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:441 String mutation` | survived | unclassified |  |
