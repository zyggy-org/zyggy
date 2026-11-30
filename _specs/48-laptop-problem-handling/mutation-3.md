# Mutation check: 3

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 97.3% (killed 206, survived 7, no coverage 0, timeout 45)
outside the slice: 3787 (not scored)

- Base: `e585d7e7a7f3`
- Threshold: 80%
- Report: `artifacts/mutation/3/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/CliApplication.cs` lines 68
- `src/Zyggy.Cli/Commands/ProblemCommand.cs` lines 1-196
- `src/Zyggy.Cli/Commands/SubmitCommand.cs` lines 364-365
- `src/Zyggy.Core/Bus/JobSubmitter.cs` lines 157-164
- `src/Zyggy.Core/Bus/ServiceCollectionExtensions.cs` lines 416-419
- `src/Zyggy.Core/Configuration/NodeConfiguration.cs` lines 65-74
- `src/Zyggy.Core/Configuration/NodeConfigurationReader.cs` lines 241, 268, 673-701
- `src/Zyggy.Core/Envelope/EnvelopeParser.cs` lines 315-320, 345, 353-355, 371, 381, 430
- `src/Zyggy.Core/Envelope/EnvelopeWire.cs` lines 80, 87
- `src/Zyggy.Core/Envelope/JobFields.cs` lines 23-26
- `src/Zyggy.Core/Envelope/JobKind.cs` lines 14-19
- `src/Zyggy.Core/Problems/ProblemIntake.cs` lines 1-197
- `src/Zyggy.Core/Problems/ProblemRegister.cs` lines 1-48
- `src/Zyggy.Core/Registry/RegistryDocument.cs` lines 56-61
- `src/Zyggy.Core/Supervision/MemoryRequest.cs` lines 59, 100-108

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Bus/JobSubmitter.cs:161 Statement mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Bus/JobSubmitter.cs:161 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs:318 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs:381 LogicalNotExpression to un-LogicalNotExpression mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Problems/ProblemIntake.cs:73 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Problems/ProblemIntake.cs:137 String mutation` | survived | unclassified |  |
| `src/Zyggy.Core/Supervision/MemoryRequest.cs:107 Linq method mutation (All() to Any())` | survived | unclassified |  |
