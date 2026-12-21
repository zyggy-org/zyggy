Kind: prove. Step: {{step}}.

Step "{{step}}" of the spec {{spec}} as approved at commit {{spec_commit}} has been built on this branch; read the spec with `git show {{spec_commit}}:{{spec}}`. Run the proof the project's workflow asks for after a build, at this branch's tip. Run a check that takes more than a few minutes in the background and write a `ZYGGY-STEP` line at least every ten minutes while it runs. Add or change tests only where the proof shows a gap, never production code. Commit the evidence the workflow asks for on this branch. Do not start another step, do not change the spec, and do not merge, release or deploy.

When something is unclear, ask Central with `zyggy ask` and follow your stated default when no answer comes. End with a report that states the exact command of the proof, the commit it ran on and its counts.
