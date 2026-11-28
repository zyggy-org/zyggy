# Mutation check: 10

<!-- Committed with the slice. 'equivalent' only when no test could ever observe the change; else 'accepted', for the reviewer to approve. -->

mutation: not established by the script — the same tooling failure as slices 1 to 9; 19 of 19 hand mutants killed, 3 lines accepted

- Base: `3f282ce`
- Threshold: 80%
- Report: none

## Validity (job 01M8J0BT4A4Q0GRZ63A5A5V2AW, 2026-11-28)

- `node scripts/mutation-check.mjs --slice 10 --base 3f282ce --feature 62-job-round-trip-friction` exits 2 at once (`name the feature whose spec the slice builds: --feature <FeatureName> (_specs/<FeatureName>/spec.md must exist)`): the spec is the single file `_specs/62-job-round-trip-friction.md`. Fixing the tooling is outside this slice.
- Instead, each changed production line with a decision in it was mutated by hand, in three batches. In each batch every mutant had its own expected killing test. Batch A (16 mutants) ran against the slice's unit tests (`FullyQualifiedName~ProjectAdd|FullyQualifiedName~ProjectsCloneFrom`, 53 tests); batches B (2 mutants) and C (1 mutant) against the slice's integration class `ProjectAddRefusalTests` (6 tests). Each batch was built with `-p:TreatWarningsAsErrors=false` (a mutant leaves unreachable code), then every mutant was reverted by hand and the source searched for every mutant pattern (none left). The slice gate ran green again on the restored code, and 149 neighbouring integration tests (attachments, fetch and command jobs, rejections, rescan on miss, sweep re-queue, submit, the phase gates) passed.

| # | Hand mutant | Result |
|---|---|---|
| 1 | `EnvelopeParser.ProjectAddShape`: `worktree: true` not forbidden | killed: `Parse_ProjectAddWithForbiddenField_*` (worktree row) |
| 2 | `ProjectAddShape`: `continue` dropped from the forbidden keys | killed: the same theory (continue row: `invalid_field`, not `schema_unsupported`) |
| 3 | `ProjectAddShape`: the registry-name check on `project` off | killed: `Parse_ProjectAddFieldBreakingItsRule_*` (`Shop` and path rows) |
| 4 | `ReadProjectAdd`: a missing `clone_url` not refused | killed: the same theory (missing row: `invalid_field`, not `missing_field`) |
| 5 | `ReadProjectAdd`: `dev_root` on another kind accepted | killed: `Parse_ModelJobWithProjectAddField_*` (dev_root row) |
| 6 | `CloneUrls.IsValid`: a leading `-` accepted | killed: the parser's and the request's option rows |
| 7 | `CloneUrls.IsValid`: a `..` segment accepted | killed: the parser's and the request's `..` rows |
| 8 | `JobRequest.LastSegment`: `.git` not stripped | killed: `TryCreateProjectAdd_NameFromUrlOrOption_*` (`shop-app`, `billing.git/` rows) |
| 9 | `JobRequest.TryCreateProjectAdd`: the `dev_root` line check off | killed: `TryCreateProjectAdd_UrlOrNameUnusable_*` (both dev_root rows) |
| 10 | `JobSubmitter.SubmitAsync`: the `project-add` capability check off | killed: `SubmitAsync_ProjectAddToMachineWithoutCapability_*` (both rows) |
| 11 | `ProjectAddPreFlight.Check`: an ambiguous name not counted as existing | killed: `Check_NameResolves_*` (ambiguous row) |
| 12 | `ProjectAddPreFlight.Check`: a file at the target not counted | killed: `Check_TargetExists_*` (file row) |
| 13 | `ProjectAddPreFlight.Check`: the default root the last entry, not the first | killed: `Check_EveryCheckPasses_*` (default row) |
| 14 | `ProjectAddPreFlight.Check`: `Any` prefix → `All` prefixes | killed: `Check_UrlOutsideCloneFrom_*` (empty-list row) |
| 15 | `NodeConfigurationReader.TryProjects`: a blank prefix accepted | killed: `Read_ProjectsCloneFromNotTextList_*` (`[""]` row) |
| 16 | `NodeJsonPolicySource`: `CloneFrom` not passed to the policy | killed: `PolicySource_ProjectsCloneFrom_*` (two-prefix row) |
| 17 | `JobRunner.ProjectAddAsync`: no fresh scan before the name check | killed: `ProjectAdd_NameOfProjectMadeAfterLastScan_RejectedExists` (body `schema_unsupported: project_add`) |
| 18 | `EnvelopeParser.ReadJob`: the `project_add` shape check skipped | killed: `ProjectAdd_WithForbiddenField_*` (`AtIntake` false: refused by the runner, not when read) |
| 19 | `JobRunner.PipelineAsync`: the `project_add` branch off (runs as a model job) | killed: every runner row of `ProjectAddRefusalTests` (5 of 5) |

