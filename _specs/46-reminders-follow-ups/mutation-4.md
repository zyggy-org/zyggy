# Mutation check: 4

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 4, survived 0, no coverage 0, timeout 0)
outside the slice: 526 (not scored)

- Base: `347d1c2d69f4`
- Threshold: 80%
- Report: `artifacts/mutation/4/` (not committed)
- Tests: `--test-filter "FullyQualifiedName~BriefRemindersTests|FullyQualifiedName~BriefTwoRunsEndToEndTests|FullyQualifiedName~BriefRunTests|FullyQualifiedName~Zyggy.Core.Tests.Brief|FullyQualifiedName~Zyggy.Core.Tests.Reminders"`. Without a filter, Stryker.NET's initial run over the whole integration suite stopped on unrelated Node/Bus/Jobs/Cli tests that fail under it (the initial run is refused).

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/M365/BriefVerb.cs` lines 3, 44-45
- `src/Zyggy.Core/M365/Runs/BriefRun.cs` lines 14, 34-35, 238, 345, 417-431

## Survivors

None.
