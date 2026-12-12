# Mutation check: 3

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 96% (killed 167, survived 7, no coverage 0, timeout 0)
outside the slice: 7114 (not scored)

- Base: `2cbe93e`
- Threshold: 80%
- Report: `artifacts/mutation/3/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/StatusCommand.cs` lines 403-425
- `src/Zyggy.Cli/Commands/WorkCommand.cs` lines 198
- `src/Zyggy.Core/Bus/BusInventory.Supervision.cs` lines 123-129
- `src/Zyggy.Core/Bus/BusListener.cs` lines 459-460
- `src/Zyggy.Core/Bus/ServiceCollectionExtensions.cs` lines 160
- `src/Zyggy.Core/Configuration/NodeConfigurationReader.cs` lines 675-681, 702
- `src/Zyggy.Core/Configuration/SupervisionSettings.cs` lines 59-64
- `src/Zyggy.Core/Envelope/Envelope.cs` lines 121-124
- `src/Zyggy.Core/Envelope/EnvelopeParser.cs` lines 1049-1053, 1058-1063, 1079-1085
- `src/Zyggy.Core/Envelope/ProgressFields.cs` lines 32-45
- `src/Zyggy.Core/Jobs/JobRunner.cs` lines 366-371
- `src/Zyggy.Core/Jobs/ProgressLines.cs` lines 36-37, 49-51, 75-80, 117-156
- `src/Zyggy.Core/Jobs/RunProgress.cs` lines 16-23, 49, 60-61, 64, 118-126, 128-174, 193, 199, 202-209, 245-249
- `src/Zyggy.Core/Jobs/ServiceCollectionExtensions.cs` lines 60-61
- `src/Zyggy.Core/Supervision/JobWatch.cs` lines 15-22, 100-109, 143, 146, 257-325, 416-419
- `src/Zyggy.Core/Supervision/SupervisorWake.cs` lines 49-51, 368

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Cli/Commands/WorkCommand.cs:198 String mutation` | survived | accepted | test gap (layout only): the two-space indent before a running job's line in the work frame is not asserted; the facts on that line are. |
| `src/Zyggy.Core/Bus/BusListener.cs:460 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` to `true`: the Node host runs without a synchronization context, so no test can observe where the continuation runs. |
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs:1061 String mutation` | survived | accepted | test gap (wording only): a record with one test number and not the other is rejected and tested, but the field name in the rejection text is not asserted. |
| `src/Zyggy.Core/Jobs/JobRunner.cs:369 Conditional (true) mutation` | survived | equivalent | outside a worktree job `StartPoint` is still null, and the git counts need both, so nothing is counted either way. |
| `src/Zyggy.Core/Jobs/JobRunner.cs:370 Conditional (true) mutation` | survived | equivalent | `baseSha` is set only when a worktree is prepared, so `true ? baseSha : null` is null for every other job, as before. |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:124 Statement mutation` | survived | equivalent | the early return on an empty line: without it an empty line fails to parse and holds no secret, so it returns one step later with the same state. |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:127 Logical mutation` | survived | accepted | test gap: no test has a tests line whose secret shows in only one of the raw and the flattened form (e.g. split by a control character), so `||` to `&&` is unseen; low risk, a secret normally matches in both. |
