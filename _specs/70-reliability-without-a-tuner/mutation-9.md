# Mutation check: 9

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 34, survived 0, no coverage 0, timeout 4)
outside the slice: 832 (not scored)

- Base: `d20113f`
- Threshold: 80%
- Report: `artifacts/mutation/9/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Bus/MandateRules.cs` lines 201, 396, 459, 527-528, 618-628, 631, 634, 638-673
- `src/Zyggy.Core/Supervision/SupervisorSummary.cs` lines 62-73
- `src/Zyggy.Core/Supervision/SupervisorWake.cs` lines 552-569

## Survivors

None.
