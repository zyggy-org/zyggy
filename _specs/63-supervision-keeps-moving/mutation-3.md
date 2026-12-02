# Mutation check: 3

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 8, survived 0, no coverage 0, timeout 0)
outside the slice: 504 (not scored)

- Base: `8d985d9e8454`
- Threshold: 80%
- Report: `artifacts/mutation/3/` (not committed)

## How this run was made

- As in slice 2: the slice's changed lines are Cli code that only the integration tests reach, so Stryker got `Zyggy.Integration` with `--test-filter "FullyQualifiedName~MandateGrantSupervisionTests"` (fewer tests that can kill a mutant, never more).

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/MandateCommand.cs` lines 11, 240-248, 254-258
- `src/Zyggy.Cli/Commands/SupervisionLine.cs` lines 48-55

## Survivors

None.
