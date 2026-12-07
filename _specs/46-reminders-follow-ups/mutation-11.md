# Mutation check: 11

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 95.1% (killed 39, survived 2, no coverage 0, timeout 0)
outside the slice: 714 (not scored)

- Base: `be997b2`
- Threshold: 80%
- Report: `artifacts/mutation/11/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Brief/BriefDocument.cs` lines 20-25, 67-69
- `src/Zyggy.Core/Brief/BriefFollowUps.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Brief/BriefRenderer.cs` lines 150-152, 158-159, 172, 174, 185-196
- `src/Zyggy.Core/M365/Runs/BriefRun.cs` lines 238, 345, 413-418, 420, 423-427, 434-453

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Brief/BriefFollowUps.cs:13 Statement mutation` | survived | accepted | The `ArgumentNullException.ThrowIfNull(items)` guard removed: a null store list would then fail with a `NullReferenceException` instead. The only caller passes a loaded store's items, never null; a guard-clause test adds nothing the spec asks for (R-1). |
| `src/Zyggy.Core/Brief/BriefFollowUps.cs:14 Statement mutation` | survived | accepted | The same for `ThrowIfNull(zone)`: the caller passes the session's zone, never null. |

The run was limited to the slice's tests and the brief run's own unit tests with `--test-filter "FullyQualifiedName~FollowUpEndToEndTests|FullyQualifiedName~BriefRendererFollowUpTests|FullyQualifiedName~BriefFollowUpsTests|FullyQualifiedName~BriefRendererReminderTests|FullyQualifiedName~BriefRemindersTests|FullyQualifiedName~BriefRunTests"` (an unfiltered run over the full integration suite did not finish in 10 minutes and was stopped, as in slices 6 and 9). `BriefRunTests` is in the filter because the slice moved two existing lines into `BriefRun`'s changed range — the 24-hour fallback when there is no previous brief and `ideas_cap: 0` — which its tests cover. A first filtered run without it, and without the no-recipient and both-stores-unreadable tests, scored 80.5% with 2 mutants not covered; those two tests were added and killed them.