Seen failing before the code existed, so not mutated by hand: every unit test of the slice except the two below (46 of 51 red for the missing behaviour), and every integration test of the class written first (5 of 5 red: the job ran as a model job and was refused `unknown_project: unknown name`). Written after the code and proven by mutants only: the late-project fact (17), the forbidden-field fact's `AtIntake` (18), the two `dev_root` request rows (9). Green from their first run: `CreateJob_ProjectAdd_SignsToTheGoldenBytes` (2 rows; the factory's two lines were the outer test's compile stubs, and the goldens were hand-derived, so the test still pins the bytes) and the three empty-list rows of `PolicySource_ProjectsCloneFrom_*` (the default).

## Files changed

- `src/Zyggy.Core/Envelope/JobKind.cs`, `EnvelopeWire.cs`: the kind `project_add`.
- `src/Zyggy.Core/Envelope/JobFields.cs`, `Envelope.cs`: the job fields `clone_url` and `dev_root`, written only when present.
- `src/Zyggy.Core/Envelope/EnvelopeParser.cs`, `CloneUrls.cs` (new): the shape rules; a forbidden field with `project_add` is `schema_unsupported`.
- `src/Zyggy.Core/Bus/JobRequest.cs`, `JobSubmitter.cs`: `TryCreateProjectAdd` (the name from `--name` or the URL, folded), the capability check, the self-check of both fields.
- `src/Zyggy.Core/Registry/RegistryDocument.cs`: the capability constant `project-add` (advertised by no node yet; slice 11).
- `src/Zyggy.Core/Configuration/NodeConfiguration.cs`, `NodeConfigurationReader.cs`, `Policy/NodePolicy.cs`, `Policy/NodeJsonPolicySource.cs`: `projects.cloneFrom`.
- `src/Zyggy.Core/Jobs/ProjectAddPreFlight.cs` (new), `JobRunner.cs`: the node's refusals before any process, with the rescan of spec 62 §5.
- `src/Zyggy.Node/README.md`: the `projects.cloneFrom` key and "Troubleshooting — Project add".
- `tests/golden/job-project-add*`: two hand-derived goldens.

## Survivors

- `JobSubmitter.Differs`: the `clone_url` and `dev_root` comparisons (not mutated): accepted. The self-check compares the re-parsed envelope with the request, as it does for every other field; a difference shows only with a broken serialiser, and the parser already refuses a `project_add` without its `clone_url`.
- `JobRunner.ProjectAddAsync`: the refusal `schema_unsupported: project_add` after every check passed (not mutated): accepted. It is the stand-in for the clone of slice 11, which replaces it; no node advertises `project-add`, so no sender reaches it.
- `ProjectAddPreFlight.SamePath`: the letter-case rule on Windows (not mutated): accepted. A root named in another letter case than the node's `devRoots` entry is observable only on Windows with such a job; the slice's rows name the roots as written.
