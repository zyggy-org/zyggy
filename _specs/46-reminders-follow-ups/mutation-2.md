# Mutation check: 2

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 70.8% (killed 17, survived 7, no coverage 0, timeout 0)
outside the slice: 151 (not scored)

- Base: `84bf252`
- Threshold: 80%
- Report: `artifacts/mutation/2/` (not committed)
- Generated after the build (2026-12-04, final-review fix), in a worktree at the slice commit `564afec` with the current `scripts/mutation-check.mjs` and the two repair tests added below: `--test-project tests/Zyggy.Core.Tests/Zyggy.Core.Tests.csproj --test-filter "FullyQualifiedName~Zyggy.Core.Tests.Reminders" --files src/Zyggy.Core/Reminders/RemindVerb.cs`. The slice's two `Zyggy.Cli` lines (the `remind` dispatch in `RawVerbs.cs` and its `--help` entry) are not mutated: `Zyggy.Core.Tests` does not reference `Zyggy.Cli` (Stryker stops with "No project found"); `RemindCommandTests` runs them through the built binary.
- The first run scored 62.5% with 4 mutants without coverage: `repair` on a held lock (line 211) and on a readable store (line 221). Two unit tests now cover them (`RemindVerbRepairTests`: lock held → exit 3 `store busy`, store untouched; readable store → exit 3 `nothing to repair`, store untouched).
- **Below the threshold on equivalents only**: every one of the 7 survivors is a `ConfigureAwait(false)` → `true` mutant, which no test can observe (no synchronization context). Without them the score is 17 of 17 (100%). No test can raise the score; changing the code to remove them would weaken it.

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Reminders/RemindVerb.cs` lines 7, 63-68, 199-230

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Reminders/RemindVerb.cs:66 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context in the CLI or the tests. |
| `src/Zyggy.Core/Reminders/RemindVerb.cs:204 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context in the CLI or the tests. |
| `src/Zyggy.Core/Reminders/RemindVerb.cs:208 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context in the CLI or the tests. |
| `src/Zyggy.Core/Reminders/RemindVerb.cs:211 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context in the CLI or the tests. |
| `src/Zyggy.Core/Reminders/RemindVerb.cs:216 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context in the CLI or the tests. |
| `src/Zyggy.Core/Reminders/RemindVerb.cs:221 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context in the CLI or the tests. |
| `src/Zyggy.Core/Reminders/RemindVerb.cs:227 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context in the CLI or the tests. |
