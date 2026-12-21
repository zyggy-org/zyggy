Kind: build. Step: {{step}}.

Build step "{{step}}" of the spec {{spec}} as approved at commit {{spec_commit}}; read it with `git show {{spec_commit}}:{{spec}}`. Build only: the tests first, then the code, then the build and the step's own tests, and commit the work on this branch; do not run the project's slow proof (a mutation check, the gates of the whole feature, a walk-through): the prove job runs it. Do not start another step, do not change the spec, and do not merge, release or deploy.

When something is unclear, ask Central with `zyggy ask` and follow your stated default when no answer comes. End with the report the project's workflow asks for: what was built, the checks run and their result.
