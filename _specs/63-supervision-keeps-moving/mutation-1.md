# Mutation check: 1

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 44, survived 0, no coverage 0, timeout 22)
outside the slice: 274 (not scored)

- Base: `09de9d6776c7`
- Threshold: 80%
- Report: `artifacts/mutation/1/` (not committed)

## How this run was made

- The spec is the single file `_specs/63-supervision-keeps-moving.md`; the script needs `_specs/<Feature>/spec.md`, so a temporary pointer file stood there for the run and was removed (not committed). Only this evidence file lives in the folder.
- The first run, with both test projects, stopped in Stryker's initial test run (all 10641 tests, 20 minutes, three timing-sensitive integration tests failed under Stryker: `SupervisorWakeTests.Wake_SupervisorModelNotAllowed_NoRun_LoggedOnce`, `ConcurrentWritersTests…AllPushedNoFailure`, `NodeHostJobFlowTests.DoorbellFrozen…`; all green outside Stryker). This run gave Stryker the unit tests (`Zyggy.Core.Tests`) only and the slice's Core files (`--files`): fewer killing tests, never more.
- Not mutated: the one line the slice adds to `src/Zyggy.Node/NodeHost.cs` (the `supervisor: off` Warning); its proof is `SupervisorReadinessNodeTests.SupervisionDisabled_Start_OffLoggedOnce_NoRun`, seen red (`Expected property root.Off to be 1`) before the line existed.

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Supervision/SupervisionReadiness.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Supervision/SupervisorWake.cs` lines 100, 260-271, 294-296, 338-339, 341, 343, 346-360, 363-366, 618-622

## Survivors

None.
