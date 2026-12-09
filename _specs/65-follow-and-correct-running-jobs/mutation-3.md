# Mutation check — slice 3 (the job says what it is doing; the two verbs show it, and the board shows each running job's facts)

**Not run.** The check is `node scripts/mutation-check.mjs --slice 3 --base ac600c0`. This slice was built in a Zyggy job run whose
`allowed_tools` include neither `Bash(node *)` nor `node .claude/hooks/verify.mjs` (the slice gate script). No score and no survivors are
recorded, and nothing here is classified.

These ran instead, with the commands the gate script runs:

- `dotnet build Zyggy.slnx -v q -nologo`: 0 warnings, 0 errors.
- `dotnet test Zyggy.slnx --no-build --filter "Category!=Integration"`: 10092 passed, 0 failed, 61 skipped (Linux-only). Two earlier runs
  of the unit project each had one failure: `DiscoveryLoopTests.RunAsync_ScanThrows_WarnOnceKeepScheduleFirstScanCompleted`, a
  2.5-second polling wait that timed out under full-suite load. It passed when run alone, it failed the same way with every test class of
  this slice excluded, and this slice changes no file in its path.
- `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --no-build --filter "FullyQualifiedName~JobProgressLinesTests"`: 4 passed.
  The first run had 1 failure: the test's own age regex expected seconds where the fixture's job ids are hours old. The product output
  was as specified.
- Beyond the gate: slice 1's `JobProgressNodeTests`, slice 2's `JobProgressLifecycleTests`, `WorkBoardLastReportTests`,
  `WorkStatusCommandTests` and `StatusCommandTests`, together with this slice's class: 54 passed. `dotnet format Zyggy.slnx --verify-no-changes`: no
  changes.

To run the check: on a machine with Node.js, from the branch head, run `dotnet tool restore`, then
`node scripts/mutation-check.mjs --slice 3 --base ac600c0bf087e34a8575794b44fc43347bc93192`. The check rewrites
this file with the score and the survivors to classify. Production files it mutates: `src/Zyggy.Core/Jobs/ProgressLines.cs`,
`src/Zyggy.Core/Jobs/RunProgress.cs`, `src/Zyggy.Core/Envelope/ProgressFields.cs`, `src/Zyggy.Core/Models/StreamJsonReader.cs`,
`src/Zyggy.Core/Bus/BusInventory.Work.cs`, `src/Zyggy.Cli/Commands/StatusCommand.cs`, `src/Zyggy.Cli/Commands/WorkCommand.cs`.
