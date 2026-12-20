#!/usr/bin/env node
// PreToolUse hook of the spec-driven kit, installed as <project>/.claude/hooks/guard.mjs. Reads the
// hook input on stdin; exit 2 blocks the tool call and shows the reason to Claude; a JSON decision
// on stdout asks the user for a confirmation. Does nothing until .claude/spec-driven.json exists.
//
// Guards:
//   1. No source edits on a protected branch (Claude's own files are allowed), and no spec files
//      there either: every spec is written on a branch of its own.
//   2. No slice file (_specs/<Feature>/slice-<n>.md, written by builds before kit 2.6.0) while the
//      Verification Commands fail.
//   3. No git command that changes files, history or branches inside the review agents; the
//      read-only review agents write nothing but their report under artifacts/ (the parity reviewer:
//      artifacts/P-<nnn>-parity-report.md only).
//   4. git commit and git push: refused on a protected branch (the project's list, and always
//      main, master, dev and release/*); a force-push and a tag deletion are refused always;
//      the working branch (workingBranch, dev when absent; kit 3.29.0) is the exception: commit and push there, and a
//      push that names it, pass without a prompt, attended or in a job; its history is never rewritten (commit --amend,
//      rebase, reset to a revision, filter-branch, filter-repo) and it is never deleted, renamed or force-moved. It is no
//      working branch, and stays protected, when it is the baseBranch, when the project lists it in protectedBranches,
//      or when no main line (baseBranch, main or master) exists locally or on origin: then it is the main line itself;
//      otherwise the user is asked in an attended session, and an unattended job (ZYGGY_JOB set,
//      nobody there to answer) passes them on to the job's own permissions. The owner's standing grants
//      (ownerGrants in .claude/spec-driven.json, a grant only when it is the literal true) pass a commit or a
//      push that would be asked without a prompt; what is refused stays refused. The base branch (baseBranch,
//      main when absent) is protected too.
//   5. The read-only folders (readOnlyDirs: the original of a port): no Edit, Write or NotebookEdit of a file under
//      one, from any session or agent, on any branch; a git command (git or git.exe, any letter case) that reaches one
//      passes only with a reading subcommand, without a setting that names a program (-c, --config-env; PROGRAM_SETTINGS),
//      without grep -O and without --output into one; format-patch -o and archive -o into one are refused. Checked before
//      every other verdict, also inside a subshell, braces or a command substitution. The PowerShell tool's command is
//      read by PowerShell's rules (a backslash is a plain character, the backtick escapes), Bash's by Bash's. Paths are
//      compared in their real form (links followed); letter case is ignored on Windows only, where a drive path in its
//      MSYS form (/d/..., /cygdrive/d/..., /mnt/d/...) is the same path, also for the protected-branch check. A path in a
//      variable, eval, bash -c, a script, xargs, GIT_DIR or GIT_WORK_TREE and a plain shell write cannot be seen by a hook.
//   6. The owner's grants: no Edit, Write or NotebookEdit of .claude/spec-driven.json that would change ownerGrants
//      (compared as granted or not) or leave the file invalid JSON, from any session or agent, on any branch. A shell
//      write to the file cannot be seen by a hook.
//
// With a process in the config (a process pack such as porting), every message that cites a rule file cites the
// process's rule and names its unit of work; without one, a project without the spec-driven rules file is cited none.

import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, realpathSync } from 'node:fs';
import { basename, dirname, isAbsolute, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gateTree, greenRecord, loadConfig, projectRoot, readState, runVerify, treeFingerprint, writeState } from './verify.mjs';

const REVIEW_AGENTS = ['spec-critic', 'spec-reviewer', 'parity-reviewer'];
/** Review agents that change no file but their report (parity-reviewer: the porting pack's, which has no tools list). */
const REPORT_ONLY_AGENTS = ['spec-critic', 'spec-reviewer', 'parity-reviewer'];
/** The report channel of the review agents: one file per report, ignored by git. */
const REPORT_FILE = /^artifacts\/[^/]+-report\.md$/;
/** The review agents whose report has a narrower name: the parity reviewer writes an item's parity report only. */
const REPORT_FILES = { 'parity-reviewer': { pattern: /^artifacts\/P-\d{3}-parity-report\.md$/, name: 'artifacts/P-<nnn>-parity-report.md' } };
const reportOf = (agent) => REPORT_FILES[agent] ?? { pattern: REPORT_FILE, name: 'artifacts/<name>-report.md' };
/** Branches on which commit and push are refused whatever the project's list says. */
export const ALWAYS_PROTECTED = ['main', 'master', 'dev', 'release/*'];
const MUTATING_GIT =
  /\b[Gg][Ii][Tt]\b[^|;&\n]*?\s(commit|push|add|rm|mv|reset|checkout|switch|restore|stash|clean|merge|rebase|cherry-pick|revert|apply|am|tag)\b/;
