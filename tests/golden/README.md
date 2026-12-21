# Golden files — canonical envelopes and their signatures

Each case is three files that must stay **byte-exact**:

| File | Contents |
|------|----------|
| `<case>.md` | The envelope exactly as it sits on the bus (front matter + body). |
| `<case>.canonical` | The exact bytes `EnvelopeSigner.Canonicalize` must produce for `<case>.md` (founding spec §4 "Canonical form, normative details"): the front matter re-emitted without the top-level `sig` key, keys in ordinal order at every level, every line ending in `\n`, then `---\n`, then the body bytes unchanged. No opening `---`, no BOM. |
| `<case>.sig` | The HMAC-SHA256 of `<case>.canonical` under the case's test key: **64 lowercase hexadecimal characters, no newline**. The `.md` carries the same digest as `sig: hmac-sha256:<hex>`. |

## Test keys

Synthetic, fixed by `_specs/03-envelope-signing.md`; never a real credential. Each secret is the UTF-8 bytes of the string (32 bytes).

| Key id | Secret |
|--------|--------|
| `acme/1` | `zyggy-golden-test-key-acme-00001` |
| `acme/2` | `zyggy-golden-test-key-acme-00002` |

## Cases

All `schema: 1`, `tenant: acme`, LF line endings unless stated.

