# Mutation check — slice 4 (the attended session is told of four events)

**Not completed.** The check is `node scripts/mutation-check.mjs --slice 4 --base a55d367`. This slice was built in a Zyggy job run whose
`allowed_tools` include neither `Bash(node *)` nor `node .claude/hooks/verify.mjs` (the slice gate script). No score and no survivors are
recorded, and nothing here is classified.

Tried instead, within `Bash(dotnet *)`: Stryker.NET 5.1.0 directly (`dotnet tool run dotnet-stryker`), from the repository root (the job
may not change directory), so in solution mode: `-t mtp --solution Zyggy.slnx --project Zyggy.Core.csproj --mutate
"**/Supervision/JobWatch.cs"` with a config file holding `test-case-filter: FullyQualifiedName~Zyggy.Core.Tests.` (the MTP runner refuses
`Category!=Integration`; naming `--test-project` is refused in solution mode). It found the 10090 unit tests and started its initial test
run, which had not ended after more than ten minutes, when this slice was committed. Only `JobWatch.cs` was targeted; the slice's other
changed production files were not.

These ran instead, with the commands the gate script runs:

- `dotnet build Zyggy.slnx -v q -nologo`: 0 warnings, 0 errors.
- `dotnet test Zyggy.slnx --no-build --filter "Category!=Integration"`: 10119 passed, 0 failed, 61 skipped (Linux-only).
- `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --no-build --filter "FullyQualifiedName~JobWatchSessionTests"`: 30 passed.
- Beyond the gate: `ReportArrivalPromptAndWatchTests`, `ReportArrivalTurnEndTests` and `Integration.Node.SupervisorWakeTests` (the code
  this slice changes) with this slice's class: 70 passed. `dotnet format Zyggy.slnx --verify-no-changes`: no changes.

To run the check: on a machine with Node.js, from the branch head, run `dotnet tool restore`, then
`node scripts/mutation-check.mjs --slice 4 --base a55d367`. The check rewrites this file with the score and the survivors to classify.
Production files it mutates: `src/Zyggy.Core/Supervision/JobWatch.cs`, `src/Zyggy.Core/Supervision/SupervisorWake.cs`,
`src/Zyggy.Core/Bus/BusInventory.Supervision.cs`, `src/Zyggy.Core/Bus/SessionTaskHook.cs`,
`src/Zyggy.Core/Configuration/NodeConfigurationReader.cs`, `src/Zyggy.Core/Configuration/SupervisionSettings.cs`,
`src/Zyggy.Core/Bus/ServiceCollectionExtensions.cs`, `src/Zyggy.Cli/Commands/WorkCommand.cs`. Most of the slice's behavior is proven by
the integration test, which the default check includes (both test projects).
