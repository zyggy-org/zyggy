# Mutation check: 1

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 95.5% (killed 42, survived 2, no coverage 0, timeout 0)
outside the slice: 1041 (not scored)

- Base: `6a15065`
- Threshold: 80%
- Report: `artifacts/mutation/1/` (not committed)

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Jobs/JobRunner.cs` lines 422, 913, 921, 931, 940, 1062-1067
- `src/Zyggy.Core/Models/ClaudeCodeCliRunner.cs` lines 283-285, 305-319
- `src/Zyggy.Core/Models/ModelRunResult.cs` lines 50-55
- `src/Zyggy.Core/Models/StreamJsonReader.cs` lines 168-206, 209-214

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/Models/StreamJsonReader.cs:200 String mutation` | survived | accepted | the `line:` prefix of the key for a line without a string id only keeps it apart from a real message id that is a bare number; Claude Code's ids are `msg_…`, so no test with real ids sees the difference, but a crafted id `"0"` would |
| `src/Zyggy.Core/Models/StreamJsonReader.cs:205 Equality mutation` | survived | equivalent | `n > 0` to `n >= 0`: a count of 0 adds 0 either way, so the sum cannot change |
