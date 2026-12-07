# Mutation check: 9

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 86.7% (killed 2, survived 2, no coverage 0, timeout 11)
outside the slice: 495 (not scored)

- Base: `b049803b7b25`
- Threshold: 80%
- Report: `artifacts/mutation/9/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Bus/ServiceCollectionExtensions.cs` lines 204-208
- `src/Zyggy.Node/NodeHost.cs` lines 203-204, 209, 221-222, 288-302
- `src/Zyggy.Node/ReminderNoticeTimer.cs` lines 8-10, 12-16, 21-24, 39-43, 53-69, 72-74

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Node/ReminderNoticeTimer.cs:41 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true` on the follow-up check: a `BackgroundService` in the generic host has no synchronization context, so the continuation runs the same way either way (as slice 6's two survivors). |
| `src/Zyggy.Node/ReminderNoticeTimer.cs:61 Logical mutation` | survived | accepted | `check is null && error != _openError` → `||`: differs only when the reader first fails and then opens at a later tick (an extra "check off" line on recovery). Not reachable in one integration run without changing the instance between real one-minute ticks; the once-per-failure log is shown by `Node_GraphReaderDoesNotOpen_CheckOffLoggedOnceNoGraphCall`. |

The run was limited to the slice's tests with `--test-filter "FullyQualifiedName~FollowUpBounceTests|FullyQualifiedName~ReminderNoticeTests"`, as in slice 6 (the full integration suite under Stryker.NET does not produce a score). The eleven timeouts are killed mutants in effect.
