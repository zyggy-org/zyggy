# Mutation check — slice 4 (the attended session is told of four events)

**Partly run.** The check is `node scripts/mutation-check.mjs --slice 4 --base a55d367`. This slice was built in a Zyggy job run whose
`allowed_tools` include neither `Bash(node *)` nor `node .claude/hooks/verify.mjs` (the slice gate script), so the script did not run.

Run instead, within `Bash(dotnet *)`: Stryker.NET 5.1.0 directly (`dotnet tool run dotnet-stryker`), from the repository root (the job may
not change directory), so in solution mode: `-t mtp --solution Zyggy.slnx --project Zyggy.Core.csproj --mutate "**/Supervision/JobWatch.cs"`
with a config file holding `test-case-filter: FullyQualifiedName~Zyggy.Core.Tests.` (the MTP runner refuses `Category!=Integration`;
`--test-project` is refused in solution mode). So: the unit tests only, against the whole of `JobWatch.cs` (new in this slice).

- Mutants tested: 127 in `src/Zyggy.Core/Supervision/JobWatch.cs`.
- **Mutation score: 100.00 %.** No survivor, no mutant without coverage: nothing to classify.

Not mutated: the slice's other changed production files (`SupervisorWake.cs`, `BusInventory.Supervision.cs`, `SessionTaskHook.cs`,
`NodeConfigurationReader.cs`, `SupervisionSettings.cs`, `ServiceCollectionExtensions.cs`, `WorkCommand.cs`). Their behavior is proven by
the integration test `JobWatchSessionTests` (30 rows), which this run did not include. The full check, on a machine with Node.js:
`dotnet tool restore`, then `node scripts/mutation-check.mjs --slice 4 --base a55d367`.

The gate commands, run by hand:

- `dotnet build Zyggy.slnx -v q -nologo`: 0 warnings, 0 errors.
- `dotnet test Zyggy.slnx --no-build --filter "Category!=Integration"`: 10119 passed, 0 failed, 61 skipped (Linux-only).
- `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --no-build --filter "FullyQualifiedName~JobWatchSessionTests"`: 30 passed.
- Beyond the gate: `ReportArrivalPromptAndWatchTests`, `ReportArrivalTurnEndTests` and `Integration.Node.SupervisorWakeTests` with this
  slice's class: 70 passed. `dotnet format Zyggy.slnx --verify-no-changes`: no changes.
