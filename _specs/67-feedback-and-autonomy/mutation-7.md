# Mutation check: 7

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 87.6% (killed 66, survived 11, no coverage 0, timeout 12)
outside the slice: 2233 (not scored)

- Base: `5f534f0`
- Threshold: 80%
- Report: `artifacts/mutation/7/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/SubmitCommand.cs` lines 30, 43
- `src/Zyggy.Core/Bus/JobRequest.cs` lines 309-310, 324-331
- `src/Zyggy.Core/Envelope/JobBranchRules.cs` lines 45-90
- `src/Zyggy.Core/Jobs/JobRunner.cs` lines 268-275
- `src/Zyggy.Core/Jobs/LeftoverWorktrees.cs` lines 180-185, 200-209, 233-238, 245
- `src/Zyggy.Core/Jobs/WorktreeRun.cs` lines 20-50, 148-151, 154-155, 205, 226, 324, 346, 409

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Cli/Commands/SubmitCommand.cs:30 Object initializer mutation` | survived | accepted | `--worktree` option's help text only; no test reads help text |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs:30 String mutation` | survived | accepted | same help text |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs:43 Object initializer mutation` | survived | accepted | `--continue` option's help text only |
| `src/Zyggy.Cli/Commands/SubmitCommand.cs:43 String mutation` | survived | accepted | same help text |
| `src/Zyggy.Core/Jobs/LeftoverWorktrees.cs:180 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context in the node or the tests |
| `src/Zyggy.Core/Jobs/LeftoverWorktrees.cs:205 Boolean mutation` | survived | equivalent | `ConfigureAwait` flag, as above |
| `src/Zyggy.Core/Jobs/LeftoverWorktrees.cs:233 Boolean mutation` | survived | equivalent | `ConfigureAwait` flag, as above |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:37 Block removal mutation` | survived | equivalent | without the early return, a failed `for-each-ref` has empty stdout, so the list is empty as well |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:155 Equality mutation` | survived | accepted | `found.Count == 1` in the continue lookup; the none and two cases are covered by `TitledBranchTests`, which run against real git; the unit filter may not reach this mutant. For the reviewer |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:226 Boolean mutation` | survived | equivalent | `ConfigureAwait` flag |
| `src/Zyggy.Core/Jobs/WorktreeRun.cs:346 Boolean mutation` | survived | equivalent | `ConfigureAwait` flag |
