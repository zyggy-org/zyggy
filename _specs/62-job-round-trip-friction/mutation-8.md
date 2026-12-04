# Mutation check: 8

<!-- Committed with the slice. 'equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve. -->

mutation: not established by the script — the same tooling failure as slices 1 to 7; 13 of 14 hand mutants killed, 1 accepted

- Base: `66f02af`
- Threshold: 80%
- Report: none

## Validity (job 01M8HWBN0WZHDJXKSG6H4CTCFS, 2026-11-28)

- `node scripts/mutation-check.mjs --slice 8 --base 66f02af` exits 2 at once (`name the feature whose spec the slice builds: --feature <FeatureName> (_specs/<FeatureName>/spec.md must exist)`): the spec is the single file `_specs/62-job-round-trip-friction.md`. Slices 1 and 2 recorded that Stryker.NET, given a temporary pointer, then fails its initial test run; the run was not repeated, and fixing the tooling is outside this slice.
- Instead, each changed production line was mutated by hand, in four batches. In each batch every mutant had its own expected killing test. The slice's unit classes (`JobAttachmentEnvelopeTests`, `JobAttachmentSubmitterTests`, `NodeConfigurationReaderTests` rows `Read_JobsAttachMaxBytes*`) and its integration class `JobAttachmentSubmitTests` were run, and the mutants were reverted. The slice gate ran green again on the restored code.

| # | Hand mutant | Result |
|---|---|---|
| A | `EnvelopeParser.ReadJob`: the "file only on a model job" check off | killed: `Parse_ModelFreeKindWithFile_InvalidFieldFileName` (fetch, command) |
| B | `EnvelopeParser.ReadJob`: `JobFields` built without the file fields | killed: `Parse_GoldenJobAttach_YieldsFileNameAndSha` |
| C | `Envelope.CreateJob`: `file_sha256` not written | killed: `CreateJob_WithFileNameAndSha_SignsToTheGoldenBytes` |
| D | `JobRequest.TryWithAttachment`: cap `>` → `>=` | killed: `TryWithAttachment_SizeAgainstCap_AcceptedUpToTheCap` (row 28) |
| E | `JobRequest.TryWithAttachment`: the session-delivery check dropped | killed: `TryWithAttachment_ModelFreeKindOrSession_RefusedAttach` (session) |
| F | `JobSubmitter.SubmitAsync`: the `attach` capability check off | killed: `SubmitAsync_AttachToMachineWithoutAttachCapability_RefusedAttachNothingWritten` (both rows) |
| G | `BusRepository.SubmitAsync`: only the job file added (the `.att` left out of the commit) | killed: `SubmitAsync_AttachToMachineAdvertisingAttach_JobAndFileInOneCommitSignedNameAndHash` |
| H | `BusRepository.SubmitAsync`: the `.att` not written | killed: the same unit test and `SubmitAttach_TargetAdvertisesAttach_JobAndFileInOneCommitSignedNameAndHash` |
| I | `NodeConfigurationReader.TryBytes`: the upper bound dropped | killed: `Read_JobsAttachMaxBytesOutOfRange_RefusedNamesKey` (26214401) |
| J | `RegistryDocument.AttachCapability`: `"attach"` → `"attach-x"` | killed: `SubmitAsync_AttachToMachineAdvertisingAttach_…` (it seeds the literal wire name) |
| K | `SubmitCommand`: `--session` left out of the `--attach` refusal | killed: `SubmitAttach_WithModelFreeKindOrSession_ExitTwoNothingWritten` ("--session without --mandate") |
| L | `SubmitCommand.WithAttachmentAsync`: the missing-file check off | killed: `SubmitAttach_FileMissing_ExitTwoNothingWritten` |
| M | `SubmitCommand.RenderAsync`: the `attach` refusal case dropped (falls to "does not round-trip") | killed: `SubmitAttach_TargetWithoutAttachCapability_ExitTwoNothingWritten` (both rows) |
| N | `SubmitCommand.WithAttachmentAsync`: the size check before reading off | survived, accepted (below) |

Not mutated by hand, because the tests were seen failing on exactly that behaviour before the code existed (the stubs returned defaults): the `file_name` shape check of `TryWithAttachment` (three rows red), the `AttachmentTooLarge` text, the two `AttachedFile` shape rules on a job (six `BadFiles` rows red), and the reader's default 1,048,576 (five rows red against a stub default of 0).

## Files changed

- `src/Zyggy.Core/Envelope/JobFields.cs`, `Envelope.cs`, `EnvelopeParser.cs`: the job fields `file_name` / `file_sha256` (written, read with the report's shape rules through one `AttachedFile` reader, on a model job only).
- `src/Zyggy.Core/Bus/JobRequest.cs`: `JobAttachment`, `JobRequest.Attachment`, `TryWithAttachment`, `AttachmentTooLarge`.
- `src/Zyggy.Core/Bus/JobSubmitter.cs`: the `attach` capability check, the signed name and hash, the round-trip comparison of both, the write with the file.
- `src/Zyggy.Core/Bus/BusRepository.cs`: `SubmitAsync` with an attachment, writing `jobs/<id>.att` in the job's own commit (the two-argument overload delegates).
- `src/Zyggy.Core/Configuration/NodeConfiguration.cs`, `NodeConfigurationReader.cs`: `jobs.attachMaxBytes` (1 – 26,214,400, default 1,048,576).
- `src/Zyggy.Core/Registry/RegistryDocument.cs`: the capability name `attach` (not advertised yet: the node's check and placement are slice 9).
- `src/Zyggy.Cli/Commands/SubmitCommand.cs`, `src/Zyggy.Cli/README.md`: `submit --attach <file>`.

## Survivors

- N, `SubmitCommand.WithAttachmentAsync` `file.Length > maxBytes`: accepted. Without it the CLI reads the file, and `TryWithAttachment` then refuses it with the same line and exit code, so no output differs. The check exists so a large file is not read into memory at all; no test observes memory use.
- `JobSubmitter.Differs` rows `file_name` and `file_sha256` (not mutated): accepted. They are reachable only if the serializer changed signed bytes and the result still verified, the same as every other `Differs` row. The broken-serializer test of spec 08 covers the mechanism.