/** Global git options that take a value as the next token (git -C <path> commit ...). */
const GIT_OPTIONS_WITH_VALUE = new Set(['-C', '-c', '--git-dir', '--work-tree', '--namespace', '--exec-path', '--super-prefix', '--config-env']);
const SHORT_FLAG = (letter) => new RegExp(`^-[a-zA-Z]*${letter}[a-zA-Z]*$`);
/** git, git.exe, or a path to either, in any letter case (BR-14). */
const isGit = (token) => /(^|[\\/])git(\.exe)?$/i.test(token);
/**
 * The settings that name a program git runs, or a file of further settings, from git's documentation (git-config): on a
 * command that reaches a read-only folder they are refused (BR-14). Matched on the lower-case name.
 */
const PROGRAM_SETTINGS = [
  /^core\./, /^diff\.external$/, /^diff\..+\.(command|textconv)$/, /^(difftool|mergetool)\./, /^merge\..+\.driver$/,
  /^filter\..+\.(clean|smudge|process)$/, /^pager\./, /^alias\./, /^gpg\.(.+\.)?program$/, /^include\.path$/, /^includeif\..+\.path$/,
  /^credential\.(.+\.)?helper$/, /^sequence\.editor$/, /^interactive\.difffilter$/, /^(browser|man)\..+\.(cmd|path)$/, /^web\.browser$/,
  /^man\.viewer$/, /^uploadpack\.packobjectshook$/, /^remote\..+\.(uploadpack|receivepack)$/, /^submodule\..+\.update$/,
];
const namesProgram = (setting) => {
  const name = String(setting).split('=')[0].toLowerCase();
  return PROGRAM_SETTINGS.some((pattern) => pattern.test(name));
};
/** git grep -O<pager> or --open-files-in-pager: the files are opened in a program (a short flag cluster, up to a flag that takes a value). */
const opensPager = (arg) => /^--open-files-in-pager(=|$)/.test(arg) || (/^-[a-zA-Z]/.test(arg) && /^[^efABCm]*O/.test(arg.slice(1)));
/** The options by which a git subcommand writes its files into a folder of its choice: format-patch -o, archive -o. */
const OUTPUT_DIR_OPTIONS = { 'format-patch': /^(?:-o(.+)?|--output-directory(?:=(.*))?)$/, archive: /^-o(.+)?$/ };
/** The git subcommands that only read: the only ones that pass on a read-only folder. */
const READING_GIT = new Set(['log', 'show', 'status', 'diff', 'rev-parse', 'rev-list', 'ls-files', 'ls-tree', 'cat-file', 'blame', 'grep', 'describe']);
/** Words that may stand before a simple command: a brace group, a negation, a shell keyword. */
const LEADING_WORDS = /^(\{|\}|!|if|then|elif|else|do|while|until|time)$/;
/** Shell commands that change the session's folder for the rest of the command. */
const CHANGE_DIR = /^(cd|pushd|push-location|set-location|sl|chdir)$/i;
/** The rules file the spec-driven workflow installs at level 3. */
const RULES_FILE = '.claude/rules/spec-driven.md';
/** The project's config, the file that holds the owner's grants (BR-7). */
const CONFIG_FILE = '.claude/spec-driven.json';
/** The owner's grants (BR-1). */
const GRANTS = ['commit', 'push', 'mergeByPullRequest'];

/** The grants of a config, each true only when its value is the JSON literal true (BR-1). */
export function grantsOf(config) {
  const recorded = config && typeof config === 'object' ? config.ownerGrants : null;
  return Object.fromEntries(GRANTS.map((grant) => [grant, Boolean(recorded && typeof recorded === 'object' && recorded[grant] === true)]));
}

/** The working branch a config names (DevBranchFlow BR-1): workingBranch when it is a name, dev otherwise. */
export function workingBranchOf(config) {
  return typeof config?.workingBranch === 'string' && config.workingBranch.trim() ? config.workingBranch.trim() : 'dev';
}

/**
 * The working branch of a project as { name, active, why } (DevBranchFlow BR-4): active unless it is the base branch,
 * the project lists it as protected, or no main line exists; why says which, for the refusal. refs: the project's local
 * and origin branch names (null when they cannot be read: then no main line is known and it stays protected).
 */
