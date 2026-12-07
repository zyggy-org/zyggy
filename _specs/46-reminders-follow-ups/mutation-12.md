# Mutation check: 12

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 22, survived 0, no coverage 0, timeout 0)
outside the slice: 552 (not scored)

- Base: `015340a`
- Threshold: 80%
- Report: `artifacts/mutation/12/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Brief/BriefDocument.cs` lines 22-23, 25
- `src/Zyggy.Core/Brief/BriefFollowUps.cs` lines 7-9, 22, 25-27
- `src/Zyggy.Core/Brief/BriefRenderer.cs` lines 185-186, 195
- `src/Zyggy.Core/Reminders/FollowUp.cs` lines 32-37
- `src/Zyggy.Core/Reminders/FollowUpCapture.cs` lines 21-22, 85, 87-90, 93-106
- `src/Zyggy.Core/Reminders/FollowUpStore.cs` lines 116, 178

## Survivors

None.

The run was limited to the slice's tests and the follow-up and brief tests around them with `--test-filter "FullyQualifiedName~FollowUpEndToEndTests|FullyQualifiedName~BriefRendererFollowUpTests|FullyQualifiedName~BriefFollowUpsTests|FullyQualifiedName~FollowUpBounceCaptureTests|FullyQualifiedName~BriefRendererReminderTests|FullyQualifiedName~BriefRunTests|FullyQualifiedName~FollowUpBounceTests|FullyQualifiedName~FollowUpReply"` (an unfiltered run over the full integration suite does not finish in 10 minutes, as in slices 6, 9 and 11). A first run scored 95.5% with one survivor, `FollowUpCapture.cs:99` `FirstOrDefault()` → `First()` (a send with no recipient address would then throw); the test `Log_NoRecipientAddress_FollowUpWithoutName` was added and killed it.
