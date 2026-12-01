# Mutation check: 2

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 100% (killed 36, survived 0, no coverage 0, timeout 46)
outside the slice: 680 (not scored)

- Base: `84e30cb8aace`
- Threshold: 80%
- Report: `artifacts/mutation/2/` (not committed)
- Command: `node scripts/mutation-check.mjs --slice 2 --base 84e30cb8aace2f3b3ee027ee1f647622a0b11d5c --feature 48-laptop-problem-handling --test-filter "(FullyQualifiedName~RecallRoundTripTests&FullyQualifiedName!~NoOwnerMail)|FullyQualifiedName~MandateIntakeTests"`
- The AC-28 test (`Wake_OrdinaryWorkLaptopQuestionEscalated_ListedAsWaiting_NoOwnerMail`) is left out of the filter: it proves the
  Q4 bugfix, a precondition of the slice that is not on the base branch, so it is red and Stryker refuses to start on a red initial
  run (first attempt: "Initial testrun has more than 50% failing tests"). It covers no line of this slice.
- Timeouts (46) count as detected: the round-trip tests wait on Central's answer, so a mutant that breaks the recall path makes
  them run to their limit. The CLI project scored 100% of 50 mutants, Core 100% of 32.

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Cli/CliApplication.cs` lines 68
- `src/Zyggy.Cli/Commands/RecallCommand.cs` (whole file, new in the slice)
- `src/Zyggy.Cli/ExitCodes.cs` lines 30-32
- `src/Zyggy.Core/Bus/AskDecide.cs` lines 21-22, 132
- `src/Zyggy.Core/Bus/AskFlow.cs` lines 32-47, 75-78, 123-139, 142-152, 188-194, 208-212, 220, 270-285, 294-298
- `src/Zyggy.Core/Registry/RegistryDocument.cs` lines 50-55, 157-162

## Survivors

None.
