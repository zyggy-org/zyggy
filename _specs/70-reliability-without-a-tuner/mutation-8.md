# Mutation check: 8

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 96% (killed 96, survived 4, no coverage 0, timeout 0)
outside the slice: 1391 (not scored)

- Base: `9e7f333`
- Threshold: 80%
- Report: `artifacts/mutation/8/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/MandateCommand.cs` lines 37, 174-227
- `src/Zyggy.Core/Bus/BusInventory.Mandates.cs` lines 89-90
- `src/Zyggy.Core/Bus/MandateRules.cs` lines 146-151
- `src/Zyggy.Core/Bus/MandateSteps.cs` lines 1-147
- `src/Zyggy.Core/Supervision/SupervisorWake.cs` lines 83

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Cli/Commands/MandateCommand.cs:177 Object initializer mutation` | survived | accepted | the `id` argument's help description; only `--help` prints it, and no test reads help text |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:177 String mutation` | survived | accepted | the same help description text |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:178 String mutation` | survived | accepted | the `steps` sub-command's help description; shown only by `--help` |
| `src/Zyggy.Core/Bus/MandateSteps.cs:38 String mutation` | survived | accepted | the message of the internal guard's `ArgumentException`; the verb checks the mandate before it calls, and the unit test asserts the type and parameter name |
