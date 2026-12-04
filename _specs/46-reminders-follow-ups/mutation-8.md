# Mutation check: 8

<!-- Written by scripts/mutation-check.mjs and committed with the slice. For each survivor the build writes the classification
     ('equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve) and one line why;
     the classifications are kept when the check runs again. -->

mutation: score 90.4% (killed 339, survived 36, no coverage 0, timeout 1)
outside the slice: 1797 (not scored)

- Base: `2829de7`
- Threshold: 80%
- Report: `artifacts/mutation/8/` (not committed)
- Run on the unit test project with the slice's tests: `--test-project tests/Zyggy.Core.Tests/Zyggy.Core.Tests.csproj --test-filter "FullyQualifiedName~FollowUp|FullyQualifiedName~Remind|FullyQualifiedName~NodeConfigurationReader"` (the default run over both test projects passed the 10-minute background limit and was stopped).

## Files mutated

<!-- Only the lines the slice added or modified are mutated and scored; a survivor outside them is never a reason to add a test. -->

- `src/Zyggy.Core/Configuration/FollowUpSettings.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Configuration/NodeConfiguration.cs` lines 81-83
- `src/Zyggy.Core/Configuration/NodeConfigurationReader.cs` lines 240, 272, 716-758
- `src/Zyggy.Core/M365/Graph/GraphModels.cs` lines 110-115
- `src/Zyggy.Core/M365/Graph/GraphReader.cs` lines 46-57, 384-420
- `src/Zyggy.Core/M365/LogVerb.cs` lines 2, 16-18, 35-36, 51-56
- `src/Zyggy.Core/Reminders/FollowUp.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Reminders/FollowUpCapture.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Reminders/FollowUpStore.cs` (whole file, new in the slice)
- `src/Zyggy.Core/Reminders/ReminderDueNotices.cs` lines 89, 92-95
- `src/Zyggy.Core/Reminders/ReminderPaths.cs` lines 24-26
- `src/Zyggy.Core/Reminders/ReminderStore.cs` lines 51-58, 60, 71, 74

## Survivors

| Mutant | Status | Classification | Why |
|---|---|---|---|
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:388 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context exists in the Node host, the CLI or the tests, so the continuation runs the same way. |
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:395 Logical mutation` | survived | accepted | `&&` → `\|\|` in the recipients guard only differs when Graph returns `toRecipients`/`ccRecipients` as something other than an array, which Graph's message resource never does; an absent property (tested) behaves the same. |
| `src/Zyggy.Core/M365/Graph/GraphReader.cs:412 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/M365/LogVerb.cs:52 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/M365/LogVerb.cs:54 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:59 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:64 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:65 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:73 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:92 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:108 Bitwise mutation` | survived | accepted | `AssumeUniversal \| AdjustToUniversal` → `&` only changes the parse of a time without an offset; Graph always returns `sentDateTime`/`receivedDateTime` in UTC with `Z`, and CI runs in UTC, so no reliable test can observe it. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:115 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:123 String mutation` | survived | accepted | The log line's text; the tests assert one error per streak and the store untouched, not log text (tests.md: never assert on log text as the only evidence). |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:140 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:151 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:197 Conditional (false) mutation` | survived | equivalent | Past the window the early/hourly path yields `floor(hours) ≥ bounceWindowHours` (whole hours); a still-watching follow-up was last checked before the window's end, so the check is due either way. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:197 Equality mutation` | survived | equivalent | `>=` → `>` at exactly the window's end: the hourly point then equals the window (whole hours), the same check time. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:199 Linq method mutation (Append() to Prepend())` | survived | equivalent | The sequence is reduced with `Max()`; the order of its elements cannot change the result. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:207 Equality mutation` | survived | accepted | `<= bounceWindow` → `<` only differs for another mail sent exactly `bounceWindowHours` apart to the second; the inside and outside cases are tested (`Run_NdrSubjectNamesTwoMails_NeitherBounced`, `Run_SameSubjectSentDaysBefore_BouncedBySubject`). |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:229 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:238 Equality mutation` | survived | equivalent | `changes.Count > 0` → `>= 0` rewrites the store with the same items on a run without changes: identical bytes through the same serializer. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:248 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:263 Logical mutation` | survived | accepted | `&&` → `\|\|` sends an empty `ZYGGY_TIMEZONE` to the zone lookup, which refuses it: the run is still skipped and logged once (tested); only the log text differs. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:266 String mutation` | survived | accepted | The log line's text; the tests assert the skip and one error, not log text. |
| `src/Zyggy.Core/Reminders/FollowUpBounceCheck.cs:276 String mutation` | survived | accepted | The log line's text; the tests assert the skip and one error, not log text. |
| `src/Zyggy.Core/Reminders/FollowUpCapture.cs:25 Statement mutation` | survived | accepted | Null guard on an internal method; its only caller (`LogVerb`) never passes null. |
| `src/Zyggy.Core/Reminders/FollowUpCapture.cs:26 Statement mutation` | survived | accepted | Null guard on an internal method; its only caller never passes null. |
| `src/Zyggy.Core/Reminders/FollowUpCapture.cs:35 Boolean mutation` | survived | equivalent | `ConfigureAwait(false)` → `true`: no synchronization context. |
| `src/Zyggy.Core/Reminders/FollowUpCapture.cs:75 Logical mutation` | survived | accepted | `&&` → `\|\|` only differs for a `session_id` that is present but not a string; Claude Code's hook JSON always sends a string (an absent one is tested). |
| `src/Zyggy.Core/Reminders/FollowUpStore.cs:27 Statement mutation` | survived | accepted | Null guard; every caller passes the paths it built. |
| `src/Zyggy.Core/Reminders/FollowUpStore.cs:39 Block removal mutation` | survived | equivalent | Emptying the catch block that returns `null` leaves Stryker's default return, `null`: the same result. |
| `src/Zyggy.Core/Reminders/FollowUpStore.cs:48 Statement mutation` | survived | accepted | Null guard; every caller passes non-null arguments. |
| `src/Zyggy.Core/Reminders/FollowUpStore.cs:49 Statement mutation` | survived | accepted | Null guard; every caller passes non-null arguments. |
| `src/Zyggy.Core/Reminders/FollowUpStore.cs:56 Statement mutation` | survived | accepted | Null guard; every caller passes non-null arguments. |
| `src/Zyggy.Core/Reminders/ReminderStore.cs:58 Statement mutation` | survived | accepted | Null guard on the extracted `WriteWhole`; both callers pass their paths. |
| `src/Zyggy.Core/Reminders/ReminderStore.cs:60 String mutation` | survived | equivalent | The temporary file's name suffix: the file is renamed or deleted in the same call, so its name is never observable. |

The one timeout is a killed mutant in effect (the run did not end, so a test observed the change).
