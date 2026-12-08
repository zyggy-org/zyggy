# Mutation check — slice 1 (a running job's observed facts)

**Not run.** The check is `node scripts/mutation-check.mjs --slice 1 --base de75b03`, and this slice was built in a Zyggy job run whose
`allowed_tools` do not include `Bash(node *)` (nor `node .claude/hooks/verify.mjs`, the slice gate script). No score and no survivors are
recorded; nothing here is classified.

What ran instead, with the same commands the gate script runs:

- `dotnet build Zyggy.slnx -v q -nologo`: 0 warnings, 0 errors.
- `dotnet test Zyggy.slnx --no-build --filter "Category!=Integration"`: 10061 passed, 0 failed, 61 skipped (Linux-only).
- `dotnet test tests/Zyggy.Integration/Zyggy.Integration.csproj --no-build --filter "FullyQualifiedName~JobProgressNodeTests"`: 4 passed.

To run it: on a machine with Node.js, from the branch head, `dotnet tool restore` then
`node scripts/mutation-check.mjs --slice 1 --base de75b03968decce70ab8b8e9b22dbd2d6baee32e`; it rewrites this file with the score and the
survivors to classify.
