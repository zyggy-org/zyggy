# Mutation check: 9

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 42, survived 0, no coverage 0, timeout 37)
outside the slice: 3076 (not scored)

- Base: `d855cfd`
- Threshold: 80%
- Report: `artifacts/mutation/9/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Bus/AskDecide.cs` lines 45-49, 232
- `src/Zyggy.Core/Bus/BusInventory.Decisions.cs` lines 33-38, 92-109, 157-165
- `src/Zyggy.Core/Bus/BusInventory.Mandates.cs` lines 85, 88, 90-94, 98-106
- `src/Zyggy.Core/Bus/MandateRules.cs` lines 100-105, 203-207, 213-224, 312, 359-366, 435, 530-532
- `src/Zyggy.Core/Envelope/Envelope.cs` lines 401-406
- `src/Zyggy.Core/Envelope/EnvelopeParser.cs` lines 1026-1037
- `src/Zyggy.Core/Envelope/QuestionFields.cs` lines 84-91
- `src/Zyggy.Core/Supervision/SupervisorSummary.cs` lines 52-58
- `src/Zyggy.Core/Supervision/SupervisorWake.cs` lines 508-509

## Survivors

None.
