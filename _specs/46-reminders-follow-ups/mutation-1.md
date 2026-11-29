# Mutation check: 1

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 309, survived 0, no coverage 0, timeout 82)
outside the slice: 0 (not scored)

- Base: `09ba404`
- Threshold: 80%
- Report: `artifacts/mutation/1/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Reminders/RemindArguments.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Reminders/RemindVerb.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Reminders/Reminder.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Reminders/ReminderDue.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Reminders/ReminderLock.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Reminders/ReminderPaths.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Reminders/ReminderStore.cs` (whole file, new in the slice)

## Survivors

None.
