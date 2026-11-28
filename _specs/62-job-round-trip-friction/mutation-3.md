# Mutation check: 3

<!-- Committed with the slice. 'equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve. -->

mutation: not established by the script — the same tooling failure as slices 1 and 2; 11 of 11 hand mutants killed

- Base: `e93ca95`
- Threshold: 80%
- Report: none

## Validity (job 01M8HKE0K5ZG046YY7ZH1CFX5F, 2026-11-28)

- `node scripts/mutation-check.mjs --slice 3 --base e93ca95` exits 2 at once: the spec is a single file (`_specs/62-job-round-trip-friction.md`) and the script needs `_specs/<Feature>/spec.md`. With a temporary pointer, slices 1 and 2 recorded that Stryker.NET then fails its initial test run after about 15 minutes (`mutation-1.md`, `mutation-2.md`, Validity). The run was not repeated; fixing the tooling is outside this slice.
- In its place, each production line the slice changed was mutated by hand, the tests that guard it run, and the change reverted:

| # | Hand mutant | Result |
|---|---|---|
| 1 | `ReportSummary.Cut`: `whole.Length <= MaxCharacters` → `<` | killed: `ReportSummaryTests.Cut_AtMost2000_WholeTextNoAttachment(2000)` |
| 2 | `Cut`: surrogate back-off removed (always 2,000 shown) | killed: `Cut_InsideSurrogatePair_BacksOffOneUnitAndCountsIt` |
| 3 | `Cut`: `bytes.Length <= maxAttachmentBytes` → `<` | killed: `Cut_ExactlyAttachmentCap_Attached` |
| 4 | `Cut`: always a `\n` before the cut line | killed: `Cut_ShownTextEndsWithNewline_NoBlankLineBeforeCutLine` |
| 5 | `Cut`: attachment never returned | killed: `Cut_Above2000_WholeTextAttachedAsReportMd`, `Cut_ExactlyAttachmentCap_Attached`, `JobRunnerFetchTests.RunAsync_ModelReportAbove2000Characters_AttachedWholeBodyCut` |
| 6 | `JobRunner`: cap `policy.FetchMaxBytes` → `int.MaxValue` | killed: `JobRunnerFetchTests.RunAsync_ModelReportAboveFetchMaxBytes_NotAttachedBodySaysNotKept` |
| 7 | `JobRunner` withdrawn body: `text.Summary` → empty | killed: `WithdrawnRunTests.RunAsync_WithdrawnWhileTheModelRuns_FailedWithdrawnWithPartialText` |
| 8 | `JobRunner.Map`: `Attachment = text.Attachment` → `null` | killed: `JobRunnerFetchTests.RunAsync_ModelReportAbove2000Characters_AttachedWholeBodyCut` |
| 9 | `BusInventory.TraceAsync`: `AttachedBytes` → `null` | killed: both long-report rows of `ReportCutTests` |
| 10 | `ReportCommand.Render`: attached line not appended | killed: `ReportCutTests.ReportCut_LongReport_ReportVerbPrintsAttachedLineAndBodyEndsWithCutLine` |
| 11 | `StatusCommand.RenderTrace`: attached line not appended | killed: `ReportCutTests.ReportCut_LongReport_StatusIdPrintsAttachedLine` |

## Files changed

- `src/Zyggy.Core/Jobs/ReportSummary.cs`: `Cut` and `ReportText` (new); `Extract` removed (its only callers now use `Cut` over `ExtractWhole`).
- `src/Zyggy.Core/Jobs/JobRunner.cs`: the summary and `report.md` come from one `Cut`, capped by `jobs.fetchMaxBytes`, for the mapped and the withdrawn body.
- `src/Zyggy.Core/Bus/BusInventory.cs`, `src/Zyggy.Core/Bus/InventoryReport.cs`: `EnvelopeTrace.AttachedBytes`.
- `src/Zyggy.Cli/Commands/ReportCommand.cs`, `src/Zyggy.Cli/Commands/StatusCommand.cs`: the `attached:` line.

## Survivors

None of the hand mutants survived. One redundant condition (`file_name` set, in `AttachedBytes`) was removed instead of mutated: `AttachedLine` already requires the file name, so no test could observe it.
