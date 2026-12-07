# Mutation check: 4

<!-- Committed with the slice. 'equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve. -->

mutation: not established by the script — the same tooling failure as slices 1 to 3; 15 of 15 hand mutants killed, 3 lines accepted

- Base: `a32fe90`
- Threshold: 80%
- Report: none

## Validity (job 01M8HN3QQ0SK8NFVSJSNDN139D, 2026-11-28)

- `node scripts/mutation-check.mjs --slice 4 --base a32fe90…` exits 2 at once (`name the feature whose spec the slice builds: --feature <FeatureName> (_specs/<FeatureName>/spec.md must exist)`): the spec is the single file `_specs/62-job-round-trip-friction.md`. Slices 1 and 2 recorded that Stryker.NET, given a temporary pointer, then fails its initial test run; the run was not repeated, and fixing the tooling is outside this slice.
- In its place, each production line the slice changed was mutated by hand, `ReportArrivalPromptAndWatchTests` run, and the change reverted. Mutants with distinct killing tests were applied together; each row names the test (or theory row) that failed for it.

| # | Hand mutant | Result |
|---|---|---|
| 1 | `SessionTaskHook.TakeArrivals`: `!_settings.Enabled` check removed | killed: `HookPrompt_StatusesOff_NothingAndTheReportStaysPending` |
| 2 | `TakeArrivals`: stop-marker check removed | killed: `HookPrompt_OwnerStoppedSupervision_NothingAndTheReportStaysPending` |
| 3 | `WatchArrivalsAsync`: gives up at its first empty look | killed: `Watch_ArrivalRecordedWhileItWaits_…`, `Watch_NothingArrivesInsideTheTimeout_ExitThreeSilently` |
| 4 | `WatchArrivalsAsync`: waits twice its timeout | killed: `Watch_NothingArrivesInsideTheTimeout_ExitThreeSilently` |
| 5 | `SessionTaskRules.PromptJson`: `hookEventName` `Stop` | killed: `HookPrompt_OnCentralWithArrivedReports_…` |
| 6 | `WorkCommand.WatchAsync`: Central check removed | killed: `WatchOrHookPrompt_OnAnotherMachine_…(--watch)` |
| 7 | `WorkCommand.HookPromptAsync`: Central check removed | killed: `WatchOrHookPrompt_OnAnotherMachine_…(--hook prompt)` |
| 8 | `HookPromptAsync`: `ZYGGY_HOOKS=off` ignored | killed: `HookPrompt_HooksOff_NothingAndTheReportStaysPending` |
| 9 | `WatchAsync`: notice not printed | killed: `Watch_ArrivalRecordedWhileItWaits_…`, `Watch_ArrivalAlreadyPendingWithTheLongestTimeout_ExitZeroAtOnce` |
| 10 | `WatchAsync`: `minutes is < 1` → `< 0` | killed: `WatchOrHook_UsageError_…(--watch --timeout 0)` |
| 11 | `WatchAsync`: `> MaxWatchMinutes` → `>=` | killed: `Watch_ArrivalAlreadyPendingWithTheLongestTimeout_ExitZeroAtOnce` |
| 12 | `HookPromptAsync`: any `--hook` name accepted | killed: `WatchOrHook_UsageError_…(--hook turn)` |
| 13 | `--timeout` without `--watch` accepted | killed: `WatchOrHook_UsageError_…(--timeout 5)` |
| 14 | `--hook` and `--watch` left out of the mode count | killed: `WatchOrHook_UsageError_…(--watch --waiting)`, `(…--hook prompt --watch)` |
| 15 | `WatchAsync`: exit 3 after the timeout → 0 | killed: `Watch_NothingArrivesInsideTheTimeout_ExitThreeSilently` |

## Files changed

- `src/Zyggy.Core/Bus/SessionTaskHook.cs`: `ReportsArrivedAtPrompt`, `WatchArrivalsAsync`, `TakeArrivals`.
- `src/Zyggy.Core/Bus/SessionTaskRules.cs`: `PromptJson` (the UserPromptSubmit answer, `hookSpecificOutput.additionalContext`).
- `src/Zyggy.Cli/Commands/WorkCommand.cs`: `--hook prompt`, `--watch`, `--timeout`; `src/Zyggy.Cli/ExitCodes.cs`: `NothingArrived` (3).

## Survivors (accepted, for the reviewer)

- `DefaultWatchMinutes = 60`: a changed default is seen only by a 60-minute wait without `--timeout`; no test drives one. Accepted: the value is the spec's, and the README states it.
- `WatchEvery = 2 s`: the look interval; the tests drive the fake clock in 5-second steps, so any interval up to that passes. Accepted: no criterion names the interval.
- `HookPromptAsync` exits 0 when `node.json` cannot be read: no test runs the hook without a configuration. Accepted: it keeps the owner's prompt from being held up, as every other hook mode does.
