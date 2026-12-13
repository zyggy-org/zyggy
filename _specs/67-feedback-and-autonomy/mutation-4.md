# Mutation check: 4

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 97.1% (killed 65, survived 2, no coverage 0, timeout 2)
outside the slice: 5934 (not scored)

- Base: `7e4d508`
- Threshold: 80%
- Report: `artifacts/mutation/4/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/ReportCommand.cs` lines 228-233
- `src/Zyggy.Cli/Commands/StatusCommand.cs` lines 291, 486-487
- `src/Zyggy.Cli/Commands/WorkCommand.cs` lines 146-155
- `src/Zyggy.Core/Bus/BusInventory.Mandates.cs` lines 77-80
- `src/Zyggy.Core/Bus/BusInventory.Supervision.cs` lines 149
- `src/Zyggy.Core/Bus/BusInventory.cs` lines 325
- `src/Zyggy.Core/Bus/BusListener.cs` lines 1131-1132
- `src/Zyggy.Core/Bus/InventoryReport.cs` lines 31-34, 50-51
- `src/Zyggy.Core/Bus/JobReply.cs` lines 52-57
- `src/Zyggy.Core/Bus/MandateRules.cs` lines 122-129, 191
- `src/Zyggy.Core/Envelope/Envelope.cs` lines 231-236, 258
- `src/Zyggy.Core/Envelope/EnvelopeParser.cs` lines 725-742
- `src/Zyggy.Core/Envelope/ReportFields.cs` lines 27-30, 51-52
- `src/Zyggy.Core/Envelope/WorkStatusWording.cs` lines 1-46
- `src/Zyggy.Core/Jobs/JobRunner.cs` lines 775-776
- `src/Zyggy.Core/Supervision/JobWatch.cs` lines 30-31, 337-338

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Bus/BusInventory.Mandates.cs:77 Equality mutation` | survived | accepted | The pre-existing `FilesChanged is { Count: > 0 }` (spec 64's Pushed) on the statement the slice extended with `WorkDone`; covered by spec 64's step-count tests, outside this filter |
| `src/Zyggy.Core/Envelope/WorkStatusWording.cs:40 Equality mutation` | survived | equivalent | `>` vs `>=` at exactly 200 characters: cutting a 200-character line to 200 characters gives the same string |
