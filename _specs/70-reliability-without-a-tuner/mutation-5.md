# Mutation check: 5

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 92.6% (killed 22, survived 2, no coverage 0, timeout 3)
outside the slice: 597 (not scored)

- Base: `9212fb6`
- Threshold: 80%
- Report: `artifacts/mutation/5/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/DecideCommand.cs` lines 251-258
- `src/Zyggy.Core/Bus/BusInventory.Decisions.cs` lines 39-50, 127-128, 138-162, 169, 176, 183, 192, 199, 201-203, 211, 215

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Bus/BusInventory.Decisions.cs:199 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` to `true`: the CLI and the node have no synchronization context, so the continuation runs the same either way |
| `src/Zyggy.Core/Bus/BusInventory.Decisions.cs:215 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` to `true`: as above |
