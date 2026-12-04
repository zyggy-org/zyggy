# Mutation check: 5

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 92.8% (killed 63, survived 5, no coverage 0, timeout 1)
outside the slice: 0 (not scored)

- Base: `d668d3ec0819`
- Threshold: 80%
- Report: `artifacts/mutation/5/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Reminders/ReminderDueNotices.cs` (whole file, new in the slice)

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Reminders/ReminderDueNotices.cs:56 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true` on `MarkDueAsync`: no synchronization context exists in the Node host or the tests, so the continuation runs the same way either way. |
| `src/Zyggy.Core/Reminders/ReminderDueNotices.cs:64 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true` on `NotifyAsync`: same reason, no synchronization context. |
| `src/Zyggy.Core/Reminders/ReminderDueNotices.cs:83 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true` on `MarkNotifiedAsync`: same reason, no synchronization context. |
| `src/Zyggy.Core/Reminders/ReminderDueNotices.cs:117 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true` on the lock in `MarkDueAsync`: same reason, no synchronization context. |
| `src/Zyggy.Core/Reminders/ReminderDueNotices.cs:144 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true` on the lock in `MarkNotifiedAsync`: same reason, no synchronization context. |

The one timeout is a killed mutant in effect (the run did not end, so a test observed the change).
