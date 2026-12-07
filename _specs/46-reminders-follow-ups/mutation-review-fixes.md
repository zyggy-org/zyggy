# Mutation check: review-fixes

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 97% (killed 32, survived 1, no coverage 0, timeout 0)
outside the slice: 375 (not scored)

- Base: `d8efa3b`
- Threshold: 80%
- Report: `artifacts/mutation/review-fixes/` (not committed)
- The final-review fixes after slice 12 (2026-12-04): the null guards of the `RemindVerb` and `FollowUpVerb` public constructors and the field rename they need. Run with `--test-project tests/Zyggy.Core.Tests/Zyggy.Core.Tests.csproj --test-filter "FullyQualifiedName~Zyggy.Core.Tests.Reminders" --files src/Zyggy.Core/Reminders/RemindVerb.cs src/Zyggy.Core/Reminders/FollowUpVerb.cs`. The first run left `RemindVerb.cs` `Zone()`'s `&&` → `||` alive (an empty `ZYGGY_TIMEZONE` would be looked up instead of reported as not set); a test with an empty value now kills it.

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Reminders/FollowUpVerb.cs` lines 17, 39-54, 77, 99-100, 171, 243, 249
- `src/Zyggy.Core/Reminders/RemindVerb.cs` lines 12, 34-49, 72, 102, 117, 130, 221, 238, 253

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:249 Logical mutation` | survived | equivalent | `&&` → `\|\|` only changes an empty `ZYGGY_TIMEZONE` from `null` to `""`; both paths of `Zone()` then return `null`, so the verb gives the same exit 3 and line (slice 10 tests the empty value). |
