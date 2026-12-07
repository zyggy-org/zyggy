# Mutation check: 6

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 95.5% (killed 35, survived 2, no coverage 0, timeout 7)
outside the slice: 1240 (not scored)

- Base: `5fcb9c7`
- Threshold: 80%
- Report: `artifacts/mutation/6/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Configuration/NodeConfiguration.cs` lines 78-80
- `src/Zyggy.Core/Configuration/NodeConfigurationReader.cs` lines 239, 270, 669-713
- `src/Zyggy.Core/Configuration/ReminderSettings.cs` (whole file, new in the slice)
- `src/Zyggy.Node/NodeHost.cs` lines 19, 21, 201-220
- `src/Zyggy.Node/ReminderNoticeTimer.cs` (whole file, new in the slice)

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Node/ReminderNoticeTimer.cs:28 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true` on the due check: a `BackgroundService` in the generic host has no synchronization context, so the continuation runs the same way either way. |
| `src/Zyggy.Node/ReminderNoticeTimer.cs:29 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true` on the minute's delay: same reason, no synchronization context. |

The seven timeouts are killed mutants in effect (the run did not end, so a test observed the change). The run was limited to the slice's tests with `--test-filter "FullyQualifiedName~ReminderNoticeTests|FullyQualifiedName~NodeConfigurationReaderTests|FullyQualifiedName~ReminderDue"`: Stryker.NET's initial run over the whole integration suite failed on four unrelated integration tests (discovery health, job refusal, host startup, concurrent writers) and produced no score.