export function workingBranchFor(config, refs) {
  const name = workingBranchOf(config);
  const base = baseBranchOf(config);
  if (name === base) return { name, active: false, why: "it is the project's base branch (baseBranch), its main line" };
  if (matchesBranch(name, config?.protectedBranches ?? [])) return { name, active: false, why: 'the project lists it in protectedBranches' };
  const lines = [...new Set([base, 'main', 'master'])].filter((line) => line !== name);
  if (!refs || !lines.some((line) => refs.has(line) || refs.has(`origin/${line}`))) {
    return { name, active: false, why: `no main line exists (${lines.join(', ')}, neither locally nor on origin), so "${name}" is the project's main line` };
  }
  return { name, active: true, why: null };
}

/** The base branch of a config (BR-2): baseBranch when it is a name, main otherwise. */
export function baseBranchOf(config) {
  return typeof config?.baseBranch === 'string' && config.baseBranch.trim() ? config.baseBranch.trim() : 'main';
}
const HOW_TO_BRANCH = '(git fetch, then git switch -c <branch> origin/<base>)';

const SPEC_DRIVEN_WORDING = {
  protectedGit: (subcommand) => `Create or switch to the spec's branch as ${RULES_FILE} § One branch per spec says, then ${subcommand} there.`,
  commit: `git commit is the user's acceptance of the work; the user confirms it (${RULES_FILE} § Commit and push).`,
  push: `git push publishes the branch; the user confirms it (${RULES_FILE} § Commit and push).`,
  howToBranch: `Switch to the branch named in the spec's Status, or create one as ${RULES_FILE} § One branch per spec says ${HOW_TO_BRANCH}, then continue there.`,
  specOwnBranch: true,
};

/**
 * The guard's words for the project (BR-16): with a process, its rule file and its unit of work, never the spec;
 * without one, today's texts when the spec-driven rules file is installed, and no rule file cited when it is not.
 */
export function wordingFor(root, config) {
  const proc = config?.process;
  if (proc?.rule) {
    const rule = `.claude/rules/${proc.rule}.md`;
    const unit = proc.unit || 'unit of work';
    return {
      protectedGit: (subcommand) => `Create or switch to the ${unit}'s branch as ${rule} says, then ${subcommand} there.`,
      commit: `git commit is the user's acceptance of the work; the user confirms it (${rule}).`,
      push: `git push publishes the branch; the user confirms it (${rule}).`,
      howToBranch: `Create or switch to the ${unit}'s branch as ${rule} says ${HOW_TO_BRANCH}, then continue there.`,
      specOwnBranch: false,
    };
  }
  if (existsSync(join(root, RULES_FILE))) return SPEC_DRIVEN_WORDING;
  return {
    protectedGit: (subcommand) => `Create or switch to a branch of its own ${HOW_TO_BRANCH}, then ${subcommand} there.`,
    commit: 'git commit is the user\'s acceptance of the work; the user confirms it.',
    push: 'git push publishes the branch; the user confirms it.',
    howToBranch: `Create or switch to a branch of its own ${HOW_TO_BRANCH}, then continue there.`,
    specOwnBranch: true,
  };
}

const WINDOWS = process.platform === 'win32';
const CASELESS = WINDOWS;
const slashes = (path) => String(path).split('\\').join('/');

/** A path with either slash as forward slashes; on Windows a drive path in its MSYS form (/d/..., /cygdrive/d/..., /mnt/d/...) as D:/... (BR-14). */
export function nativePath(path) {
  const text = slashes(path);
  if (!WINDOWS) return text;
  const drive = /^\/(?:cygdrive\/|mnt\/)?([a-zA-Z])(\/.*)?$/.exec(text);
  return drive ? `${drive[1].toUpperCase()}:${drive[2] ?? '/'}` : text;
}

/**
 * The real form of a path (BR-14): absolute (a relative one from base), either slash, the MSYS form and `..` resolved, every link and
 * junction followed through its nearest existing parent; in lower case on Windows, where letter case does not count.
 */
export function realForm(path, base) {
  const resolved = resolve(nativePath(base), nativePath(path));
  let current = resolved;
  const rest = [];
  while (!existsSync(current)) {
    const parent = dirname(current);
    if (parent === current) break;
    rest.unshift(basename(current));
    current = parent;
  }
  let real = resolved;
  if (existsSync(current)) {
    try {
      real = join(realpathSync.native(current), ...rest);
    } catch {
      real = resolved;
    }
  }
  return CASELESS ? real.toLowerCase() : real;
}

/** The read-only folders of the config, each as listed and in its real form. */
function readOnlyFolders(root, config) {
  return (config.readOnlyDirs ?? []).map((listed) => ({ listed, real: realForm(listed, root) }));
}

