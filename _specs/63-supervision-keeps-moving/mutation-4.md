# Mutation check: 4

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 1, survived 0, no coverage 0, timeout 5)
outside the slice: 471 (not scored)

- Base: `685a93ff90d7`
- Threshold: 80%
- Report: `artifacts/mutation/4/` (not committed)

## How this run was made

- As in slices 2 and 3: the slice's changed C# is Cli code that only the integration tests reach, so Stryker got `Zyggy.Integration` with `--test-filter "FullyQualifiedName~SupervisorKeepsMovingTests.MandateShow|FullyQualifiedName~MandateGrantCommandTests.Show"`. A first run without the filter was stopped at the 10-minute limit. The prompt template (`supervisor-step.md`) is not C# and is not mutated; AC-9's unit test pins it byte for byte.
- The branches line was first written inline in the `StringBuilder` chain. Stryker's `Append()` → `Prepend()` mutant does not compile on `StringBuilder`, and every mutant in the method came back `CompileError`, so the score said nothing (`n/a`). The line's text moved into `BranchesLine` (same output), and its conditional and strings were then mutated.
- The 5 timeouts are `BranchesLine`'s conditional (true and false), the `"(none)"` string, and the `"  branches: "` and `"\n"` strings; the `", "` separator was killed. Each one changes the exact `  branches: …` line that AC-8's test asserts. The test class starts a node harness (bare repo, clone, secrets), which is slower than Stryker's timeout allows, so a failing run can show as a timeout. Stryker counts a timeout as detected.

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/Commands/MandateCommand.cs` lines 58, 81-83, 89-95

## Survivors

None.
