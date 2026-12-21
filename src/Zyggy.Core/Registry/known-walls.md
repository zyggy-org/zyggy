# Known walls (spec 67 BR-13)

One wall per line: id | how it shows | fix. Discovery detects ask-rule and no-origin; the others are listed for the owner and Central.

ask-rule | the project's own Claude Code settings hold a permissions "ask" rule, and nobody answers a question inside a job, so that action is refused | allow the action for jobs in the project's settings, or move the rule to the user-level settings
no-origin | the project has no origin remote, so a worktree job cannot fetch, push or open a pull request | add an origin remote to the project (git remote add origin <address>)
task-tool-name | a job whose tool list names Task cannot start a subagent: the tool is called Agent | name Agent in the job's allowed tools
root-needed | a step needs root (an install under /opt, a system unit), which a job never has | the owner runs that one step as root, or a root-owned unit does it
outside-project | a job that must change files outside its project folder is refused by the node's safety rule | do that work in a job of the project that owns the files, or by hand
dev-guard | the project's guard refuses a push on dev, so a merge step fails | let the guard allow a push on dev for an unattended merge step (ZYGGY_JOB_KIND merge)
