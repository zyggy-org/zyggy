# Mutation check: 11

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 81.3% (killed 97, survived 23, no coverage 0, timeout 3)
outside the slice: 4465 (not scored)

- Base: `8ea9ef0`
- Threshold: 80%
- Report: `artifacts/mutation/11/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/MandateCommand.cs` lines 33, 181-203
- `src/Zyggy.Core/Bus/BusInventory.Mandates.cs` lines 38-46, 57, 80, 100, 108, 157-171
- `src/Zyggy.Core/Bus/BusInventory.Supervision.cs` lines 90, 100-103, 178-189
- `src/Zyggy.Core/Bus/BusRepository.cs` lines 1005-1049
- `src/Zyggy.Core/Bus/MandateVerbs.cs` lines 143-233, 290-292
- `src/Zyggy.Core/Envelope/Envelope.cs` lines 438
- `src/Zyggy.Core/Envelope/EnvelopeParser.cs` lines 644-655, 661-664
- `src/Zyggy.Core/Envelope/MandateFields.cs` lines 101-106
- `src/Zyggy.Core/Supervision/JobWatch.cs` lines 47-60, 91-92, 162-167, 357-361

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Cli/Commands/MandateCommand.cs:184 Object initializer mutation` | survived | accepted | help text of the argument; no behavior |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:184 String mutation` | survived | accepted | argument name only shows in help; parsing is positional |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:185 String mutation` | survived | accepted | help text of --expires |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:186 String mutation` | survived | accepted | help text of the verb |
| `src/Zyggy.Cli/Commands/MandateCommand.cs:195 Boolean mutation` | survived | accepted | withPatterns only affects verbs with tool patterns; renew carries none |
| `src/Zyggy.Core/Bus/BusInventory.Mandates.cs:100 Equality mutation` | survived | accepted | decisions are read oldest first, so the newest resume wins either way the comparison is weakened |
| `src/Zyggy.Core/Bus/BusInventory.Mandates.cs:108 Linq method mutation (OrderBy() to OrderByDescending())` | survived | accepted | renew only uses the count of open provisional decisions |
| `src/Zyggy.Core/Bus/BusInventory.Mandates.cs:162 Conditional (false) mutation` | survived | equivalent | a predecessor is either revoked or live, never both; both paths read the same envelope |
| `src/Zyggy.Core/Bus/BusInventory.Mandates.cs:168 Boolean mutation` | survived | equivalent | ConfigureAwait flag |
| `src/Zyggy.Core/Bus/BusInventory.Mandates.cs:169 Logical mutation` | survived | accepted | a predecessor not of Central would need a forged mandate signed with the tenant key |
| `src/Zyggy.Core/Bus/BusRepository.cs:1039 String mutation` | survived | accepted | stage name of a git mv failure, not provoked in tests |
| `src/Zyggy.Core/Bus/BusRepository.cs:1039 Boolean mutation` | survived | equivalent | ConfigureAwait flag |
| `src/Zyggy.Core/Bus/BusRepository.cs:1044 Boolean mutation` | survived | equivalent | ConfigureAwait flag |
| `src/Zyggy.Core/Bus/BusRepository.cs:1045 String mutation` | survived | accepted | stage name of a git add failure, not provoked in tests |
| `src/Zyggy.Core/Bus/BusRepository.cs:1045 Boolean mutation` | survived | equivalent | ConfigureAwait flag |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:155 Statement mutation` | survived | accepted | without the guard a later guard still throws ArgumentNullException for id; the test sees the same exception |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:159 String mutation` | survived | accepted | the test's assertion compared as the base type; strengthened after this run to compare the record |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:159 String mutation` | survived | accepted | as above |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:165 Boolean mutation` | survived | equivalent | ConfigureAwait flag |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:190 Boolean mutation` | survived | equivalent | ConfigureAwait flag |
| `src/Zyggy.Core/Bus/MandateVerbs.cs:197 Boolean mutation` | survived | equivalent | ConfigureAwait flag |
| `src/Zyggy.Core/Envelope/EnvelopeParser.cs:653 String mutation` | survived | accepted | parse error detail for a malformed renews value; the refusal itself is tested |
| `src/Zyggy.Core/Supervision/JobWatch.cs:165 String mutation` | survived | accepted | wording inside the expiring line's suffix, not asserted character by character |
