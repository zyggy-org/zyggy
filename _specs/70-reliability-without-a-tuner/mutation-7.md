# Mutation check: 7

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 82% (killed 50, survived 11, no coverage 0, timeout 0)
outside the slice: 969 (not scored)

- Base: `eb9fc92`
- Threshold: 80%
- Report: `artifacts/mutation/7/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Bus/BusInventory.Mandates.cs` lines 111-113, 118
- `src/Zyggy.Core/Bus/BusInventory.Supervision.cs` lines 72-83, 85, 87
- `src/Zyggy.Core/Bus/MandateRules.cs` lines 224-229, 364-412
- `src/Zyggy.Core/Supervision/SupervisorStep.cs` lines 18-20, 83, 95-102
- `src/Zyggy.Core/Supervision/SupervisorWake.cs` lines 67-69, 284-285, 535-550, 580-584, 663-664

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Bus/BusInventory.Supervision.cs:75 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` to `true`: the same result, only the continuation's context differs |
| `src/Zyggy.Core/Bus/BusInventory.Supervision.cs:87 Object initializer mutation` | survived | accepted | the `Memory` flag of a memory question, unchanged from before this slice; the memory tests are outside this slice's filter |
| `src/Zyggy.Core/Bus/MandateRules.cs:375 Statement mutation` | survived | accepted | null guard of an internal rule; every caller passes a ledger it just read |
| `src/Zyggy.Core/Bus/MandateRules.cs:399 Statement mutation` | survived | accepted | the same null guard on the bound |
| `src/Zyggy.Core/Bus/MandateRules.cs:407 Logical mutation` | survived | accepted | a kind pattern of the bound whose change no row under the filter tells apart (the rows with run escalate and refuse and with session next are covered); for the reviewer to judge |
| `src/Zyggy.Core/Bus/MandateRules.cs:411 Equality mutation` | survived | accepted | the `>` of a reported job's id time against the decision; a job id exactly at a decision's millisecond does not happen on the bus (ids are minted after the decision) |
| `src/Zyggy.Core/Supervision/SupervisorWake.cs:582 Null coalescing mutation (left to right)` | survived | accepted | the node's own escalate on a decision event goes to what that decision settled; the integration tests assert it (the escalate replies to the report), but the mutant runs inside the host's background wake, where Stryker's per-test coverage does not see it; for the reviewer to judge |
| `src/Zyggy.Core/Supervision/SupervisorWake.cs:582 Null coalescing mutation (remove left)` | survived | accepted | as above |
| `src/Zyggy.Core/Supervision/SupervisorWake.cs:582 Null coalescing mutation (remove right)` | survived | accepted | as above |
| `src/Zyggy.Core/Supervision/SupervisorWake.cs:584 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` to `true`: the same result |
| `src/Zyggy.Core/Supervision/SupervisorWake.cs:664 Statement mutation` | survived | equivalent | the run-started log line only; no behavior reads it |
