Kind: verify. Step: {{step}}.

Check step "{{step}}" of the spec {{spec}} as approved at commit {{spec_commit}} against the code on this branch; read the spec with `git show {{spec_commit}}:{{spec}}`. Run the project's independent check for a slice: its slice verifier, the build and the tests. Rerun the project's proof with the command and at the commit the step's evidence records. Judge every criterion by your own run. When your result differs from the recorded evidence, write one line `evidence differs:` with both results, and still judge by your own run. Judge each acceptance criterion of the step as met or not met, with the command and its result as evidence. Change no file and commit nothing.

Report done when the check ran, whatever it found, and list every criterion of the step with met or not met.
