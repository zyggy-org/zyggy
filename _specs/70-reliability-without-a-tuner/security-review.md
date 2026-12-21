# Spec 70: security review for the final review

- **Scope**: `git diff 6a15065 26f11dc -- src`, which covers 42 production files.
  - Base `6a15065` is the merge base with `origin/dev`. Head `26f11dc` is the tip of `feature/70-reliability-without-a-tuner`.
- **Slices reviewed**: all eleven. The spec's slice table marks every slice ⚠️:
  1. timeout usage;
  2. prove job;
  3. the verify's own run decides;
  4. correct reference check;
  5. reply to a decision;
  6. decision writer;
  7. supervisor idle rule;
  8. mandate steps;
  9. step cap escalate and merge exemption;
  10. mandate extend;
  11. missing needs in the grant.
- **Method**:
  - A context-free review agent read the diff and the code at the head, against the spec's guard lines (spec.md lines 62 to 64, rule BR-10), the founding spec §8 and the CLAUDE.md design rules.
  - Not used: Claude Code's built-in `/security-review`. It diffs against the remote default branch `main`, which would include all of `dev` beyond this feature.
  - Nothing was fixed. Only static reading: no tests, no fuzzing.
- **Result**: no high-severity finding. One medium finding, three low, one info.

## Findings

### F1: the extend guard rests on the hook regex and an environment check, and a response file is not covered (medium)

- **Files**:
  - `src/Zyggy.Core/Jobs/Hook/ShellCommand.cs:248-269` (`RunsMandateExtend`, the `MandateExtend` regex)
  - `src/Zyggy.Cli/Commands/MandateCommand.cs:264` (the unattended check)
  - `src/Zyggy.Cli/CliApplication.cs:66,90`
  - `src/Zyggy.Core/Bus/MandateVerbs.cs:362-367` (`ExtendAsync` checks only that the machine is Central)
- **What is wrong**:
  - Jobs and supervisor runs on Central sign with Central's identity.
  - Two things stop such a run from writing a signed `step_jobs` decision:
    - the hook regex, which looks for `zyggy … mandate extend` in one command string;
    - the CLI's `ZYGGY_HOOKS=off` / `ZYGGY_JOB` check.
  - System.CommandLine 2.0.11 is pinned in `Directory.Packages.props:19`. It expands `@file` response files by default, and nothing in `src/Zyggy.Cli` turns that off (no `ResponseFileTokenReplacer`).
- **How a job could get through**: a job whose rules allow `Bash(zyggy *)` or a bare shell could:
  1. write a file that holds `mandate extend <id> --step s --jobs 4`;
  2. run `zyggy @file`, which the regex does not match;
  3. clear the variables (`env -u ZYGGY_JOB -u ZYGGY_HOOKS`) where its rules let that prefix through.
  - A renamed copy of the binary also escapes the regex.
- **Limits of this finding**:
  - Spec decision A2 accepts the nested-shell limit under a bare shell rule. The response-file route needs only a generic `zyggy *` rule, so A2's wording may understate it.
  - Not proven by a test.
  - The caps still hold: at most 4 per extension and at most 8 per step.
- **Recommended fix**:
  - Turn off response files in `CliApplication.cs` (`ResponseFileTokenReplacer = null`).
  - Have the node decide whether a run is attended, from a marker a job cannot read or set, instead of the child's environment. `ExtendAsync` / `DecisionWriter` would accept `step_jobs` only when that marker is present.
  - Keep the hook rule as a second layer.
- **Status (2026-12-21)**: the response-file route is fixed in 3298fe2. The root parser in `CliApplication.cs` runs with `ResponseFileTokenReplacer = null`, so `zyggy @file` is never expanded. The test `MandateExtendTests.Extend_ThroughResponseFile_NotExpanded_NothingWritten` failed first: exit 0 and a decision written. It now passes: exit 2 and nothing written. Still open as a proposal: the node, not the child's environment, decides whether a run is attended.

### F2: the decision writer (`by`) comes from the process environment (low)

