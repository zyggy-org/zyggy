Kind: review. Step: {{step}}.

Review step "{{step}}" (the whole feature when the step names the final review) of the spec {{spec}} as approved at commit {{spec_commit}} against the code in this worktree; read the spec at {{spec}} in this worktree. The changes are in `artifacts/review.diff`, with the base and the head in `artifacts/review.base`; in a session task without a worktree `artifacts/review.diff` may be absent. Run the `spec-reviewer` agent once with the spec path and that diff, and the `security-review` skill once when the spec marks a slice with ⚠️. The reference id is {{ref}}. Put each one's verdict and the path of its report in the report. Change no file outside `artifacts/` and commit nothing.

Report done when both ran, whatever they found.
