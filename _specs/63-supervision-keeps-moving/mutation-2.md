# Mutation check: 2

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 96.2% (killed 23, survived 1, no coverage 0, timeout 2)
outside the slice: 877 (not scored)

- Base: `f0af1e5`
- Threshold: 80%
- Report: `artifacts/mutation/2/` (not committed)

## How this run was made

- The first run, with both test projects and every test, was stopped at the 10-minute background limit in Stryker's initial test run (slice 1 saw 20 minutes for that run). The slice's changed lines are Cli code that only the integration tests reach, so this run gave Stryker `Zyggy.Integration` with `--test-filter "FullyQualifiedName~SupervisionHealthCommandTests|FullyQualifiedName~WorkStatusCommandTests.Work_NothingLive_SaysSo"`. That means fewer tests that can kill a mutant, never more.
- A run before this one had 4 mutants with no coverage (the scan-failure catch and the non-loopback health URL catch). Two tests were added for them: `MandateShow_ScanFails_ProjectNotFoundWithScanFailed` and `MandateShow_NonLoopbackHealthUrl_NodeNotAnswering`.

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/MandateCommand.cs` lines 284-290
- `src/Zyggy.Cli/Commands/SupervisionLine.cs` (whole file, new in the slice)
- `src/Zyggy.Cli/Commands/WorkCommand.cs` lines 195-201

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Cli/Commands/SupervisionLine.cs:56 Block removal mutation` | survived | equivalent | The removed block is the catch's `return null;`; Stryker's mutated method then returns `default`, which is `null` too: same result for every input. |
