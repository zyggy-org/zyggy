# Mutation check: 10

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 93.7% (killed 98, survived 6, no coverage 2, timeout 21)
outside the slice: 4246 (not scored)

- Base: `300a5e9`
- Threshold: 80%
- Report: `artifacts/mutation/10/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/MandateCommand.cs` lines 40, 245-283, 488-489, 542, 545
- `src/Zyggy.Core/Bus/AskDecide.cs` lines 52-57, 241
- `src/Zyggy.Core/Bus/BusInventory.Mandates.cs` lines 120
- `src/Zyggy.Core/Bus/MandateRules.cs` lines 237-262, 637, 684
- `src/Zyggy.Core/Bus/MandateSteps.cs` lines 57
- `src/Zyggy.Core/Bus/MandateVerbs.cs` lines 294-385
- `src/Zyggy.Core/Envelope/Envelope.cs` lines 413-418
- `src/Zyggy.Core/Envelope/EnvelopeParser.cs` lines 1069-1080
- `src/Zyggy.Core/Envelope/QuestionFields.cs` lines 97-102
- `src/Zyggy.Core/Jobs/Hook/HookDecision.cs` lines 31-36
- `src/Zyggy.Core/Jobs/Hook/JobHookPolicy.cs` lines 88-93
- `src/Zyggy.Core/Jobs/Hook/ShellCommand.cs` lines 25, 248-264

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Cli/Commands/MandateCommand.cs:250 Boolean mutation` | survived | accepted | `Required = false` on `--jobs`: binds 0, refused by the 1-to-4 rule |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:251 String mutation` | survived | accepted | Help text |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:252 String mutation` | no coverage | accepted | Help text |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:542 String mutation` | survived | accepted | The "not pushed yet" branch of every mandate verb (a push deferred by a busy remote); not reached against the bare repo |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:545 String mutation` | no coverage | accepted | Same deferred-push branch |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:314 String mutation` | survived | accepted | Off-Central refusal; targeted by `ExtendAsync_OnALaptop_RefusedMachine_NothingRead` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:314 String mutation` | survived | accepted | Off-Central refusal; targeted by `ExtendAsync_OnALaptop_RefusedMachine_NothingRead` (re-run pending) |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:319 String mutation` | survived | accepted | `--jobs` refusal text; asserted exactly by `ExtendAsync_JobsOutsideOneToFour_Refused_NothingWritten` (re-run pending) |
