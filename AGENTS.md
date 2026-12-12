# Project context

`.netBall`: NBA analytics with .NET 8 API/worker, PostgreSQL, and a React/Vite frontend.

- Read `README.md`, then relevant sections of `codebase-analysis.md`, the existing operational reference. It is dated; confirm important claims against source.
- Application root: `nba-dashboard/`. Frontend: `nba-dashboard/nba-frontend/`. Confirm current behavior against the application and its tests.
- Keep Core, Infrastructure, API, Worker, and frontend responsibilities separate. Check API contracts and frontend types together when changing responses.
- The running Docker stack is documented as a separate Linux server. Local edits do not deploy it. Do not SSH, ingest NBA data, change the database, or deploy simply to gather context.
- Inspect solution/test projects and package scripts before selecting checks. Report unrun checks honestly; do not infer current test results from older documents.

## Resume and hand off work

- After README.md, read [next.md](next.md) for project work. For “continue” or “next task”, read its active plan and relevant [decisions](docs/decisions/README.md). If `docs/plans/implementation-plan.md` exists, use the user's roadmap there ahead of provisional priorities. Explicit user requests take precedence. Verify the starting state against source and `git status`, including untracked work.
- Resume one unblocked task at a time. Use the plan's completion criteria. If the handoff is stale, reconcile it with the plan and current evidence. A roadmap never authorizes remote operations. If no actionable task remains, report that instead of inventing more work.
- After substantive project changes, or when asked for a handoff, the lead updates the affected plan items and refreshes `next.md` before finishing. Re-read both first to preserve concurrent edits. Keep one clear next action, blockers, and dated verification including failures and checks skipped. Leave partial work open. Don't rewrite files for read-only questions.
- Keep plans in [docs/plans](docs/plans/README.md). Record lasting design decisions and their tradeoffs in the decision log. Link to evidence instead of copying logs, private chat details, secrets or temporary run IDs. Keep the handoff short and replace stale state.

## Local coding workflow

For .netBall code changes use [netball-change](.agents/skills/netball-change/SKILL.md). The lead owns edits. Delegate a separate read-only investigation for independent questions and a fresh reviewer for higher-risk changes as specified there. Keep simple tasks solo. Respect requests for analysis only or for no delegation.
