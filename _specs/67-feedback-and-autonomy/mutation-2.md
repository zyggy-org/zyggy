# Mutation check: 2

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 97.7% (killed 42, survived 1, no coverage 0, timeout 1)
outside the slice: 750 (not scored)

- Base: `75f3cd7`
- Threshold: 80%
- Report: `artifacts/mutation/2/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Jobs/Hook/HookDecision.cs` lines 33-47
- `src/Zyggy.Core/Jobs/JobHookVerb.cs` lines 15-16, 76-77, 80-81
- `src/Zyggy.Core/Jobs/JobRunner.cs` lines 458, 806-809, 822-824, 829-834, 836, 840-875, 878-880, 888, 892

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Jobs/JobHookVerb.cs:81 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` flipped to `true` on the stderr write: the verb runs in a console process without a synchronization context, so where the continuation runs cannot be observed |
