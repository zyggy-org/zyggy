# Mutation check: 2

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 83.3% (killed 4, survived 2, no coverage 0, timeout 6)
outside the slice: 814 (not scored)

- Base: `6452d6a`
- Threshold: 80%
- Report: `artifacts/mutation/2/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/SubmitCommand.cs` lines 35, 355
- `src/Zyggy.Core/Bus/MandateBranches.cs` lines 12, 24
- `src/Zyggy.Core/Bus/MandateRules.cs` lines 497, 509
- `src/Zyggy.Core/Envelope/EnvelopeWire.cs` lines 53, 65
- `src/Zyggy.Core/Envelope/MandateFields.cs` lines 58-63

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Cli/Commands/SubmitCommand.cs:35 Object initializer mutation` | survived | accepted | the `--kind` option's help text (Description), shown only by `--help`; no criterion names it and the usage line the spec names is checked |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs:35 String mutation` | survived | accepted | the same help text emptied; help wording only, not behavior |
