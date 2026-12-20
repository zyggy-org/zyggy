#!/usr/bin/env node
// Runs the project's Verification Commands from .claude/spec-driven.json. Installed as
// <project>/.claude/hooks/verify.mjs.
//   node .claude/hooks/verify.mjs                     the feature gate: run all, print each result, exit 1 on the first failure
//   node .claude/hooks/verify.mjs --feature           the same
//   node .claude/hooks/verify.mjs --slice <test>...   the slice gate: every command but the format check
//                                                     (verify.format), the integration command (verify.integration)
//                                                     filtered to the named tests; red when the filter matches zero tests
//   node .claude/hooks/verify.mjs --reference <test>... the reference gate of a port (BR-17): the commands of
//                                                     verify.reference, run against the original with the values of
//                                                     verify.reference.env, its integration command filtered as in the
//                                                     slice gate; never records the tree as verified
// Kit 3.0.0: the format check (dotnet format --verify-no-changes) never runs in the slice gate; it runs once per feature,
// in the final review (the feature gate, then the Analysis), like the analyzers.
// Unreleased (2026-12-17): the feature gate runs every `dotnet build` of verify.commands with --no-incremental, so the
// analyzers see every file; the slice gate's build stays incremental.
//   --verbose (with either gate)                      every command's full output; by default one line per command
//                                                     with the test count lines under it (3.25.0), and, for a failing one, its failing tests and at most 30 lines;
//                                                     with either, for a red dotnet test that names no failing test
//                                                     (a quiet one), the command that shows their messages (3.22.0)
//   --force (with either gate)                        runs the gate even when the record holds it green on this tree
// Unreleased (LessonsLearnedDeskizr slice 6, BR-16, BR-17): each green slice or feature gate is written, with its
// arguments, its tree and its commit, to the committed record .claude/gates.json; a gate green on the current tree with
// the same arguments is printed from the record and not run again (exit 0), so a job in another worktree, or the merge
// into dev of a branch whose tree dev did not change, runs no gate twice. A red run removes that gate's record and every
// record of its tree. The guard reads the green tree from the record as well as from the state file.
// Kit 2.6.4: no red check (2.6.1 and 2.6.2 removed); the slice's tests prove they can fail through the mutation check of
// the dotnet-shared pack (scripts/mutation-check.mjs), which build-slice runs after the slice gate.
// Also imported by guard.mjs, which refuses a slice file (_specs/<Feature>/slice-<n>.md, written by builds before kit 2.6.0)
// while verification fails.

