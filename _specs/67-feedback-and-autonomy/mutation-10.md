# Mutation check: 10

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 93.5% (killed 43, survived 3, no coverage 0, timeout 0)
outside the slice: 1209 (not scored)

- Base: `5d9b5f6`
- Threshold: 80%
- Report: `artifacts/mutation/10/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/CliApplication.cs` lines 72
- `src/Zyggy.Cli/Commands/SubmitCommand.cs` lines 309-314, 320-333
- `src/Zyggy.Cli/Commands/WallsCommand.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Registry/DiscoveryScanner.Content.cs` lines 170-205
- `src/Zyggy.Core/Registry/DiscoveryScanner.cs` lines 363, 366, 372-397
- `src/Zyggy.Core/Registry/KnownWalls.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Registry/RegistryDocument.cs` lines 296-301, 498-510
- `src/Zyggy.Core/Registry/RegistryProject.cs` lines 21-26, 37-38, 59-63

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Cli/Commands/WallsCommand.cs:16 String mutation` | survived | accepted | the verb's `--help` description; no behavior depends on it and no other verb's help text is tested |
| `src/Zyggy.Core/Registry/DiscoveryScanner.cs:363 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` to `true`: the scan has no synchronization context, so no test can observe it |
| `src/Zyggy.Core/Registry/DiscoveryScanner.cs:392 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` to `true` on the origin check: same as above |
