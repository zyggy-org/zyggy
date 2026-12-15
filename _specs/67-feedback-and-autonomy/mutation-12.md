# Mutation check: 12

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 8, survived 0, no coverage 0, timeout 0)
outside the slice: 510 (not scored)

- Base: `9e4cc2a`
- Threshold: 80%
- Report: `artifacts/mutation/12/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/MandateCommand.cs` lines 26-31, 132-133, 276-277
- `src/Zyggy.Core/Configuration/SupervisionSettings.cs` lines 45-46

## Survivors

None.