import { spawnSync, execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { copyFileSync, existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const CONFIG = '.claude/spec-driven.json';
const STATE = '.claude/spec-driven.state.json';
/** BR-16: the committed record of green gates, one per gate and arguments. */
export const GATES = '.claude/gates.json';
/** The review agents' reports: not source, not part of the proof. */
const ARTIFACTS = 'artifacts';

/** The project is the folder this script is installed in (<project>/.claude/hooks/), whatever the session's folder is. */
export function projectRoot() {
  return resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
}

/** Returns the parsed config, or null when the project has not been set up. */
export function loadConfig(root) {
  const file = join(root, CONFIG);
  if (!existsSync(file)) return null;
  return JSON.parse(readFileSync(file, 'utf8'));
}

// git's error stream is captured, so a warning such as Windows' "LF will be replaced by CRLF" stays out of the gate's output.
function git(root, args) {
  return execFileSync('git', args, { cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'], maxBuffer: 256 * 1024 * 1024 });
}

/** A hash of HEAD plus every uncommitted change outside the specs folder and the artifacts folder. */
export function treeFingerprint(root, specsDir = '_specs') {
  const scope = ['--', '.', `:(exclude)${specsDir}`, `:(exclude)${ARTIFACTS}`, `:(exclude)${STATE}`, `:(exclude)${GATES}`];
  const hash = createHash('sha256');
  try {
    hash.update(git(root, ['rev-parse', 'HEAD']));
  } catch {
    hash.update('no-commit');
  }
  hash.update(git(root, ['status', '--porcelain', ...scope]));
  try {
    hash.update(git(root, ['diff', 'HEAD', ...scope]));
  } catch {
    hash.update(git(root, ['diff', ...scope])); // no commit yet
  }
  const untracked = git(root, ['ls-files', '--others', '--exclude-standard', ...scope]);
  for (const rel of untracked.split('\n').filter(Boolean)) {
    try {
      hash.update(rel).update(readFileSync(join(root, rel)));
    } catch {
      hash.update(rel);
    }
  }
  return hash.digest('hex');
}

/**
 * The port's records, left out of the gate tree like the specs folder (BR-31; Central's answer for the owner, 2026-12-19):
 * the item notes, the roadmap and the deviation list of the port folder (Pack value **Port folder** in CLAUDE.md, default
 * _port/). The reference scripts and everything else under the port folder stay in the tree. Pathspecs for `git rm`.
 */
export function portRecords(root) {
  let folder = '_port';
  try {
    const claude = readFileSync(join(root, 'CLAUDE.md'), 'utf8');
    const line = claude.split(/\r?\n/).find((l) => l.startsWith('- **Port folder**:'));
    const value = line ? /`([^`]+)`/.exec(line)?.[1] : null;
    if (value) folder = value.split('\\').join('/').replace(/\/+$/, '');
  } catch { /* no CLAUDE.md: the default */ }
  return [`:(glob)${folder}/items/*/note.md`, `${folder}/roadmap.md`, `${folder}/deviations.md`];
}

/**
 * BR-16: the tree a gate runs on, the same in every worktree and commit that holds the same files: `git write-tree` of a
 * copy of the index with the working tree's changes added (untracked files git does not ignore included), the specs
 * folder, artifacts/, the record and the state file left out. Null outside a git repository.
 */
export function gateTree(root, specsDir = '_specs') {
  let tmp = null;
  try {
    tmp = mkdtempSync(join(tmpdir(), 'spec-driven-gate-tree-'));
    const index = join(tmp, 'index');
    const real = resolve(root, git(root, ['rev-parse', '--git-path', 'index']).trim());
    if (existsSync(real)) copyFileSync(real, index);
    const env = { ...process.env, GIT_INDEX_FILE: index };
    const run = (args) => execFileSync('git', args, { cwd: root, encoding: 'utf8', env, stdio: ['ignore', 'pipe', 'pipe'], maxBuffer: 256 * 1024 * 1024 });
    run(['add', '-A', '--', '.']);
    run(['rm', '-r', '-q', '--cached', '--ignore-unmatch', '--', specsDir, ARTIFACTS, GATES, STATE, ...portRecords(root)]);
    return run(['write-tree']).trim();
  } catch {
    return null;
  } finally {
    if (tmp) rmSync(tmp, { recursive: true, force: true });
  }
}

/** The green gates of the record; an absent or unreadable record (a merge conflict) holds none. */
export function readGates(root) {
  try {
    const record = JSON.parse(readFileSync(join(root, GATES), 'utf8'));
    return Array.isArray(record.gates) ? record.gates : [];
  } catch {
    return [];
  }
}

const sameArgs = (a, b) => JSON.stringify(a ?? []) === JSON.stringify(b ?? []);

/** BR-17: the record's green run of this gate with these arguments on this tree, or null. Without a gate, any gate. */
export function greenRecord(root, tree, gate = null, args = null) {
  if (!tree) return null;
  return readGates(root).find((g) => g.tree === tree && (gate === null || (g.gate === gate && sameArgs(g.args, args)))) ?? null;
}

/**
 * BR-16: a green run replaces the record of its gate and arguments; a red run removes it and every record of its tree,
 * whatever the gate, so a tree red once is green again only after a green run. The file is written only on a change.
 */
export function recordGate(root, { gate, args, tree, ok }) {
  const before = readGates(root);
  const kept = before.filter((g) => !(g.gate === gate && sameArgs(g.args, args)) && (ok || !tree || g.tree !== tree));
  if (!ok && kept.length === before.length) return;
  let commit = null;
  try {
    commit = git(root, ['rev-parse', 'HEAD']).trim();
  } catch {
    commit = null; // no commit yet
  }
  const gates = ok && tree ? [...kept, { gate, args: args ?? [], tree, commit, date: new Date().toISOString() }] : kept;
  writeFileSync(join(root, GATES), `${JSON.stringify({ gates }, null, 2)}\n`);
}

function tail(text, lines = 40) {
  return text.trimEnd().split(/\r?\n/).slice(-lines).join('\n');
}

/** The lines of a failing command's output printed by default (the guard keeps its own 40). */
const EXCERPT = 30;

/**
 * How test runners name a failed test: dotnet test (VSTest) `Failed <name> [12 ms]`, the Microsoft testing platform
 * `failed <name> (12ms)`, Jest `● <name>`, pytest `FAILED <name> - <assertion>`, node's TAP `not ok 3 - <name>`.
 */
const FAILED_TEST = [
  /^\s*Failed\s+(\S.*?)\s+\[[^\]]*\]\s*$/,
  /^\s*failed\s+(\S.*?)\s+\(\d[^)]*\)\s*$/,
  /^\s*●\s+(\S.*?)\s*$/,
  /^\s*FAILED\s+(\S+)(?:\s+-\s+(.*?))?\s*$/,
  /^\s*not ok \d+ - (.+?)\s*$/,
];
/** A line that only announces what follows (`Error Message:`, `---`). */
const HEADER = /^\s*(Error Message:|Stack Trace:|---|\.\.\.)\s*$/;
const ASSERTION = /assert|expect|error/i;

/**
 * The failed tests a runner's output names, each with its first assertion line: the first line after the name (up to
 * the next failed test, at most 8 lines) that reads as an assertion, else the first non-empty one; pytest gives it on
 * the name's own line.
 */
export function failingTests(output) {
  const lines = output.split(/\r?\n/);
  const found = [];
  for (let i = 0; i < lines.length; i += 1) {
    const match = FAILED_TEST.map((pattern) => lines[i].match(pattern)).find(Boolean);
    if (!match) continue;
    let assertion = match[2] ?? null;
    if (!assertion) {
      const next = [];
      for (let j = i + 1; j < lines.length && j <= i + 8; j += 1) {
        if (FAILED_TEST.some((pattern) => pattern.test(lines[j]))) break;
        if (lines[j].trim() && !HEADER.test(lines[j])) next.push(lines[j].trim());
      }
      assertion = next.find((line) => ASSERTION.test(line)) ?? next[0] ?? '';
    }
    if (!found.some((t) => t.name === match[1])) found.push({ name: match[1], assertion });
  }
  return found;
}

/**
 * PortLessons BR-41 (kit 3.25.0): the count lines a test runner prints even at quiet verbosity, one per test project:
 * VSTest's `Passed!  - Failed: 0, Passed: 42, Skipped: 0, Total: 42, …` (spaces folded), and the Microsoft testing
 * platform's `Test run summary: Passed! - <assembly>` with its total, failed, succeeded and skipped lines folded into it.
 */
export function testCounts(output) {
  const lines = output.split(/\r?\n/);
  const counts = [];
  for (let i = 0; i < lines.length; i += 1) {
    const vstest = /^\s*((?:Passed|Failed)!\s+-\s+Failed:\s*\d+,\s*Passed:\s*\d+,\s*Skipped:\s*\d+,\s*Total:\s*\d+.*?)\s*$/.exec(lines[i]);
    if (vstest) {
      counts.push(vstest[1].replace(/\s+/g, ' '));
      continue;
    }
    const mtp = /^\s*Test run summary:\s*(.+?)\s*$/.exec(lines[i]);
    if (!mtp) continue;
    const parts = [];
    for (let j = i + 1; j < lines.length && j <= i + 8; j += 1) {
      const part = /^\s*(total|failed|succeeded|skipped):\s*(\d+)\s*$/.exec(lines[j]);
      if (part) parts.push(`${part[1]}: ${part[2]}`);
    }
    counts.push(`${mtp[1]}${parts.length ? ` (${parts.join(', ')})` : ''}`);
  }
  return counts;
}

/**
 * PortLessons BR-28 (kit 3.22.0): the command that shows a red `dotnet test`'s failing tests with their messages, which a
 * quiet run (`-v q`) leaves out: the same command without its quiet verbosity, with the gate's environment values as
 * `-e NAME=value` right after `dotnet test` (the reference gate's PARITY_TARGET), and a console logger at normal
 * verbosity. Null for a command that is no `dotnet test`.
 */
export function messagesCommand(command, env = {}) {
  const at = /\bdotnet\s+test\b/.exec(command);
  if (!at) return null;
  const end = at.index + at[0].length;
  const values = Object.entries(env ?? {}).map(([name, value]) => ` -e ${name}=${/\s/.test(String(value)) ? `"${value}"` : value}`).join('');
  const rest = command.slice(end).replace(/\s(?:-v|--verbosity)\s+q(?:uiet)?\b/g, '');
  return `${command.slice(0, end)}${values}${rest} --logger "console;verbosity=normal"`;
}

/** A test name the slice gate puts into a shell command: letters, digits, _ . : - only. */
const TEST_NAME = /^[\w.:-]+$/;

/**
 * What a test runner prints when a filter matched no test while it still exits 0 (or with its own code): dotnet test
 * (VSTest), the Microsoft testing platform, Jest and pytest. A project sets verify.integration.noTests for another runner.
 */
const NO_TESTS = 'No test matches the given testcase filter|No test is available in|Zero tests ran|No tests found|no tests ran';

/**
 * What marks a Verification Command as the format check, which the slice gate leaves out: any `dotnet format` command
 * (in verify.commands always its non-modifying form). A project sets verify.format, a regular expression, for another
 * formatter's check.
 */
const FORMAT_CHECK = '\\bdotnet\\s+format\\b';

/**
 * Unreleased (2026-12-17, the coding rules after their test on Deskizr): the feature gate's `dotnet build` is a clean build.
 * An incremental build recompiles a project only when an input is newer than its last output, so the analyzers report
 * nothing on a project it skips: after `.editorconfig` is replaced by a copy that keeps its original's older date, an
 * incremental build passes while a clean one fails. `--no-incremental` goes right after
 * `dotnet build`; a command that already has it, and every other command, is left as it is.
 */
export function cleanBuild(command) {
  if (/(?:^|\s)--no-incremental(?:\s|$)/.test(command)) return command;
  return command.replace(/\bdotnet\s+build(?=\s|$)/g, 'dotnet build --no-incremental');
}

/**
 * The commands of a gate. The feature gate (the default) is every command of verify.commands, each `dotnet build` of them
 * as a clean build (cleanBuild). The slice gate is
 * the same list without the format check (verify.format, or FORMAT_CHECK; returned as skipped), and with the
 * integration command (verify.integration.command) filtered to the given tests:
 * `${command} ${filter}`, where {tests} in filter is each name put into test ({name}), joined by separator.
 * Without verify.integration the slice gate runs every command, and says so in note.
 * The slice gate's filtered command is also returned as filtered, with noTests: the pattern (verify.integration.noTests,
 * or NO_TESTS) whose match in its output means the filter matched zero tests, which fails the gate.
 * Throws on a slice gate without tests, on a test name with other characters, or on an unknown integration command.
 */
export function gateCommands(config, gate = { mode: 'feature' }) {
  if (gate.mode === 'reference') {
    const reference = config.verify?.reference;
    if (!reference) throw new Error(`no verify.reference in ${CONFIG}: the reference gate needs the commands that run the tests against the original`);
    if ((gate.tests ?? []).length === 0) throw new Error('the reference gate needs the parity tests to run against the original: --reference <test> [<test>...]');
    const plan = gateCommands({ verify: { ...reference, format: config.verify?.format } }, { mode: 'slice', tests: gate.tests });
    return { ...plan, mode: 'reference', env: reference.env ?? {} };
  }
  const verify = config.verify ?? {};
  const commands = verify.commands ?? [];
  if (gate.mode !== 'slice') return { mode: 'feature', commands: commands.map(cleanBuild), skipped: [], integrationTests: null, note: null, filtered: null, noTests: null };
  const tests = gate.tests ?? [];
  if (tests.length === 0) throw new Error('the slice gate needs the integration tests written in this slice: --slice <test> [<test>...]');
  for (const name of tests) {
    if (!TEST_NAME.test(name)) throw new Error(`"${name}" is not a test name (letters, digits, _ . : - only)`);
  }
  const integration = verify.integration;
  const format = new RegExp(verify.format || FORMAT_CHECK, 'i');
  const isFormatCheck = (c) => c !== integration?.command && format.test(c);
  const skipped = commands.filter(isFormatCheck);
  const kept = commands.filter((c) => !isFormatCheck(c));
  if (!integration?.command) {
    return { mode: 'slice', commands: kept, skipped, integrationTests: tests, note: `no verify.integration in ${CONFIG}: the slice gate runs every integration test`, filtered: null, noTests: null };
  }
  if (!commands.includes(integration.command)) {
    throw new Error(`verify.integration.command "${integration.command}" is not one of verify.commands in ${CONFIG}`);
  }
  const each = integration.test ?? '{name}';
  const joined = tests.map((name) => each.split('{name}').join(name)).join(integration.separator ?? ' ');
  const filter = (integration.filter ?? '{tests}').split('{tests}').join(joined);
  const filtered = `${integration.command} ${filter}`;
  return {
    mode: 'slice', commands: kept.map((c) => (c === integration.command ? filtered : c)), skipped, integrationTests: tests, note: null,
    filtered, noTests: integration.noTests || NO_TESTS,
  };
}

/**
 * Runs every command of the gate in order and stops at the first failure; without a gate, the feature gate.
 * A command fails on a non-zero exit code, or when its output matches verify.failPattern; the slice gate's filtered
 * integration command also fails when its output says the filter matched zero tests.
 */
/** The unit of work the gates speak of: the process's (config.process.unit, a port's roadmap item), else the slice. */
export function unitOfWork(config) {
  return config?.process?.unit || 'slice';
}

export function runVerify(root, config, onResult = () => {}, gate = { mode: 'feature' }) {
  const verify = config.verify ?? {};
  const { commands, filtered, noTests, env } = gateCommands(config, gate);
  const noTestsPattern = noTests ? new RegExp(noTests, 'i') : null;
  const failPattern = verify.failPattern ? new RegExp(verify.failPattern, 'm') : null;
  const results = [];
  for (const command of commands) {
    const run = spawnSync(command, {
      cwd: root,
      shell: verify.shell || true,
      encoding: 'utf8',
      maxBuffer: 256 * 1024 * 1024,
      ...(env ? { env: { ...process.env, ...env } } : {}),
    });
    const output = `${run.stdout ?? ''}${run.stderr ?? ''}`;
    let reason = null;
    if (run.error) reason = `could not start: ${run.error.message}`;
    else if (run.status !== 0) reason = `exit code ${run.status}`;
    else if (failPattern && failPattern.test(output)) reason = `output matches failPattern /${verify.failPattern}/`;
    else if (command === filtered && noTestsPattern?.test(output)) {
      reason = gate.mode === 'reference'
        ? 'the filter matched zero tests: the reference gate proves nothing until --reference names parity tests the original runs'
        : `the filter matched zero tests: the ${unitOfWork(config)} is not done until --slice names its integration test class`;
    }
    // output stays the last 40 lines the guard shows; fullOutput is for the printout (--verbose, the failing tests).
    const result = { command, ok: reason === null, reason, output: tail(output), fullOutput: output };
    results.push(result);
    onResult(result);
    if (!result.ok) break;
  }
  return { ok: commands.length > 0 && results.every((r) => r.ok), empty: commands.length === 0, results };
}

export function readState(root) {
  try {
    return JSON.parse(readFileSync(join(root, STATE), 'utf8'));
  } catch {
    return {};
  }
}

export function writeState(root, state) {
  writeFileSync(join(root, STATE), JSON.stringify(state, null, 2) + '\n');
}

const isMain = process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (isMain) {
  const root = projectRoot();
  const config = loadConfig(root);
  if (!config) {
    console.error(`${CONFIG} not found in ${root}. Run /setup from the kit folder first.`);
    process.exit(1);
  }
  const args = process.argv.slice(2);
  const verbose = args.includes('--verbose');
  const force = args.includes('--force');
  const [flag, ...tests] = args.filter((a) => a !== '--verbose' && a !== '--force');
  let gate;
  if (flag === undefined || (flag === '--feature' && tests.length === 0)) gate = { mode: 'feature' };
  else if (flag === '--slice') gate = { mode: 'slice', tests };
  else if (flag === '--reference') gate = { mode: 'reference', tests };
  else {
    console.error('Usage: node .claude/hooks/verify.mjs [--feature | --slice <test> [<test>...] | --reference <test> [<test>...]] [--verbose] [--force]');
    process.exit(1);
  }
  let plan;
  try {
    plan = gateCommands(config, gate);
  } catch (error) {
    console.error(`Gate not run: ${error.message}.`);
    process.exit(1);
  }
  const label = plan.mode === 'slice'
    ? `${unitOfWork(config)} gate (integration tests: ${plan.integrationTests.join(', ')})`
    : plan.mode === 'reference'
      ? `reference gate (against the original; tests: ${plan.integrationTests.join(', ')})`
      : 'feature gate (every Verification Command, every integration test)';
  // BR-17: a gate green on this tree with the same arguments is printed from the record, not run again; --force runs it.
  const recorded = plan.mode === 'reference' ? null : { gate: plan.mode, args: plan.integrationTests ?? [], tree: gateTree(root, config.specsDir) };
  const green = recorded && !force ? greenRecord(root, recorded.tree, recorded.gate, recorded.args) : null;
  if (green) {
    console.log(`gate \`${green.gate}\` green on this tree at \`${(green.commit ?? 'no commit').slice(0, 12)}\` (\`${green.date}\`): not run again; \`--force\` to run it`);
    writeState(root, { verifiedFingerprint: treeFingerprint(root, config.specsDir), gate: plan.mode, integrationTests: plan.integrationTests ?? 'all', fromRecord: GATES });
    console.log(`Verification green: ${label}.`);
    process.exit(0);
  }
  if (verbose) console.log(`Running the ${label}.`);
  if (plan.note) console.log(`Note: ${plan.note}.`);
  for (const command of plan.skipped) console.log(`SKIP  ${command}  (the format check runs once per feature, in the final review)`);
  // By default one line per command; for the failing one its failing tests and at most EXCERPT lines of its output.
  const outcome = runVerify(root, config, (r) => {
    if (verbose && r.fullOutput.trim()) console.log(r.fullOutput.trimEnd());
    console.log(`${r.ok ? 'PASS' : 'FAIL'}  ${r.command}${r.ok ? '' : `  (${r.reason})`}`);
    // PortLessons BR-41 (kit 3.25.0): the counts a quiet test run prints, so a report needs no second, verbose run.
    if (!verbose) for (const count of testCounts(r.fullOutput)) console.log(`      ${count}`);
    if (r.ok) return;
    const failed = failingTests(r.fullOutput);
    // PortLessons BR-28 (kit 3.22.0): a quiet dotnet test names no failing test; say which command shows their messages.
    const messages = failed.length === 0 ? messagesCommand(r.command, plan.env) : null;
    if (messages) console.log(`The failing tests' messages: ${messages}`);
    if (verbose) return;
    if (failed.length > 0) {
      console.log(`Failing tests (${failed.length}):`);
      for (const t of failed) console.log(`  ${t.name}${t.assertion ? `\n    ${t.assertion}` : ''}`);
    }
    const excerpt = tail(r.fullOutput, EXCERPT);
    if (excerpt) console.log(`Last ${Math.min(EXCERPT, excerpt.split('\n').length)} lines of its output (--verbose for all):\n${excerpt}`);
  }, gate);
  if (outcome.empty) {
    console.error(`No commands under "${plan.mode === 'reference' ? 'verify.reference.commands' : 'verify.commands'}" in ${CONFIG}.`);
    process.exit(1);
  }
  if (plan.mode === 'reference') {
    // The reference gate proves the tests against the original, not the project: the verified tree stays as it is.
    console.log(`Verification ${outcome.ok ? 'green' : 'red'}: ${label}.`);
    process.exit(outcome.ok ? 0 : 1);
  }
  const ran = { gate: plan.mode, integrationTests: plan.integrationTests ?? 'all' };
  recordGate(root, { ...recorded, ok: outcome.ok });
  if (outcome.ok) {
    writeState(root, { verifiedFingerprint: treeFingerprint(root, config.specsDir), ...ran });
    console.log(`Verification green: ${label}.`);
  } else {
    // A red run of either gate clears the verified tree: the guard then runs every command and refuses a slice file.
    writeState(root, { ...ran, failed: outcome.results.at(-1).command });
    console.log(`Verification red: ${label}.`);
  }
  process.exit(outcome.ok ? 0 : 1);
}
