# Mutation check: 7

<!-- Committed with the slice. 'equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve. -->

mutation: not established by the script — the same tooling failure as slices 1 to 6; 8 of 8 hand mutants killed, 1 equivalent

- Base: `2b2f796`
- Threshold: 80%
- Report: none

## Validity (job 01M8HRTMJMHGF20TJC2TE08CPM, 2026-11-28)

- `node scripts/mutation-check.mjs --slice 7 --base 2b2f796` exits 2 at once (`name the feature whose spec the slice builds: --feature <FeatureName> (_specs/<FeatureName>/spec.md must exist)`): the spec is the single file `_specs/62-job-round-trip-friction.md`. As in slice 6, the Stryker run was not repeated; fixing the tooling is outside this slice.
- In its place, each production line the slice changed was mutated by hand, the four unit test classes of the slice run (`JobHookPolicyTests`, `JobRunnerInvocationTests`, `JobRunnerHookTests`, `JobPromptTests`), and the change reverted. Each row names the test(s) that failed for it. The slice gate ran green again on the restored code.

| # | Hand mutant | Result |
|---|---|---|
| C | `JobToolSet.Offered`: the `mcp__` filter dropped (an MCP rule offered as a built-in tool) | killed: `RunAsync_JobRules_ToolsAreTheRulesBuiltInToolsPlusSessionTools` rows `[Read, mcp__github]`, `[mcp__github__get_issue]` |
| D | `JobToolSet.Offered`: `Distinct` dropped (a tool offered twice) | killed: rows `[Bash(git *), Bash(dotnet *), Agent]`, `[TodoWrite, Read]` |
| F | `JobToolSet.NamesMcp`: always false (MCP servers cut off for a job that names an MCP tool) | killed: rows `[Read, mcp__github]`, `[mcp__github__get_issue]` |
| G | `JobRunner`: `Tools` set when the rules are empty (`Count >= 0`) | killed: `RunAsync_NoRulesAnywhere_NoToolsFlagNoStrictMcp` |
| H | `JobRunner`: `NoMcp` when the rules are empty (`Count >= 0`) | killed: `RunAsync_NoRulesAnywhere_NoToolsFlagNoStrictMcp` |
| I | `JobRunner.WithBlocked`: counts not ordered (first seen first) | killed: `RunAsync_HookRefusedSevenKinds_BlockedLineCountsTheFiveMostFirstWithoutDetail`, `RunAsync_HookRefusedUnknownAndOutlook_CountedUnderTheirNamesWithoutDetail` |
| J | `JobRunner.MaxBlockedKinds`: 5 → 6 | killed: `RunAsync_HookRefusedSevenKinds_BlockedLineCountsTheFiveMostFirstWithoutDetail` |
| K | `JobRunner.BlockedRules`: the two outlook rules dropped (counted as `unknown`) | killed: `RunAsync_HookRefusedUnknownAndOutlook_…`, `RunAsync_HookRefusedSevenKinds_…` |

Not mutated by hand, because the tests were seen failing on exactly that behavior before the code existed (the test-first run): the session-tool pass in `JobHookPolicy.Decide` (all six allowed rows of `Decide_UnnamedTool_SessionToolsAllowedOthersRefused` and the `TodoWrite` row of `Decide_RuleForm_AllowsOnlyAMatchingRule` red), each name of `JobToolSet.SessionTools` (one hook row per name, and every `RuleSets` row spells the whole list), the `×<n>` format (every blocked-line test red), and the prompt sentence (`Render_Full_EqualsSpecTemplate` red).

## Files changed

- `src/Zyggy.Core/Jobs/Hook/JobToolSet.cs` (new): the session tools (Q8), the offered set, and whether a rule names an MCP tool.
- `src/Zyggy.Core/Jobs/Hook/JobHookPolicy.cs`: a session tool passes without a rule.
- `src/Zyggy.Core/Jobs/JobRunner.cs`: `Tools` and `NoMcp` on the model request; the blocked line counts per tool and rule.
- `src/Zyggy.Core/Jobs/Prompts/job-prompt.md`: the chain / `Bash(pwsh *)` sentence.
- `src/Zyggy.Core/README.md`: the "Jobs: blocked tool calls" runbook row.

## Survivors

- `JobToolSet.Offered` / `IsSessionTool`: `StringComparer.Ordinal` replaced by the default string comparer — equivalent: the default equality comparer for `string` is ordinal, so no input can tell them apart.
- The hand mutation C–K above was run once, without a re-run of the integration test class per mutant (the unit classes killed each); accepted for the reviewer.
