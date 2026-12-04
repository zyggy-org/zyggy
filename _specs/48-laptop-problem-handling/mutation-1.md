# Mutation check — slice 1 (Central answers a memory question)

- Base: `fc8bc551c0e8c973fac62b233e0609a089f47961`
- Command: `node scripts/mutation-check.mjs --slice 1 --base fc8bc551c0e8c973fac62b233e0609a089f47961 --feature 48-laptop-problem-handling`
- Result: **not obtained — Stryker.NET failed (exit 4), no report written.**

## What happened

The script needs `_specs/<FeatureName>/spec.md`; spec 48 is the single file `_specs/48-laptop-problem-handling.md`, so a
temporary pointer `spec.md` was placed in this folder for the run and removed afterwards (not committed).

Stryker.NET 5.1.0 (`-t mtp`, the Microsoft Testing Platform runner, marked preview by Stryker) started with `Zyggy.Cli.csproj`
(the first project with changed lines: `DecideCommand.cs`). Its initial test run over both test projects found 1413 tests and
ran for 39 min 47 s, then stopped: "Initial testrun has more than 50% failing tests" (named among them:
`NodeHostJobFlowTests.DoorbellFrozen_SafetyFetchAfterOneMinuteClaimsAndReports`, `SupervisorWakeTests.Wake_SupervisorModelNotAllowed_NoRun_LoggedOnce`,
`P1_WalkingSkeleton.Part1b_SubmitStatusVerify_HumanEntryAndReadOutOverTheRealHost`, `JobModelRefusalWireTests.ModelRefusal_MismatchThenHang_ProcessStoppedAtOnceNotTimeout`).
The same tests pass outside Stryker: the slice gate is green and the neighbouring integration classes (`SupervisorWakeTests`,
`ReadRootTests`, `OwnerViewNodeTests`, `AskDecideCommandTests`, `CentralOwnProjectTests`, `SettingsAppliedTests`) passed 45/45 on
this tree. The failure is the integration suite under Stryker's instrumented build and runner, not the slice's code.

A second attempt limited to the two new Core files against the unit tests only, started from the repository root, was refused
by Stryker ("Test projects cannot be specified when running Stryker in solution context"); the job could not change directory
to run it inside `src/Zyggy.Core` as the script does.

## Survivors

None classified: no mutant was run. The owner decides how the check is obtained for this slice (open question in the job's report).
