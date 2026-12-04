# Mutation check: 6

<!-- Committed with the slice. 'equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve. -->

mutation: not established by the script — the same tooling failure as slices 1 to 5; 6 of 6 hand mutants killed, 2 lines accepted

- Base: `8685ae8`
- Threshold: 80%
- Report: none

## Validity (job 01M8HQ8GVXVJHBMF4FDDTFXW7X, 2026-11-28)

- `node scripts/mutation-check.mjs --slice 6 --base 8685ae8d2609171a1d2eb4ba91103dfedc40bf67` exits 2 at once (`name the feature whose spec the slice builds: --feature <FeatureName> (_specs/<FeatureName>/spec.md must exist)`): the spec is the single file `_specs/62-job-round-trip-friction.md`. Slices 1 and 2 recorded that Stryker.NET, given a temporary pointer, then fails its initial test run; the run was not repeated, and fixing the tooling is outside this slice.
- In its place, each production line the slice changed was mutated by hand, the tests named below run, and the change reverted. Each row names the test(s) that failed for it.

| # | Hand mutant | Result |
|---|---|---|
| A | `DiscoveryLoop.RescanUnlessScannedSinceAsync`: `<` → `<=` (a scan that started at the claim no longer counts) | killed: `RescanUnlessScannedSince_LastScanStartRelativeToClaim_ScansOnlyWhenOlder(0, 1)`, `RescanUnlessScannedSince_TwoMissesDuringOneRescan_ShareIt` |
| B | `DiscoveryLoop.TryRunCycleAsync`: the cycle's start recorded when the cycle begins instead of when it ends | killed: `RescanUnlessScannedSince_TwoMissesDuringOneRescan_ShareIt` (the second miss returned before the shared scan ended) |
| C | `DiscoveryLoop.TryRunCycleAsync`: the cycle's start never recorded (`long.MinValue`) | killed: `…ScansOnlyWhenOlder(-60, 1)`, `…ScansOnlyWhenOlder(0, 1)`, `…TwoMissesDuringOneRescan_ShareIt` |
| D | `JobRunner`: the `Check: "unknown name"` guard dropped (every refusal rescans) | killed: `RunAsync_RefusedForAnotherCheck_NoRescan("outside")`, `("no-claude")` |
| E | `JobRunner`: pre-flight not run again after the rescan | killed: `RunAsync_NameFoundOnlyAfterRescan_RunsInResolvedPath` |
| F | `DiscoveryTimer`: `runner.RescanOnMiss = null` (the Node wiring dropped) | killed: `RescanOnMissTests.JobByNameAddedAfterLastScan_RunsWithoutRestart`, `RescanOnMissTests.UnknownName_RejectedAfterOneRescan` |

## Files changed

- `src/Zyggy.Core/Registry/DiscoveryLoop.cs`: `RescanUnlessScannedSinceAsync` and the start of the last finished cycle.
- `src/Zyggy.Core/Jobs/JobRunner.cs`: `RescanOnMiss`, the second pre-flight after it, one Information line.
- `src/Zyggy.Node/DiscoveryTimer.cs`, `src/Zyggy.Node/NodeHost.cs`: the runner's rescan wired to the node's discovery loop.
- `src/Zyggy.Core/README.md`, `src/Zyggy.Node/README.md`: the runbook row and the routing paragraph.

## Survivors (accepted, for the reviewer)

- `JobRunner`: `rescan(started, ct)` → `rescan(_clock.GetUtcNow(), ct)`: the runner's clock does not move between the run's start and pre-flight in the unit tests, so both values are equal there. In production the two differ by the policy read and one pre-flight (milliseconds); either is after the claim. Accepted.
- `JobRunner.LogRescanOnMiss`: removing the log line changes no report or state; tests do not assert on log text (tests.md). Accepted.