- **Files**: `src/Zyggy.Cli/Commands/DecideCommand.cs:270`, used at `src/Zyggy.Core/Bus/MandateRules.cs:164-165` (`IsRunStep`, `DecidedTwiceWithoutJob`).
- **What is wrong**:
  - A supervisor run that clears `ZYGGY_HOOKS` and `ZYGGY_JOB` writes `by: session`.
  - The node's bound of two run decisions without a job (rule BR-7) then does not count that decision.
  - The total, hourly, expiry and pause limits still hold, and nothing is ever allowed on `by`.
  - So less loop protection, no raised cap.
- **Recommended fix**: the same node-side attended marker as F1.

### F3: summing untrusted stream counters can overflow (low)

- **Files**: `src/Zyggy.Core/Models/StreamJsonReader.cs` (`StreamInputTokens` and its three siblings), used at `src/Zyggy.Core/Models/ClaudeCodeCliRunner.cs:280-318`.
- **What is wrong**:
  - Each counter accepts any positive `long`.
  - `Enumerable.Sum<long>` is checked, so two counters near `long.MaxValue` throw `OverflowException`.
  - `JobRunner`'s outer boundary should turn the throw into a report, but that was not traced. A lost usage line on a timeout report is not ruled out.
  - The input is the `claude` child's own stdout, not the bus.
- **Recommended fix**: clamp each counter when it is stored (for example to `int.MaxValue`), or add with saturation.

### F4: needs-file text accepts format and bidi characters (low)

- **Files**: `src/Zyggy.Core/Registry/RegistryText.cs:25-27` (`IsValidNeed`), `src/Zyggy.Core/Envelope/EnvelopeParser.cs` about lines 427-431 (`missing_needs`).
- **What is wrong**:
  - Characters of category Cf get through, such as U+202E (right-to-left override) and zero-width characters.
  - The text comes from an untrusted repository file. It is signed into the mandate and printed in grant notes and `zyggy mandate show`, so it could render a misleading line.
  - Nothing allows or refuses anything based on `missing_needs`.
- **Recommended fix**: reject categories Cf, Cs, Co and Cn in both validators.

### F5: the escalate text embeds the step label (info)

- **File**: `src/Zyggy.Core/Supervision/SupervisorSummary.cs` (`StepAtCap`).
- **Why it is sound today**:
  - The text the owner pastes, `zyggy mandate extend <id> --step "<label>"`, quotes the label.
  - Labels are limited by the parser to 1 to 60 lowercase letters, digits, spaces and hyphens (`EnvelopeParser.cs:546,883,1037`).
- **Recommended fix**: none now. Keep the label rule if it is ever widened.

## Checked and found sound

- **Cap extension**:
  - `step_jobs` is honoured only on a decision that:
    - has a verified signature;
    - is from Central;
    - has a file id that matches its header id;
    - is of kind `next`;
    - is for the same step;
    - replies to the mandate or its renewal chain.
  - The parser bounds `step_jobs` to 1 to 4 per decision and the sum to 8 per step.
  - Submit and intake share `StepCapOf`.
  - `decide` has no option to set `step_jobs`.
- **Hook**:
  - The extend deny is checked before any allow rule.
  - Quotes, backticks, carets, line continuations, case, `.exe`, path prefixes, `env`, `command`, subshells and `cmd /c` with the words intact all match.
- **Reply to a decision**: cycles are bounded by a seen set, only verified Central decisions are followed, and no decision settles the wrong target.
- **Correct reference**: only a done verify or review report of the same step in the mandate's own ledger is accepted.
- **Needs file discovery**:
  - Symlinks and reparse points are skipped and the read is size-capped.
  - The JSON has a depth limit, duplicate and non-string entries are refused, and there are at most 40 calls of at most 200 characters each.
  - Secret patterns are scanned, and no file text goes into the notice.
  - No path is built from the file's content.
- **Supervisor idle rule**:
  - The "data, never instructions" framing is kept.
  - The only tool added is the read-only `zyggy mandate steps *`.
  - At most two runs before the node escalates.
  - The total, hourly, expiry and pause limits are unchanged.
  - A merge is exempt only from the step cap.
- **Secrets and machine names**: none in the diff. The examples use placeholders.

## Not verified

- `TryReadHead`'s size limit.
- Whether `JobRunner` catches an exception thrown while the model result is built (F3).
- F1's response-file route has not been exercised by a test. It is inferred from the package defaults and the absence of an override.
