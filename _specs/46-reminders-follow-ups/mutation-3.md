# Mutation check: 3

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 32, survived 0, no coverage 0, timeout 0)
outside the slice: 244 (not scored)

- Base: `564afec`
- Threshold: 80%
- Report: `artifacts/mutation/3/` (not committed)
- Generated after the build (2026-12-04, final-review fix), in a worktree at the slice commit `36fa9e7` with the current `scripts/mutation-check.mjs`: `--test-project tests/Zyggy.Core.Tests/Zyggy.Core.Tests.csproj --test-filter "FullyQualifiedName~Zyggy.Core.Tests.Reminders|FullyQualifiedName~Zyggy.Core.Tests.Brief"`. The slice's golden files are test data, not mutated.

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Brief/BriefDocument.cs` lines 1-2, 55-63
- `src/Zyggy.Core/Brief/BriefRenderer.cs` lines 4-5, 16-18, 49, 58, 150-183
- `src/Zyggy.Core/Reminders/Reminder.cs` lines 43-45

## Survivors

None.
