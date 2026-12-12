# Mutation check: 14

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 92.6% (killed 44, survived 5, no coverage 0, timeout 19)
outside the slice: 1246 (not scored)

- Base: `cfc31b6`
- Threshold: 80%
- Report: `artifacts/mutation/14/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Bus/BusInventory.Supervision.cs` lines 216
- `src/Zyggy.Core/Bus/ServiceCollectionExtensions.cs` lines 50-51, 137, 165, 172-174
- `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs` lines 21-22, 50, 56, 62, 233-235, 240, 246, 248
- `src/Zyggy.Core/Reminders/Reminder.cs` lines 54-58
- `src/Zyggy.Core/Reminders/ReminderDueCheck.cs` lines 1-107
- `src/Zyggy.Core/Supervision/INotifier.cs` lines 3, 9-11
- `src/Zyggy.Core/Supervision/OwnerMailOptions.cs` lines 4-5, 9
- `src/Zyggy.Core/Supervision/SupervisorWake.cs` lines 132, 136, 155-156, 281, 441-442, 447
- `src/Zyggy.Node/NodeHost.cs` lines 212-214, 220, 222-227, 230, 298-299, 302, 309
- `src/Zyggy.Node/ReminderNoticeTimer.cs` lines 6-10, 13, 32-33, 35, 54-55, 61

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Node/NodeHost.cs:220 Logical mutation` | survived | accepted | `&&` to `\|\|` in the instance test differs only when ZYGGY_INSTANCE_DIR is set to an empty string: the follow-up check is then opened, its Graph reader fails and "follow-ups: check off" is logged once; no state changes and no test sets the variable empty |
| `src/Zyggy.Node/NodeHost.cs:230 Conditional (true) mutation` | survived | accepted | test gap: always opening the follow-up check is not observed; without an M365 instance (NoOwnerMailTests) it only logs "check off" once, which no test asserts absent, and with followups.enabled false (FollowUpBounceTests) the store holds no follow-up, so the check makes no Graph call; a test with a stored follow-up and followups.enabled false, or asserting no "check off" line without an instance, would kill it |
| `src/Zyggy.Node/NodeHost.cs:230 Logical mutation` | survived | accepted | `followUps.Enabled \|\| instance`: the same gap as the conditional mutant on this line (follow-ups off with an instance, or on without one) |
| `src/Zyggy.Node/ReminderNoticeTimer.cs:35 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` to `true` inside a hosted service's loop: the generic host runs it without a synchronization context, so the continuation runs the same way for every input |
| `src/Zyggy.Node/ReminderNoticeTimer.cs:55 Logical mutation` | survived | accepted | the "log once" rule of the follow-up reader: with `\|\|` a reader that keeps failing is logged at every one-minute tick; Node_GraphReaderDoesNotOpen_CheckOffLoggedOnceNoGraphCall runs on the real clock for a few seconds, so a second tick never comes; logic unchanged since spec 46 slice 9, only renamed in this slice; a test that advances the clock past a second tick would kill it |

## How it was run

`node scripts/mutation-check.mjs --slice 14 --base cfc31b6 --feature 67-feedback-and-autonomy --test-filter "<filter>"`, on 2026-12-12 in a
job run, 45 min 40 s in total (Zyggy.Core 40 min 56 s, of which about 35 min per-test coverage capture of 10,127 tests and about 5.5 min
for its 53 mutants; Zyggy.Node 4 min 40 s for 15 mutants). The filter runs every unit test (`FullyQualifiedName~Zyggy.Core.Tests.`) and
the slice's seven integration classes, the ones it created or changed: `Node.NoOwnerMailTests`, `Node.FollowUpBounceTests`,
`Node.FollowUpEndToEndTests`, `Node.MemoryRequestWakeTests`, `Node.OwnerViewNodeTests`, `Node.ReminderNoticeTests`,
`Cli.RecallRoundTripTests` (48 tests). Without a filter the run also captured per-test coverage of the whole integration suite, one test
at a time, and did not finish within 120 minutes. Mutants in Zyggy.Core 100 % (53), in Zyggy.Node 66.7 % (15); in the slice's lines
together 92.6 %.
