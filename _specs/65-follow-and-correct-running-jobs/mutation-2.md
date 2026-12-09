# Mutation check — slice 2 (a progress record never outlives its job, never harms it, and a forged one is never shown)

**Not run.** The check is `node scripts/mutation-check.mjs --slice 2 --base e07fdca`, and this slice was built in a Zyggy job run whose
`allowed_tools` do not include `Bash(node *)` (nor `node .claude/hooks/verify.mjs`, the slice gate script). No score and no survivors are
recorded; nothing here is classified.

What ran instead, with the same commands the gate script runs:

- `dotnet build Zyggy.slnx -v q -nologo`: 0 warnings, 0 errors.
- `dotnet test Zyggy.slnx --no-build --filter "Category!=Integration"`: 10061 passed, 0 failed, 61 skipped (Linux-only).
- `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --no-build --filter "FullyQualifiedName~JobProgressLifecycleTests"`: 10 passed
  (seen red first: 8 of 10 failed before the code).
- Beyond the gate: the whole `Zyggy.Integration.Node` namespace, 174 passed; slice 1's `JobProgressNodeTests`, `WorkStatusCommandTests`,
  `WorkBoardLastReportTests`, `WithdrawRoundTripTests`, `StatusCommandTests`, `CommandJobTests`: 69 passed; `dotnet format Zyggy.slnx
  --verify-no-changes`: no changes.

To run it: on a machine with Node.js, from the branch head, `dotnet tool restore` then
`node scripts/mutation-check.mjs --slice 2 --base e07fdcabf4ba2a9b39537aeeacd47d4d046afb14`; it rewrites this file with the score and the
survivors to classify.
