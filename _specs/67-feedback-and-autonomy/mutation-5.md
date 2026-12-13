# Mutation check: 5

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 4, survived 0, no coverage 0, timeout 0)
outside the slice: 214 (not scored)

- Base: `8950a6d`
- Threshold: 80%
- Report: `artifacts/mutation/5/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Bus/JobRequest.cs` lines 290-291, 293

## Survivors

None.
