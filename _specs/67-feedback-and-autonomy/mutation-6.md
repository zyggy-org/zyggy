# Mutation check: 6

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 6, survived 0, no coverage 0, timeout 0)
outside the slice: 220 (not scored)

- Base: `a39019d`
- Threshold: 80%
- Report: `artifacts/mutation/6/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Bus/MandateRules.cs` lines 94-99, 288, 314-319

## Survivors

None.
