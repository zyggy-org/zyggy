# Mutation check: 5

<!-- Committed with the slice. 'equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve. -->

mutation: not established by the script — the same tooling failure as slices 1 to 4; 4 of 4 hand mutants killed, 3 lines accepted

- Base: `02d6c3e`
- Threshold: 80%
- Report: none

## Validity (job 01M8HPEDP5DC8KKS5V3YBQZ85N, 2026-11-28)

- `node scripts/mutation-check.mjs --slice 5 --base 02d6c3e` exits 2 at once (`name the feature whose spec the slice builds: --feature <FeatureName> (_specs/<FeatureName>/spec.md must exist)`): the spec is the single file `_specs/62-job-round-trip-friction.md`. Slices 1 and 2 recorded that Stryker.NET, given a temporary pointer, then fails its initial test run; the run was not repeated, and fixing the tooling is outside this slice.
- In its place, each production line the slice changed was mutated by hand, `WorkBoardLastReportTests` run, and the change reverted. Each row names the test(s) that failed for it.

| # | Hand mutant (`BusInventory.Work.cs`) | Result |
|---|---|---|
| A | `LastReportAsync`: `verified.Header.From == machine` dropped | killed: `Work_NewerReportInTheFolderSentByAnotherMachine_ShowsTheMachinesOwn` (Central's report in home-laptop's folder shown) |
| B | `LastReportAsync`: `OrderByDescending` → `OrderBy` | killed: `Work_TwoReportsArchivedAndAnOlderOneLeftLive_…`, `Work_NewestArchivedReportTampered_…` (the 68-hour leftover shown) |
| C | `LastReportAsync`: an unverified candidate accepted (`verified is null \|\| …`) | killed: `Work_NewestArchivedReportTampered_ShowsTheNextThatVerifies` |
| D | `WorkAsync`: no archived report collected (`… && false`) | killed: all three tests |

## Files changed

- `src/Zyggy.Core/Bus/BusInventory.Work.cs`: the archive months read once per `WorkAsync` (report headers only), `LastReportAsync` (live and archived candidates of the machine, newest id first, first verified report from that machine).
- `src/Zyggy.Core/Bus/WorkBoard.cs`: the `LastReport` parameter's documentation.

## Survivors (accepted, for the reviewer)

- `archived.Where(a => a.From == machine)` (the peeked sender filter): removing it leaves the output unchanged, because the verified `From` check rejects another machine's report; it only keeps one `zyggy work` to verifying about one file per machine (Behavior §4). Accepted: an efficiency filter, not observable in the board.
- `peeked?.Type == EnvelopeType.Report` (the archive filter): removing it lets archived context and decision files of the machine become candidates, which the verified `Type` check then rejects. Accepted for the same reason.
- `verified?.Type == EnvelopeType.Report` in `LastReportAsync`: only a verified non-report envelope inside a machine's live `reports/` folder would reach it; no test seeds one (the writer rules keep it out). Accepted.