| Case | Style | Key | Serves |
|------|-------|-----|--------|
| `job` | canonical style | `acme/1` | the §4 example: typed parse, canonical bytes, signature, round trip, every tamper theory (AC-1..5, AC-7..9) |
| `report` | canonical style | `acme/1` | `status: failed` + `reason: timeout`, every optional metric incl. `num_turns`, `files_changed`, `diff_ref`, `in_reply_to` = the job id (AC-2..5) |
| `context` | canonical style | `acme/2` | `scope: project:calizr`; the second key proves rotation (AC-13) |
| `job-noncanonical` | by hand, **CRLF** front matter, unsorted | `acme/1` | sorting, block-to-flow sequence, `worktree: "true"` emitted plain, `deadline` with fraction and offset kept as text, the quoting ladder (`'a: b'`, `''`, `"it's: here"`), `x_null: null`, nested `x_meta` with a block sequence of mappings; unknown fields preserved and signed (AC-6) |
| `context-crlf-body` | canonical style | `acme/1` | CRLF body, a body line `---`, no final newline (AC-19) |
| `item-bus` | canonical style | `acme/1` | deliverable 41: `type: item`, `via: bus`, `home-laptop` → `central`, project `calizr`, slug `staging-restore-notes`; the body is the 68-byte text item of the `archive/` section below as 76-column base64 (two lines) (spec 41 AC-5) |
| `item-bus-png` | canonical style | `acme/1` | deliverable 41: `via: bus`, the 65-byte 1×1 PNG (`ImageBytes.Png(1, 1)`), slug `roof-photo`, source `roof.png` (AC-5) |
| `item-onedrive` | canonical style | `acme/1` | deliverable 41: `via: onedrive`, `drive_name: staging-restore-notes.txt` (a Markdown/text item is stored as `.txt`, plan 41 A1), empty body, the text item's size and SHA-256 (AC-5, AC-6) |
| `status` | canonical style | `acme/1` | deliverable 18: `type: status`, `home-laptop` → `central`, every field of `detail: full` (`branch`, `head`, `dirty`, `spec`, `step`), empty body (spec 18 AC-1); produced like the `item-*` cases, the file ending with the closing `---\n` |
| `question` | canonical style | `acme/1` | deliverable 18: `type: question`, `home-laptop` → `central`, asked from a session, two `options` (a flow sequence), `default`; the body is the question (spec 18 AC-1); produced like the `item-*` cases |
| `decision` | canonical style | `acme/1` | deliverable 18: `type: decision`, `central` → `home-laptop`, `in_reply_to` = the `question` case's id, `kind: answer`, `basis: verified`, `mandate`, `step`, two `evidence` items (an envelope id and a commit sha), `undo`; the body says what and why (spec 18 AC-1); produced like the `item-*` cases |
| `job-branch` | canonical style | `acme/1` | deliverable 53: the optional job fields `branch: feature/12-cart` and `description` (plain), `worktree: true`, project `shop`; the factory output for the same fields equals this file (spec 53 AC-1) |
| `job-branch-only` | canonical style | `acme/1` | deliverable 53: `branch` only, mixed case and every allowed character class (`Feature/Cart-Totals_v2.1`) (AC-1) |
| `job-description-quoted` | canonical style | `acme/1` | deliverable 53: `description` only, with `: `, ` #`, a leading `-` and both quote characters; plain and single quotes are excluded (a `'` in the text), so it is double-quoted with `\"`, as `job-noncanonical`'s `x_quote` (AC-1) |
| `mandate` | canonical style | `acme/1` | deliverable 18: `type: mandate`, `central` → `home-laptop`, every field written (`project`, `goal`, `spec` + `spec_commit`, one `branches` item, three `allowed_tools`, the three caps, `expires` three days after `created`, `grants: [accept]`, `sessions: false`), empty body (spec 18 AC-1); produced like the `item-*` cases |
| `job-mandate` | canonical style | `acme/1` | deliverable 18: a job carrying `mandate` (the `mandate` case's id), `step` and `base`, `worktree: true`, no `deliver` (the default `run` is never written); produced like the `item-*` cases |
| `report-mandate` | canonical style | `acme/1` | deliverable 18: a `done` report on the `job-mandate` case carrying its `mandate` and `step`, so the job still counts under its mandate once its file is gone; produced like the `item-*` cases |
| `report-usage` | canonical style | `acme/1` | spec 60: a `done` report with `num_turns: 57`, `max_turns: 60` and the four token counts (`input_tokens`, `output_tokens`, `cache_write_tokens`, `cache_read_tokens`); the factory output for the same fields equals this file (AC-4). Produced like the `item-*` cases, the `sed` and `openssl` steps done by a throwaway .NET file-based script (first line and `sig:` line dropped, `HMACSHA256` under `acme/1`), never by `Zyggy.Core` |
| `report-timeout-usage` | canonical style | `acme/1` | spec 70 slice 1: a `timeout` report of a run without a result line, carrying the node's four token sums and `num_turns: 2`, no `cost_usd`, the body's second line the usage line (AC-1); the factory output for the same fields equals this file. Produced like `report-usage` by a throwaway .NET file-based script that first reproduced `report-usage`'s signature |
| `job-model` | canonical style | `acme/1` | spec 50: a job with `model: claude-opus-5-5` and `job_type: implementation`, `worktree: true`, project `shop`; the factory output for the same fields equals this file (AC-1). Produced like `report-usage` (the script first reproduced `job-branch` and `report-usage` byte for byte) |
| `report-model` | canonical style | `acme/1` | spec 50: a `done` report on the `job-model` case with the `model` that ran and the copied `job_type`; the factory output equals this file (AC-6). Produced like `job-model` |
| `job-attach` | canonical style | `acme/1` | spec 62 slice 8: a model job to `home-laptop` with `file_name: brief.txt` and the `file_sha256` of the 43 bytes `Notes for the cart feature.\nTotals in EUR.\n`, `worktree: false`, project `shop`; the factory output for the same fields equals this file (AC-21). Produced like `report-usage` by a throwaway .NET file-based script that first reproduced `job-model` byte for byte |
| `job-project-add` | canonical style | `acme/1` | spec 62 slice 10: a `kind: project_add` job to `home-laptop`, `project: shop` (the name the new project will have), `clone_url: https://git.example.test/alice/shop.git`, no `dev_root`, `worktree: false`; the factory output for the same fields equals this file (AC-22). The `.canonical` written by hand; the `.sig` and `.md` by a throwaway Node script (`HMACSHA256` under `acme/1`, the `sig:` line put in its sorted place) that first reproduced `job-attach` byte for byte, never by `Zyggy.Core` |
| `job-project-add-root` | canonical style | `acme/1` | spec 62 slice 10: the `job-project-add` case with `dev_root: /home/alice/src`; produced the same way (AC-22) |
| `job-problem` | canonical style | `acme/1` | deliverable 48: `kind: problem`, `worktree: true`, `agent`, `description` (the title), the six-rule work tool set as `allowed_tools`, `timeout_minutes` and `max_turns`, project `shop`; the factory output for the same fields equals this file (spec 48 AC-12). Written by hand with `sig: PLACEHOLDER`; the `sed` and `openssl` steps done by a throwaway Node script (first line and `sig:` line dropped, `HMAC-SHA256` under `acme/1`, placeholder replaced), never by `Zyggy.Core` |
| `withdrawal` | canonical style | `acme/1` | spec 61: `type: withdrawal`, `central` → `home-laptop`, `in_reply_to` = the `job` case's id, the body one `--why` line; the factory output for the same fields equals this file (AC-12). Written by hand with `sig: PLACEHOLDER`; the `sed` and `openssl` steps done by a throwaway .NET file-based script (first line and `sig:` line dropped, `HMACSHA256` under `acme/1`, placeholder replaced), never by `Zyggy.Core` |

## How the oracle files are produced — never by the code under test

1. Write `<case>.md` by hand, leaving the `sig:` line for step 4.
2. Derive `<case>.canonical` **by hand** from §4 "Canonical form, normative details". For a canonical-style `.md` this is exactly the file minus its first line and minus its `sig:` line; produce it with a byte-preserving tool (`sed '1d;/^sig: /d'` on Linux, `[System.IO.File]::ReadAllBytes`/`WriteAllBytes` in PowerShell), never with an editor that may add a BOM, a final newline or CRLF. `job-noncanonical.canonical` is re-derived rule by rule.
3. Compute the digest with openssl (on Windows, `openssl` from Git for Windows):

   ```sh
   openssl dgst -sha256 -hmac 'zyggy-golden-test-key-acme-00001' job.canonical | awk '{printf "%s", $2}' > job.sig
   ```

   `context` uses `zyggy-golden-test-key-acme-00002`. Check: each `.sig` is 64 bytes.
4. Write `sig: hmac-sha256:<those 64 hex chars>` into `<case>.md`, in its sorted position for canonical-style cases.

The three `item-*` cases (deliverable 41) were produced the same way, in Git Bash, never by the code under test:

- the text item: `printf 'Quote for the Zyggy roof repair.\nTotal 1 234,00 EUR, valid 30 days.\n'` → 68 bytes (`wc -c`), SHA-256
  `c5f2cab5d3b4d46c44bee6f1ee037d471c419b739908f4a05251745fb4794f88` (`sha256sum`);
- the PNG: `printf '\x89PNG\r\n\x1a\n\x00\x00\x00\x0dIHDR\x00\x00\x00\x01\x00\x00\x00\x01\x08\x02'` followed by 39 zero bytes
  (`head -c 39 /dev/zero`) → 65 bytes, SHA-256 `3d85b2401c937238f9494e713afe3fdb723c038906f1bde9705b781336e27ab3`;
- the bus bodies with GNU `base64 -w 76 <file>` (lines of 76, the last shorter, each ended by `\n`, the final newline included);
  `item-onedrive` has no body (the file ends with the closing `---\n`);
- the front matter written in sorted key order with `sig: PLACEHOLDER`, then `sed '1d;/^sig: /d' <case>.md > <case>.canonical`,
  `openssl dgst -sha256 -hmac 'zyggy-golden-test-key-acme-00001' <case>.canonical | awk '{printf "%s", $2}' > <case>.sig`, and the
  placeholder replaced by `hmac-sha256:<that digest>` with `sed -i`.

`EnvelopeParserGoldenTests.ItemGolden_OneByteOrFieldChangedAfterSigning_InvalidSignature` swaps the first body character `U` → `V`
(decoded `Quote` → `Uuote`, still 68 bytes) together with the hand-computed digest
`9f21e3a595dcaa1a4e89d7006d10073d5099025827f05a1b84ac475028621650` (`sha256sum`), so only the signature catches it.
`ExistingGoldens_Unchanged` pins the `sha256sum` of every `job*`, `report*` and `context*` file as it was before deliverable 41.

Pasting `Zyggy.Core` output into a `.canonical` or `.sig` file is forbidden: that would make the code its own oracle. If a golden test is red, the only admissible fixture fix is a hand re-derivation against §4, recorded at the plan's human gate with the rule that was misapplied.

## Rules

- `tests/golden/**` is marked `-text` in `.gitattributes` and is excluded from line-ending and whitespace normalisation in `.editorconfig`: these bytes are a protocol. Never let an editor touch them.
- The files are copied to the test output under `golden/` by the `None` item in `tests/Zyggy.Core.Tests/Zyggy.Core.Tests.csproj` and enumerated by a `[Theory]` + `[MemberData]` over `golden/*.md`.
- Any change to canonicalisation or to an envelope field starts with a **new case added in RED**.
- A YamlDotNet upgrade that changes emission turns the golden theory red by design: that is a protocol decision, never a silent fixture fix.

## `digest/` — memory digest oracles (deliverable 28)

- `digest/27/` — **byte copies** of `zyggy-core` at `e0b8290`: `tests/fixtures/memory/acme/alice/**` → `27/memory/acme/alice/`, `tests/fixtures/memory-oversize/acme/alice/**` → `27/memory-oversize/acme/alice/`, `tests/expected/digest-{identity,daily,index}.txt` → `27/expected/`. They are 27's bats oracles (generated by the shell hook at `ZYGGY_NOW=2026-09-30T10:00:00Z`); `zyggy memory digest identity|daily` must reproduce `digest-identity.txt` and `digest-daily.txt` byte for byte. Re-copy them only from a newer `zyggy-core` commit, with a byte-preserving tool, and name the commit here.
- `digest/sided/acme/alice/**` — a **hand-written** two-sided fixture (`private/`, `business/`, a category without `_index.md`, an `_notes.md` non-memory file, a file without front matter, and `inbox/`, `daily/`, `auto/`, `.dream/`, `profile.md` that the index must skip).
- `digest/sided/expected-index.txt` — **derived by hand** from the AC-28 format over that fixture: `agents.md` body, one `- <side>/<category>/ — <description> (<n> files)` line per category (private before business, categories ordinal), then one line per memory file ordered by `updated` descending, then path; a missing description is `(no description)`. If its test is red, fix the code or re-derive this file by hand and record why; never paste the code's output.

## `secret-patterns/` — the 27 secret patterns and their samples (deliverable 28)

**Byte copies** of `zyggy-core` at `e0b8290`: `.claude/hooks/secret-patterns.txt`, `tests/fixtures/secret-samples.txt` (`name<TAB>text`; each must match exactly that pattern first) and `tests/fixtures/benign-samples.txt` (must match none). `SecretPatternsTests` applies them through `SecretPatterns`, which the dream checks use; Central reads the live file from the template (`ZYGGY_SECRET_PATTERNS`). Re-copy only from a newer `zyggy-core` commit and name it here.

## `memory/remember/` — the `remember` oracle (deliverable 33)

`inbox-after-remember.md` is a **byte copy** of `zyggy-core` `tests/expected/inbox-after-remember.md` at `f6010c9` (the five AC-27 variants of `remember.bats`, produced by `remember.sh` at `ZYGGY_NOW=2026-09-30T10:00:00Z`, `Europe/Brussels`). `RememberVerbTests` must reproduce it byte for byte: the dream hashes these lines into its ledger. Re-copy only from a newer `zyggy-core` commit and name it here.

## `m365/` — the Microsoft 365 oracles (deliverable 33)

**Byte copies** of `zyggy-core` at `5201115`, never produced by the code under test:

- `m365/fixtures/**` ← `tests/fixtures/m365/**`, every file except the bats stubs `*.sh` (fact inputs, hook JSON, model results, tool lists).
- `m365/graph/**` ← `tests/fixtures/graph/**` (the Graph and login responses the shell tests replay).
- `m365/expected/**` ← `tests/expected/m365-*` (the shell's outputs: fact files, check output, journal lines, receipts).

The `m365.bats` cases they serve were run at `ZYGGY_NOW=2026-09-30T10:00:00Z`, `Europe/Brussels`. Re-copy only from a newer `zyggy-core` commit, with a byte-preserving tool, and name the commit here.

## `m365/tools/` and `m365/run-lists/` — the tool partition and the run lists (deliverable 33, Step 13)

- `m365/tools/{enabled,excluded}.txt` are byte copies of `zyggy-core` `tests/fixtures/m365/{enabled,excluded}-tools.txt` at `5201115`; `actions.txt`, `auth.txt` and `server-version.txt` are written by hand from `ZY_M365_ACTION_TOOLS`, `ZY_M365_AUTH_TOOLS` and the pinned version in `m365-lib.sh`. These five files are also what the template ships as `.claude/skills/m365/tools/` (Step 19); the binary holds no copy (owner decision 8).
- `m365/run-lists/{brief,mail-backfill,files-backfill}-{allow,deny}.txt` are derived by a shell script from those tool files with `m365-lib.sh`'s rules, each script rule replaced by its verb (`state.sh` → `Bash(zyggy m365 state *)`, `facts.sh`, `parse.sh` likewise; the common deny's `graph.sh` rule → the seven `Bash(zyggy m365 auth-header*)`, `token-test*`, `cert-init*`, `mcp-server*`, `brief*`, `mail-backfill*`, `files-backfill*` rules). The mail backfill's three read tools are taken in the enabled list's order (the binary picks them by the `list-/get-shared-mailbox-` prefix instead of a hard-coded list). Never produced by the code under test.

## `brief/` — the printed brief (deliverable 35, Step 2)

Hand-derived from spec 35's Contracts ("Rendered brief", the page markers, AC-12, AC-56..AC-58, AC-67), never produced by the code under test:

- `brief-weekday.md` is a complete brief file as the renderer writes it (fictional people, `*.example` names), with the two page markers: a line the page cap dropped carries the prefix `<!--page:drop-->`, a "… and <n> more" count line the prefix `<!--page:count-->`.
- `show-weekday.txt` is the exact stdout of `zyggy brief show` for it on 2026-10-06 (page view: dropped lines removed, count prefixes stripped; the sidecar's `generated` 2026-10-06T04:31:00Z; the watermark 2026-10-05T04:30:00Z); `show-weekday-full.txt` the stdout of `show --full` (count lines removed, dropped lines kept).
- `show-failure.txt` (no brief, 07:00 or later, a failed `brief.jsonl` row and two earlier briefs not shown) and `show-not-ready.txt` (no brief, before 07:00).

## `m365/graph/brief/` and `brief/mail-input.json` — the brief's pre-pass (deliverable 35, Step 4)

Hand-written Graph answers (tenant `acme`, user `alice`, fictional senders at `example.org`) for the three brief reads of spec 35
Step 4: `inbox-since.json` (four new Inbox mails), `sent-since.json` + `sent-since-page2.json` (Sent Items markers, one `@odata.nextLink`
under the mailbox), `message-in-drafts.json` / `message-in-drafts-unanswered.json` / `message-in-inbox.json` (where an earlier reply
draft is now). Their routes are appended to `routes.tsv`. `brief/mail-input.json` is the exact `mail.json` the pre-pass writes for
them on 2026-10-06 in Europe/Brussels (+02:00), derived by hand from the contract: names only, local `HH:MM`, `answered` = the first
later sent mail of the conversation.

## `brief/mail-output-10.json`, `brief-10-noideas.md`, `brief-10-noideas.json` — the validated brief (deliverable 35, Step 5)

`mail-output-10.json` is a hand-written answer of the mail run (ten classed mails: one urgent invoice with an amount read, a reply to
send, a reply to an already-answered mail, two "other" mails, a statement with 0.00 due, a quote to delete, a summary carrying a link,
a renewal notice the model called "other" with a pay action, and three files). `brief-10-noideas.md` and `brief-10-noideas.json` are
the brief and its item list hand-derived from spec 35's Contracts ("Rendered brief", the validator rules AC-14..AC-19, AC-21, AC-28,
AC-64..AC-66, the Z numbering AC-17) for the pre-pass scenario in `tests/Zyggy.Core.Tests/Brief/BriefScenario.cs` (an eleventh mail the
model omitted, one discard item; Europe/Brussels +02:00). The 40- and 80-mail cases are generated in the tests and checked structurally
(caps, shortening order, markers, no urgent line dropped), not against a golden. Never produced by the code under test.

## `m365/fixtures/mail-output-ok.json`, `m365/expected/{journal-weekday.txt,brief-jsonl-weekday.json}`, `m365/graph/brief/{message-reply-d12,message-in-inbox-m13,inbox-since-80}.json` — the brief run (deliverable 35, Steps 6–7)

`mail-output-ok.json` is the mail run's answer for the stub's Inbox m10..m13 as the fake model gives it (m10 urgent with an amount and a
`pay` item, m11 answered, m12 a `send` of the reply Draft d12, m13 a `move` to Archive, one file tied to m12), hand-written in the
schema. `journal-weekday.txt` and `brief-jsonl-weekday.json` are the journal line and the `brief.jsonl` row that run produces on
2026-10-06 08:30Z; the row's fields follow spec 35's Contracts (`mode`, `z`, `you`, `ideas`, `z_dropped`, the `ideas_*` fields,
`counts`, `page_exceeded`). `message-reply-d12.json` and `message-in-inbox-m13.json` are the Graph answers for the two Z targets'
locations (routes appended to `routes.tsv`). `inbox-since-80.json` holds 80 Inbox mails m20..m99 for the page-cap case (five urgent,
sixty important, fifteen other as the fake classes them in `tools/fake-claude/scenarios/m365-brief-mail-80.jsonl`); it is used through
a per-test route override, never by default.

## `m365/parse/insurer-statement.txt` and `insurer-statement.expected.txt` — number redaction in parsed text (deliverable 35, Step 8)

A hand-written, synthetic MarkItDown-style text of an insurer statement (fictional policyholder, the IBAN and card number of
`secret-patterns/secret-samples.txt`) and the bytes `zyggy m365 parse` must print for it, derived by hand from spec 35 AC-30: a line
where only the number-shaped patterns (`iban`, `card-number`) match keeps its text with the token run replaced by
`[redacted: <name>]`; the line that also carries a `token=` assignment still matches after redaction and is withheld whole, named by the
first pattern in file order. Never produced by the code under test.

## `brief/ideas-*.txt|json`, `brief/brief-10-ideas.md`, `brief/brief-weekend.md` — the ideas run (deliverable 35, Step 10)

Hand-derived from spec 35 AC-32..AC-35 and AC-39, never produced by the code under test. `ideas-args.txt` is the ideas run's argument
vector, one argument per line, with the placeholders `<principal>` (the principal directory as given to `--add-dir`), `<principal-rule>`
(the same path in a rule: `/` separators, no leading slash after the rule's `//`), `<schema>` and `<prompt>` (the embedded files)
substituted by the test. `ideas-input-weekday.txt` is the stdin for a Tuesday with three history rows and one area shown in the last six
days. `ideas-output-ok.json` is a model answer with three suggestions: one client idea and one family idea whose basis lines occur in the
test's memory tree, and one career idea with an invented basis (dropped). `brief-10-ideas.md` is `brief-10-noideas.md` with the two kept
ideas rendered; `brief-weekend.md` is the weekend brief with the family idea only.

## `brief/items-sidecar.json`, `m365/graph/brief/message-in-{archive,deleteditems}.json` — acting on the brief (deliverable 35, Step 12)

A hand-written item list (spec 35 Contracts "Files") with one item of every kind and every status the stubbed Graph can give: Z1 a reply
to send (its draft d12 still in Drafts), Z2 a move (m13 in the Inbox), Z3 an old reply draft to discard (d5 in Drafts), Z4 a mail filed by
hand (m20 in Archive), Z5 a mail deleted by hand (m21 in Deleted Items), Z6 a mail gone for good (d7 answers 404), Z7 the "file the
other mails" item over m13, d4 and m20; and two ideas. The two message fixtures answer the location reads for m20 and m21; their routes
are appended to `routes.tsv`.

## `linkedin/` — LinkedIn presence on Central (deliverable 36)

Hand-written from spec 36's Contracts, never produced by the code under test; every value is synthetic (no real LinkedIn id, member or
token). `linkedin.json` is the fixture instance file with only the required keys and `actions.enabled` (every other key takes its code
default; the client id is alphanumeric because the instance rule is `^[A-Za-z0-9]{1,64}$`). `auth-start-url.txt` is the one line
`zyggy linkedin auth start` prints for it, with `<state>` in place of the fresh random state. `token.json` is the shape of the token file
`auth finish` writes (compact, no trailing newline, timestamps in UTC with `Z`; `scope` as LinkedIn returns it, comma-separated).

Publishing (deliverable 36, Step 5): `post-request.json` is the exact `POST /rest/posts` body (spec 36 AC-2) for the text
`Agents (part 1) [draft] {v2} <b> a|b @name *bold* _it_ ~x~ back\slash #dotnet # not` + `\n` + `Second line 🚀` + `\n` + `Third`: keys in the
contract's order, every reserved `little` character escaped, `#dotnet` kept as a hashtag, `# not` escaped, compact JSON with
non-ASCII kept except characters outside the BMP, which JSON writes as a `\uXXXX` surrogate pair (System.Text.Json always does).
`little/cases.tsv` is one input → commentary case per escaping rule (AC-14). `inbox-linkedin.md` is the new inbox file after one published
post. `http/post-*` are LinkedIn's answers: the 201's `x-restli-id` header, and the 400/422/426/429 bodies as the Posts API documents them.

Unattended runs (deliverable 36, Steps 9–10): `m365/fixtures/mcp-with-linkedin.json` is a checkout `.mcp.json` naming the `m365` server
(the template's HTTP entry) and the `linkedin` stdio server; `m365/run-mcp.json` is the m365-only file a brief or backfill writes from it
(two-space indent, `\n`, final newline). The three `m365/run-lists/*-deny.txt` lists and `brief/ideas-args.txt` end their common part
with `mcp__linkedin__*` and `Bash(zyggy linkedin *)` (spec 36 AC-8).

## `archive/` — the project archive (deliverable 37, Step 4)

Hand-derived from spec 37's Contracts ("Sidecar format", "Index line", AC-15), never produced by the code under test. Fixed inputs,
all at the local date 2026-09-30 (`ZYGGY_NOW=2026-09-30T10:00:00Z`, `Europe/Brussels`), project `zyggy`:

- the text item is the 68 UTF-8 bytes `Quote for the Zyggy roof repair.\nTotal 1 234,00 EUR, valid 30 days.\n` (`wc -c`), SHA-256
  `c5f2cab5d3b4d46c44bee6f1ee037d471c419b739908f4a05251745fb4794f88` (`sha256sum`), source `quote.txt`, name `Quote 2026`,
  description `Roof repair quote`, slug `quote-2026` → `sidecar-text.md`;
- the PNG item is the 65 bytes `ImageBytes.Png(2, 2)` of the LinkedIn tests, materialised with `printf` (signature, IHDR length 13,
  2×2, depth 8, colour type 2, zero padding), SHA-256 `6ebc44920b939cfbce21e4ec5710357c44156b9afad130783806a4983a53b8af`, source
  `roof.png`, name `Roof photo`, description `Photo of the roof damage` → `sidecar-png.md`;
- the PDF item is the 45 bytes `%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n`, SHA-256
  `5a838678058f6de375e8635b5f2fea47a4e5f07cb1a882a44b10f39abc6f34ff`, source `invoice.pdf`, name `Roof invoice`, description
  `Invoice for the roof repair` → `sidecar-pdf.md`.

The sidecar key order follows `MemoryFileWriter` (`name`, `description`, `updated`, then the six archive keys — plan assumption A1).
`inbox-after-archive.md` is `inbox/remember-2026-09-30.md` after one `add` of the text item and one `remove` of it, in the exact bytes
`memory remember --scope project:zyggy -- "<fact>"` writes (front matter of `remember.sh`; the dash of the index line is U+2014).
`commit-message-add.txt` and `commit-message-remove.txt` are the two commit messages (subject, body, trailer `Zyggy-Tool: memory archive`).
`list-text.txt` and `list.json` are `archive list` and `archive list --json` (Step 6) over a fixed three-row tree: the text item with
`sidecar-text.md` (named by a `[stated]` line in `business/areas/zyggy.md` → `indexed`), the PNG as `roof-photo.png` with
`sidecar-png.md` (`unindexed`), and `sidecar-pdf.md` alone as `roof-invoice.md` (`orphan`: type and size `-` / null, the item being
absent). Rows in ordinal path order, two spaces between columns, sizes as the index line prints them (`68 B`, `65 B`); JSON keys in the
order `item`, `sidecar`, `project`, `slug`, `media_type`, `size_bytes`, `name`, `description`, `archived`, `state` (plan assumption A5),
two-space indent, LF, final newline.

## `office/` and `archive/sidecar-{docx,xlsx,pptx}.md` — Office formats in the archive (deliverable 39, Steps 1–2)

`office/` holds seven **hand-built, metadata-free** packages (no `docProps/*`, no author, no real text; stored entries, DOS timestamp
1980-01-01; `binary` in `.gitattributes`), produced once by a throwaway script and committed as bytes. Lengths (`wc -c`) and SHA-256
(`sha256sum`), never from the code under test:

| File | What it is | Bytes | SHA-256 |
|------|-----------|-------|---------|
| `sample.docx` | `[Content_Types].xml` with the `wordprocessingml.document.main+xml` override, `_rels/.rels`, `word/document.xml` ("Sample document") | 1289 | `fa0d4998a5b647d23edf5ec41eaa6a1192341017c46d5f465a4208fc5345e0ca` |
| `sample.xlsx` | the `spreadsheetml.sheet.main+xml` override, `xl/workbook.xml`, its `.rels`, `xl/worksheets/sheet1.xml` (one inline cell) | 2262 | `3c6625560fa0b5b60c3c704353460a841f34938af9701bc423f4ac0cb1ffa2f9` |
| `sample.pptx` | the `presentationml.presentation.main+xml` override, `_rels/.rels`, `ppt/presentation.xml` (no slide) | 1335 | `aa100f3a2150a877f29c06db427e70bd53e65759d9e80c1e493bd90a7a4e25b5` |
| `sample.docm` | the docx with the `ms-word.document.macroEnabled.main+xml` main type and a 16-byte `word/vbaProject.bin` (`ms-office.vbaProject`) | 1487 | `5e64e64ac1518e562132eeadf956fe92a06d2e729e106857a71f0a0d64b49352` |
| `sample.doc` | a 512-byte OLE compound-file header (sector shift 9, first directory sector 0) + one empty 512-byte sector | 1024 | `55c3aab7fe2f94de31678429a6b861f7fafe73506ad049879f27574bc2847617` |
| `sample.odt` | a ZIP whose first entry is `mimetype` = `application/vnd.oasis.opendocument.text`, then `content.xml` and `META-INF/manifest.xml` | 625 | `64f7e7402c14f8228498302c6c84516a0ace663485aea5fce31de019990e0196` |
| `plain.zip` | one `readme.txt` entry (`Just a zip.`) | 130 | `f3f752371d88bf6ca6f794beb188d85d4ca323795da60801b8788dd4268da7a5` |

`archive/sidecar-docx.md`, `sidecar-xlsx.md` and `sidecar-pptx.md` are hand-derived from spec 39's Contracts ("Sidecar", the 37 key set
and order, `media_type` = the IANA wire string) for the three accepted samples at the local date 2026-09-30, project `zyggy`: docx →
name `Roof offer`, slug `roof-offer`, description `Contractor offer for the roof repair`, source `sample.docx`; xlsx → `Roof budget` /
`roof-budget` / `Cost lines for the roof repair`; pptx → `Roof pitch` / `roof-pitch` / `Slides shown to the contractor`. The sizes and
digests are the table's. The index line of each carries the short label (owner decision OQ-4 (b)): `Word document`, `Excel workbook`,
`PowerPoint deck`, with the size as the line prints it (`1.3 KB`, `2.2 KB`, `1.3 KB`).

`archive/offload/sidecar-docx-offloaded.md` (plan 39 Step 5, assumption A9) is `sidecar-docx.md` with `updated` set to 2026-10-01 and the five 38 offload keys appended (drive item `01ITEMOFFER`, `Zyggy/archive/zyggy/roof-offer.docx`, the fixture web URL, and the docx's QuickXorHash `KUrXgAMRB/tsuE7mg8tmakHsOVo=` from the new `docx-item` row of `quickxor-vectors.tsv`); derived by hand, never from the code under test.

`registry/home-laptop.yaml` and `registry/central.yaml` (plan 14 Step 1, assumption A9) are the canonical registry files of founding
spec §4 "Registry file" as amended by A14-1: the §4 example's content for `home-laptop` (tenant `acme`, `health: green`, the work hours
of the `node.json` example) and the minimum for `central` (no `health`, no `work_hours`, `projects: []`). They are the output of the one
emitter (`FrontMatterEmitter`) and are never regenerated by hand; the emitter writes `from: 08:00` and `to: 19:00` plain where the §4
example quotes them, and the files follow the emitter.
