# Mutation check: 10

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 85.1% (killed 222, survived 37, no coverage 2, timeout 1)
outside the slice: 888 (not scored)

- Base: `5840a6f`
- Threshold: 80%
- Report: `artifacts/mutation/10/` (not committed)
- Run on the unit test project with the slice's tests and the slice's `Zyggy.Core` files: `--test-project tests/Zyggy.Core.Tests/Zyggy.Core.Tests.csproj --test-filter "FullyQualifiedName~FollowUp|FullyQualifiedName~Remind|FullyQualifiedName~NodeConfigurationReader" --files <the six Zyggy.Core files below>`. The slice's two `Zyggy.Cli` lines (the `followup` dispatch in `RawVerbs.cs` and its `--help` entry in `CliApplication.cs`) are not mutated: `Zyggy.Core.Tests` does not reference `Zyggy.Cli` (Stryker stopped with "No project found"), and the integration test `FollowUpReplyCommandTests` runs them through the built binary.
- The first run scored 73.3%; tests were added for the uncovered and surviving behavior (bounds, error texts, empty session and time-zone variables, the lock, `node.json`'s `maxReplyDays`, list's first recipient, `--json` escaping, paging, apostrophes, the run stopping at the first failed read), and a mistyped `reply_days`/`reply_until` now makes the store unreadable like every other field.

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/M365/Graph/GraphModels.cs` lines 116-118
- `src/Zyggy.Core/M365/Graph/GraphReader.cs` lines 58-63, 427-459
- `src/Zyggy.Core/Reminders/FollowUp.cs` lines 38-44, 55-57
- `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs` lines 19-23, 101-110, 112, 158, 160-161, 171, 183-224, 240-242, 245-253, 280-281, 291-292
- `src/Zyggy.Core/Reminders/FollowUpStore.cs` lines 76-88, 121-126, 169-170, 179-180, 187-214
- `src/Zyggy.Core/Reminders/FollowUpVerb.cs` (whole file, new in the slice)

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:429 Statement mutation` | survived | accepted | Null guard on an internal read; its only caller passes a non-empty conversation id. |
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:433 Equality mutation` | survived | accepted | `< MaxSentPages` → `<=` only differs on a 50-page conversation, the same guard as `SentSinceAsync`; no conversation has that many pages. |
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:433 PostIncrementExpression to PostDecrementExpression mutation` | survived | accepted | Only an endless next-page chain reaches the page limit; every chain Graph returns ends, as the paging test shows. |
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:435 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context in the Node host, the CLI or the tests. |
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:443 String mutation` | no coverage | accepted | The sender of a message without `from` becomes another non-address text instead of empty; neither is a recipient, so no reply is counted either way. |
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:449 String mutation` | survived | accepted | `Mailbox + "/"` → `Mailbox`: differs only for a next page under another mailbox whose address starts with this one's (`alice@example.comX`); Graph's next pages stay under the requested mailbox (tested with another mailbox). |
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:451 String mutation` | survived | accepted | The failure's text, written only to the log; the test asserts the follow-up unchanged and one error, not log text. |
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:457 String mutation` | no coverage | accepted | The page-limit failure's text; reached only by an endless next-page chain (see line 433). |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:160 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:190 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:209 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:246 Equality mutation` | survived | equivalent | `watch > BounceWindow` → `>=`: when both are equal either one is the same horizon. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:247 Linq method mutation (Append() to Prepend())` | survived | equivalent | The sequence is reduced with `Max()`; the order of its elements cannot change the result. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:247 Linq method mutation (Append() to Prepend())` | survived | equivalent | The sequence is reduced with `Max()`; order is irrelevant. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:247 Linq method mutation (Append() to Prepend())` | survived | equivalent | The sequence is reduced with `Max()`; order is irrelevant. |
| `src/Zyggy.Core/Reminders/FollowUpStore.cs:79 Statement mutation` | survived | accepted | Null guard on `ToJsonLine`; its only caller passes stored items. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:57 Statement mutation` | survived | accepted | Null guard on the public verb; the CLI always passes the argument array. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:58 Statement mutation` | survived | accepted | Null guard on the public verb; the CLI always passes the console. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:65 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:72 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:77 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:82 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:89 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:92 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:95 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:100 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:107 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:114 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:119 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:171 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:179 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:204 Boolean mutation` | survived | equivalent | The `All`/`Json` flags of a `cancel` request: only `list` reads them. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:204 Boolean mutation` | survived | equivalent | The `All`/`Json` flags of a `cancel` request: only `list` reads them. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:209 Boolean mutation` | survived | equivalent | The `All`/`Json` flags of a `reply` request: only `list` reads them. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:209 Boolean mutation` | survived | equivalent | The `All`/`Json` flags of a `reply` request: only `list` reads them. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:218 Equality mutation` | survived | equivalent | `id.Length > 1` → `>= 1`: for the one extra input, `F`, parsing the empty rest fails and gives -1 either way. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:222 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:235 Logical mutation` | survived | accepted | `&&` → `\|\|` hands an empty `ZYGGY_TIMEZONE` to the zone lookup, which refuses it: still exit 3 with the same line (tested with an empty value). |
| `src/Zyggy.Core/Reminders/FollowUpVerb.cs:246 Block removal mutation` | survived | equivalent | Emptying the catch block that returns `null` leaves the method's fall-through `null`: the same result. |

The one timeout is a killed mutant in effect (the run did not end, so a test observed the change).