/** The read-only folder (as listed) a path lies under, compared on whole folder names, or null. */
function readOnlyFolder(path, base, folders) {
  if (!folders.length) return null;
  const real = realForm(path, base);
  const under = (dir) => real === dir || real.startsWith(dir.endsWith(sep) ? dir : dir + sep);
  return folders.find((folder) => under(folder.real))?.listed ?? null;
}

const readOnlyMessage = (path, dir) => `${path} is under the read-only folder ${dir}: the original of a port is never changed. Write in the target project.`;

function block(reason) {
  console.error(`spec-driven guard: ${reason}`);
  process.exit(2);
}

function ask(reason) {
  const output = { hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: 'ask', permissionDecisionReason: `spec-driven guard: ${reason}` } };
  console.log(JSON.stringify(output));
  process.exit(0);
}

function relativePath(root, written) {
  const file = WINDOWS ? nativePath(written) : written; // the MSYS form as that path, as the read-only check reads it (BR-14)
  const rel = relative(root, isAbsolute(file) ? file : resolve(root, file));
  if (rel.startsWith('..') || isAbsolute(rel)) return null; // outside the project
  return rel.split('\\').join('/');
}

function allowedOnProtected(rel, entries) {
  return entries.some((entry) => (entry.endsWith('/') ? rel.startsWith(entry) : rel === entry));
}

