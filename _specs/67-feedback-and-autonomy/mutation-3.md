# Mutation check: 3

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 77% (killed 134, survived 37, no coverage 3, timeout 0)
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
| `src/Zyggy.Cli/Commands/WorkCommand.cs:198 String mutation` | no coverage | unclassified |  |
| `src/Zyggy.Cli/Commands/WorkCommand.cs:198 String mutation` | no coverage | unclassified |  |
| `src/Zyggy.Cli/Commands/WorkCommand.cs:198 String mutation` | no coverage | unclassified |  |
| `src/Zyggy.Core/Bus/BusListener.cs:460 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs:1061 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/JobRunner.cs:369 Conditional (true) mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/JobRunner.cs:370 Conditional (true) mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:124 Statement mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:127 Logical mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:129 LogicalNotExpression to un-LogicalNotExpression mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:131 Statement mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:134 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:134 PreIncrementExpression to PreDecrementExpression mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:152 Logical mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:152 Logical mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:152 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/ProgressLines.cs:152 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/RunProgress.cs:138 Logical mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/RunProgress.cs:140 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/RunProgress.cs:153 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/RunProgress.cs:153 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/RunProgress.cs:154 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/RunProgress.cs:155 Boolean mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/RunProgress.cs:156 Logical mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/RunProgress.cs:156 Logical mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Jobs/RunProgress.cs:168 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:263 Logical mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:263 Logical mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:263 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:263 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:263 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:263 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:265 Statement mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:271 Statement mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:282 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:295 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:300 Equality mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:305 Arithmetic mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:321 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/JobWatch.cs:322 String mutation` | survived | unclassified |  |