/** Whether a branch name matches one of the patterns (an exact name, or a glob with `*`). */
export function matchesBranch(branch, patterns) {
  return patterns.some((pattern) => {
    if (!pattern.includes('*')) return branch === pattern;
    const parts = pattern.split('*').map((part) => part.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'));
    return new RegExp(`^${parts.join('.*')}$`).test(branch);
  });
}

/** The project's local branches and origin's, as names (main, origin/main), or null when git cannot say. */
function branchRefs(root) {
  try {
    const out = execFileSync('git', ['for-each-ref', '--format=%(refname)', 'refs/heads', 'refs/remotes/origin'], { cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] });
    return new Set(out.split(/\r?\n/).filter(Boolean).map((ref) => ref.replace(/^refs\/heads\//, '').replace(/^refs\/remotes\//, '')));
  } catch {
    return null;
  }
}

/** Whether a word names a commit in the project's repository (git rev-parse --verify). */
function revisionIn(root) {
  return (word) => {
    try {
      execFileSync('git', ['rev-parse', '--verify', '--quiet', `${word}^{commit}`], { cwd: root, stdio: 'ignore' });
      return true;
    } catch {
      return false;
    }
  };
}

/** A word that reads as a revision without asking git: ~ or ^, @{...}, a hash, ORIG_HEAD and its kind (HEAD alone is no rewrite). */
const REVISION_FORM = /[~^]|@\{|^[0-9a-f]{7,40}$|^[A-Z_]+_HEAD$/;

/**
 * The rewrite of the working branch's history, or its deletion, a git command makes, as a reason, or null (DevBranchFlow
 * BR-2). onIt: the session is on the working branch; isRevision: whether a word names a commit.
 */
function rewritesWorkingBranch(subcommand, args, name, onIt, isRevision) {
  const options = args.filter((arg) => arg.startsWith('-'));
  const operands = args.filter((arg) => !arg.startsWith('-'));
  const has = (...flags) => options.some((arg) => flags.includes(arg));
  if (subcommand === 'branch') {
    const deletes = has('--delete') || options.some((arg) => SHORT_FLAG('[dD]').test(arg));
    const moves = has('--move') || options.some((arg) => SHORT_FLAG('[mM]').test(arg));
    const forces = has('--force') || options.some((arg) => SHORT_FLAG('f').test(arg));
    if ((deletes || forces) && operands[0] === name) return `the working branch "${name}" is never deleted or force-moved`;
    if (moves && (operands[0] === name || (onIt && operands.length === 1))) return `the working branch "${name}" is never renamed`;
    return null;
  }
  if (subcommand === 'switch' || subcommand === 'checkout') {
    const flag = subcommand === 'switch' ? /^(-C|--force-create)$/ : /^-B$/;
    for (let i = 0; i < args.length; i++) {
      if ((flag.test(args[i]) && args[i + 1] === name) || args[i] === `--force-create=${name}`) return `the working branch "${name}" is never reset by ${args[i]}`;
    }
    return null;
  }
  if (!onIt) return null;
  if (subcommand === 'commit' && has('--amend')) return `git commit --amend rewrites the history of the working branch "${name}"`;
  if (subcommand === 'rebase' && !has('--abort', '--quit')) return `git rebase rewrites the history of the working branch "${name}"`;
  if (subcommand === 'filter-branch' || subcommand === 'filter-repo') return `git ${subcommand} rewrites the history of the working branch "${name}"`;
  if (subcommand === 'reset') {
    if (has('--hard', '--soft', '--mixed', '--keep', '--merge')) return `git reset ${options.join(' ')} rewrites the history of the working branch "${name}"`;
    const end = args.indexOf('--');
    const first = (end < 0 ? args : args.slice(0, end)).find((arg) => !arg.startsWith('-'));
    if (first && first !== 'HEAD' && (REVISION_FORM.test(first) || isRevision(first))) return `git reset ${first} rewrites the history of the working branch "${name}"`;
  }
  return null;
}

function currentBranch(root) {
  try {
    return execFileSync('git', ['rev-parse', '--abbrev-ref', 'HEAD'], { cwd: root, encoding: 'utf8' }).trim();
  } catch {
    return null; // not a repository, or no commit yet
  }
}

/** The lines of a shell command without heredoc bodies: a commit message is not a command. */
function commandLines(command) {
  const lines = [];
  let marker = null;
  for (const line of String(command).split(/\r?\n/)) {
    if (marker !== null) {
      if (line.trim() === marker) marker = null;
      continue;
    }
    lines.push(line);
    const heredoc = /<<-?\s*(?:'([^']+)'|"([^"]+)"|(\w+))/.exec(line);
    if (heredoc) marker = heredoc[1] ?? heredoc[2] ?? heredoc[3];
  }
  return lines;
}

/**
 * Splits a line into simple commands (on |, ||, ;, &, &&, and the parentheses and backticks of a subshell or a command
 * substitution), each as quote-aware tokens, without the brace, negation or shell keyword before the command. Bash's rules
 * by default; with shell 'powershell' PowerShell's: a backslash is a plain character, the backtick escapes the next one
 * (outside quotes and inside double quotes) and starts no command, and a doubled quote inside quotes is the quote itself.
 */
function simpleCommands(line, shell = 'bash') {
  const powershell = shell === 'powershell';
  const escape = powershell ? '`' : '\\';
  const commands = [];
  let tokens = [];
  let token = '';
  let inToken = false;
  let quote = null;
  const endToken = () => {
    if (inToken) tokens.push(token);
    token = '';
    inToken = false;
  };
  const endCommand = () => {
    endToken();
    if (tokens.length) commands.push(tokens);
    tokens = [];
  };
  for (let i = 0; i < line.length; i++) {
    const char = line[i];
    if (quote) {
      if (powershell && char === quote && line[i + 1] === quote) token += line[++i];
      else if (powershell && quote === '"' && char === escape && i + 1 < line.length) token += line[++i];
      else if (char === quote) quote = null;
      else token += char;
      continue;
    }
    if (char === '"' || char === "'") {
      quote = char;
      inToken = true;
    } else if (char === escape && i + 1 < line.length) {
      token += line[++i];
      inToken = true;
    } else if (/\s/.test(char)) {
      endToken();
    } else if (char === '|' || char === ';' || char === '&' || char === '(' || char === ')' || (char === '`' && !powershell)) {
      endCommand(); // a subshell, a command substitution and their ends start a command of their own
    } else {
      token += char;
      inToken = true;
    }
  }
  endCommand();
  return commands.map((command) => {
    let start = 0;
    while (start < command.length - 1 && LEADING_WORDS.test(command[start])) start += 1;
    return command.slice(start);
  }).filter((command) => !(command.length === 1 && LEADING_WORDS.test(command[0])));
}

/** The git subcommand and its arguments of a token list, or null when it is not a git command. */
function gitInvocation(tokens) {
  let i = tokens.findIndex(isGit);
  if (i < 0) return null;
  for (i += 1; i < tokens.length; i++) {
    const token = tokens[i];
    if (!token.startsWith('-')) break;
    if (GIT_OPTIONS_WITH_VALUE.has(token)) i += 1;
  }
  if (i >= tokens.length) return null;
  return { subcommand: tokens[i], args: tokens.slice(i + 1) };
}

/**
 * The first git command of a shell command that reaches a read-only folder with a subcommand outside the reading list,
 * with a setting that names a program (PROGRAM_SETTINGS, by -c or --config-env) or with grep -O, or that writes its
 * --output, format-patch -o or archive -o into one, as { path, dir }, or null (BR-14). shell: 'bash' or 'powershell'. It reaches the folder when -C, --git-dir or --work-tree names it or a folder under it (the value as the next
 * word or after =, a relative one from the current folder, a Windows drive path in its MSYS form too), when a cd, pushd
 * or Set-Location into it stands earlier in the same command, or when the session's folder lies under it.
 */
export function gitIntoReadOnly(command, cwd, folders, shell = 'bash') {
  if (!folders.length) return null;
  let here = nativePath(cwd);
  for (const line of commandLines(command)) {
    for (const tokens of simpleCommands(line, shell)) {
      if (CHANGE_DIR.test(tokens[0] ?? '')) {
        const target = tokens.slice(1).find((token) => !token.startsWith('-'));
        if (target) here = resolve(here, nativePath(target));
        continue;
      }
      const at = tokens.findIndex(isGit);
      if (at < 0) continue;
      let dir = here;
      const reached = [here];
      let programSetting = false;
      let i = at + 1;
      for (; i < tokens.length && tokens[i].startsWith('-'); i++) {
        const token = tokens[i];
        const inline = /^(--git-dir|--work-tree|--config-env)=(.*)$/.exec(token);
        if (inline?.[1] === '--config-env') {
          programSetting ||= namesProgram(inline[2]);
        } else if (inline) {
          reached.push(resolve(dir, nativePath(inline[2])));
        } else if (GIT_OPTIONS_WITH_VALUE.has(token)) {
          const value = tokens[++i] ?? '';
          if (token === '-C') {
            dir = resolve(dir, nativePath(value));
            reached.push(dir);
          } else if (token === '--git-dir' || token === '--work-tree') {
            reached.push(resolve(dir, nativePath(value)));
          } else if (token === '-c' || token === '--config-env') {
            programSetting ||= namesProgram(value);
          }
        }
      }
      const subcommand = tokens[i] ?? '';
      const args = tokens.slice(i + 1);
      const outputDir = OUTPUT_DIR_OPTIONS[subcommand];
      for (let k = 0; k < args.length; k++) {
        const output = /^--output(?:=(.*))?$/.exec(args[k]) ?? outputDir?.exec(args[k]);
        if (!output) continue;
        const path = output[1] ?? output[2] ?? args[++k] ?? '';
        const found = path ? readOnlyFolder(resolve(dir, nativePath(path)), cwd, folders) : null;
        if (found) return { path, dir: found };
      }
      const pager = subcommand === 'grep' && args.some(opensPager);
      if (READING_GIT.has(subcommand) && !programSetting && !pager) continue;
      for (const path of reached) {
        const found = readOnlyFolder(path, cwd, folders);
        if (found) return { path, dir: found };
      }
    }
  }
  return null;
}

/** The branch a push refspec writes to (`src:dst` gives dst), without refs/heads/. */
function pushTarget(refspec) {
  const dst = refspec.includes(':') ? refspec.slice(refspec.indexOf(':') + 1) : refspec;
  return dst.replace(/^refs\/heads\//, '');
}

/**
 * What the guard does with a shell command, as { action: 'block' | 'ask' | 'pass', reason }.
 * context: { branch, protectedBranches, baseBranch, grants, unattended, wording, shell, working, isRevision } (wording from
 * wordingFor, today's texts without it; shell 'powershell' for the PowerShell tool, Bash's rules otherwise; grants from
 * grantsOf, none without them; working from workingBranchFor, no working branch without it; isRevision whether a word
 * names a commit, by its form only without it).
 * A commit or push that would be asked passes when its grant holds; a command of several is asked once, with the first
 * reason not granted (BR-3, BR-4). On the working branch, and for a push that names only it, nothing is asked
 * (DevBranchFlow BR-1); its rewrite and its deletion are refused (BR-2).
 */
export function judgeGitCommand(command, context) {
  const working = context.working ?? null;
  const protectedBranches = [...new Set([...ALWAYS_PROTECTED, ...(context.protectedBranches ?? []), ...(context.baseBranch ? [context.baseBranch] : [])])]
    .filter((pattern) => !(working?.active && pattern === working.name));
  const isRevision = context.isRevision ?? (() => false);
  const onWorking = Boolean(working && context.branch === working.name);
  /** Why the working branch is protected here, for a refusal that names it (DevBranchFlow BR-4). */
  const heldBack = (branch) => (working && !working.active && branch === working.name ? ` "${branch}" is not the working branch here: ${working.why}.` : '');
  const wording = context.wording ?? SPEC_DRIVEN_WORDING;
  const grants = context.grants ?? {};
  let judged = false;
  let confirm = null;
  for (const line of commandLines(command)) {
    for (const tokens of simpleCommands(line, context.shell)) {
      const git = gitInvocation(tokens);
      if (!git) continue;
      const { subcommand, args } = git;
      if (subcommand === 'tag' && args.some((arg) => arg === '--delete' || SHORT_FLAG('d').test(arg))) {
        return { action: 'block', reason: 'a tag is never deleted by Claude (git tag -d). Leave the tag and report it.' };
      }
      if (working) {
        const rewrite = rewritesWorkingBranch(subcommand, args, working.name, onWorking, isRevision);
        if (rewrite) return { action: 'block', reason: `${rewrite}: it is shared, and its pushed history stays as it is. Add a commit that undoes the change instead, or leave it to the user.` };
      }
      if (subcommand !== 'commit' && subcommand !== 'push') continue;
      let toWorking = Boolean(working?.active && onWorking);
      if (subcommand === 'push') {
        const options = args.filter((arg) => arg.startsWith('-'));
        const operands = args.filter((arg) => !arg.startsWith('-'));
        const forced = options.some((arg) => arg === '--force' || arg.startsWith('--force-with-lease') || arg === '--force-if-includes' || SHORT_FLAG('f').test(arg));
        if (forced || operands.some((arg) => arg.startsWith('+'))) {
          return { action: 'block', reason: 'a force-push (git push --force, -f, --force-with-lease, +refspec) is never run by Claude. Push without force, or leave it to the user.' };
        }
        if (options.some((arg) => arg === '--delete' || SHORT_FLAG('d').test(arg)) || operands.some((arg) => arg.startsWith(':'))) {
          return { action: 'block', reason: 'a remote branch or tag is never deleted by Claude (git push --delete, git push <remote> :<ref>). Leave it and report it.' };
        }
        const named = operands.slice(1).map(pushTarget).find((target) => target !== 'HEAD' && matchesBranch(target, protectedBranches));
        if (named) return { action: 'block', reason: `"${named}" is a protected branch and is never pushed to by Claude; it changes through a pull request.${heldBack(named)}` };
        const targets = operands.slice(1).map(pushTarget);
        if (working?.active && targets.length && targets.every((target) => target === working.name)) toWorking = true;
      }
      if (context.branch && matchesBranch(context.branch, protectedBranches)) {
        return {
          action: 'block',
          reason: `"${context.branch}" is a protected branch: no git ${subcommand} there.${heldBack(context.branch)} ${wording.protectedGit(subcommand)}`,
        };
      }
      judged = true;
      if (toWorking) continue; // the working branch: no prompt, attended or in a job (DevBranchFlow BR-1)
      if (!grants[subcommand]) confirm ??= subcommand === 'push' ? wording.push : wording.commit;
    }
  }
  if (!judged) return { action: 'pass', reason: null };
  if (confirm === null) return { action: 'pass', reason: "the working branch, or the owner's standing grant in .claude/spec-driven.json" };
  if (context.unattended) return { action: 'pass', reason: 'unattended job: the job\'s own permissions decide' };
  return { action: 'ask', reason: confirm };
}

/** The config text an Edit or Write would leave, or null when it cannot be told (NotebookEdit). */
function configAfter(current, tool, args) {
  if (tool === 'Write') return String(args.content ?? '');
  if (tool !== 'Edit') return null;
  const oldText = String(args.old_string ?? '');
  const newText = String(args.new_string ?? '');
  if (!oldText || !current.includes(oldText)) return current; // the Edit tool changes nothing then
  if (args.replace_all) return current.split(oldText).join(newText);
  const at = current.indexOf(oldText);
  return current.slice(0, at) + newText + current.slice(at + oldText.length);
}

const sameGrants = (a, b) => GRANTS.every((grant) => a[grant] === b[grant]);
const GRANTS_MESSAGE = `ownerGrants in ${CONFIG_FILE} are the owner's standing permission and are never changed by Claude. Ask the owner to change them by hand or through /setup.`;

/** BR-7: an Edit, Write or NotebookEdit of the config is blocked when it would change the grants or leave invalid JSON. */
function judgeConfigEdit(file, tool, args) {
  const current = existsSync(file) ? readFileSync(file, 'utf8') : '';
  let before = {};
  try {
    before = current.trim() ? JSON.parse(current) : {};
  } catch {
    before = {};
  }
  const text = configAfter(current, tool, args);
  if (text === null) block(GRANTS_MESSAGE);
  let after;
  try {
    after = JSON.parse(text);
  } catch {
    block(`the edit would leave ${CONFIG_FILE} invalid JSON; the guard reads it. Write valid JSON.`);
  }
  if (!sameGrants(grantsOf(before), grantsOf(after))) block(GRANTS_MESSAGE);
}

function main() {
  const input = JSON.parse(readFileSync(0, 'utf8') || '{}');
  const root = projectRoot();
  const config = loadConfig(root);
  if (!config) return;

  const tool = input.tool_name;
  const args = input.tool_input ?? {};
  const agent = String(input.agent_type ?? '').split(':').pop();
  const inReviewAgent = [...(config.reviewAgents ?? REVIEW_AGENTS), ...REPORT_ONLY_AGENTS].includes(agent);
  const report = reportOf(agent);
  const specsDir = (config.specsDir ?? '_specs').replace(/\/+$/, '');
  const wording = wordingFor(root, config);
  const folders = readOnlyFolders(root, config);

  if (tool === 'Bash' || tool === 'PowerShell') {
    const command = String(args.command ?? '');
    // First: before the review agents' limits and the commit and push verdicts.
    const shell = tool === 'PowerShell' ? 'powershell' : 'bash';
    const reach = gitIntoReadOnly(command, input.cwd ? String(input.cwd) : process.cwd(), folders, shell);
    if (reach) block(readOnlyMessage(reach.path, reach.dir));
    const match = inReviewAgent && MUTATING_GIT.exec(command);
    if (match) {
      block(`the ${agent} agent reviews and does not run "git ${match[1]}". Report what you found instead.`);
    }
    const verdict = judgeGitCommand(command, {
      branch: currentBranch(root),
      working: /\bgit(\.exe)?\b/i.test(command) ? workingBranchFor(config, branchRefs(root)) : null,
      isRevision: revisionIn(root),
      protectedBranches: config.protectedBranches ?? [],
      baseBranch: baseBranchOf(config),
      grants: grantsOf(config),
      unattended: Boolean(process.env.ZYGGY_JOB),
      wording,
      shell,
    });
    if (verdict.action === 'block') block(verdict.reason);
    if (verdict.action === 'ask') ask(verdict.reason);
    return;
  }

  if (tool !== 'Edit' && tool !== 'Write' && tool !== 'NotebookEdit') return;
  const file = args.file_path ?? args.notebook_path;
  if (!file) return;
  const readOnly = readOnlyFolder(file, root, folders);
  if (readOnly) block(readOnlyMessage(file, readOnly)); // first: before the outside-the-project return and the report channel
  const rel = relativePath(root, file);
  if (rel === null) return;
  if (rel === CONFIG_FILE) judgeConfigEdit(join(root, CONFIG_FILE), tool, args); // the owner's grants (BR-7), before every other verdict

  if (inReviewAgent && report.pattern.test(rel)) return; // the report channel, on any branch; the parity reviewer's is narrower
  if (REPORT_ONLY_AGENTS.includes(agent)) {
    block(`the ${agent} agent changes no file: the only file it writes is its report, ${report.name}. Report what you found there.`);
  }
  if (inReviewAgent && rel.startsWith(`${specsDir}/`)) {
    block(`the ${agent} agent does not change specs. Report what you found instead.`);
  }

  const allowed = config.allowOnProtected ?? [`${specsDir}/`, '.claude/', 'CLAUDE.md'];
  const branch = currentBranch(root);
  const onProtected = branch && matchesBranch(branch, config.protectedBranches ?? []);
  const { howToBranch } = wording;
  if (onProtected && new RegExp(`^${specsDir}/[^/]+/`).test(rel)) {
    block(wording.specOwnBranch
      ? `"${branch}" is a protected branch, and every spec is written on a branch of its own. ${howToBranch}`
      : `"${branch}" is a protected branch, and ${rel} is written on a branch of its own. ${howToBranch}`);
  }
  if (onProtected && !allowedOnProtected(rel, allowed)) {
    block(`"${branch}" is a protected branch and ${rel} is not one of Claude's own files. ${howToBranch}`);
  }

  if (new RegExp(`^${specsDir}/[^/]+/slice-\\d+\\.md$`).test(rel)) {
    const fingerprint = treeFingerprint(root, specsDir);
    if (readState(root).verifiedFingerprint === fingerprint) return;
    // LessonsLearnedDeskizr BR-16, BR-17: a gate the committed record holds green on this tree (another worktree's run).
    if (greenRecord(root, gateTree(root, specsDir))) return;
    const outcome = runVerify(root, config);
    if (outcome.empty) return; // nothing established yet; the slice file says so
    if (!outcome.ok) {
      const failed = outcome.results.at(-1);
      block(
        'a slice file is written after the proof, and the Verification Commands fail.\n' +
          `FAIL  ${failed.command}  (${failed.reason})\n${failed.output}\n` +
          'Make them pass (node .claude/hooks/verify.mjs), then write it.',
      );
    }
    writeState(root, { verifiedFingerprint: fingerprint });
  }
}

const isMain = process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (isMain) {
  try {
    main();
  } catch (error) {
    // A broken guard must be seen, not silently skipped: exit 1 shows the error without blocking.
    console.error(`spec-driven guard failed: ${error.message}`);
    process.exit(1);
  }
}
