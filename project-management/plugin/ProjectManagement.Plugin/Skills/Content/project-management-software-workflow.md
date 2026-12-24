# Software Engineering Workflow with Tickets

Use this skill when the work involves source code, repositories or software delivery. It combines the project-management ticket model with optional VCS capabilities. **Project management never depends on VCS being available.**

## VCS is optional

- Check whether VCS capabilities (for example `vcs.*` in an installed VCS plugin) are present/available. If they are, use them for repository inspection, branching and diffs; if not, proceed with normal file tools and still track work in tickets.
- Do not assume Git is installed, that the workspace is a repository, or that a particular VCS workflow is required. Follow the repository's existing conventions.
- The ticket is the source of truth for the work item. VCS provides implementation evidence and operations; branch names, commits and repository details are stored as ticket resources/metadata. Do not couple ticket state to a VCS provider.

## Workflow

1. **Pick up the ticket.** Call `project-management.ticket` `{ "action": "overview", "ticketId": "tkt_..." }`. Read existing context, subtasks, comments and resources. Check the project's VCS state if a VCS plugin is available.
2. **Understand the objective.** Clarify requirements, constraints, acceptance criteria and unknowns. Record them as context (`Requirement`, `Constraint`, `Discovery`) if not already present. Mark the ticket `inProgress` when starting.
3. **Decide whether a branch is warranted.** Do not create branches indiscriminately. Consider the nature of the task, repository workflow and team conventions:
   - feature/new capability → `feature/<ticket-id>-<short-description>`
   - defect fix → `bugfix/<ticket-id>-<short-description>`
   - urgent production fix → `hotfix/<ticket-id>-<short-description>`
   - structural cleanup without behaviour change → `refactor/<ticket-id>-<short-description>`
   Use lowercase kebab-case descriptions. If the task is small and the repository convention permits working on the current branch, stay on it.
4. **Create the branch with VCS capabilities if appropriate.** Use the available VCS capability (for example repository inspect/status and branch management) rather than raw shell commands where a capability exists.
5. **Associate the branch with the ticket.** Use `project-management.resource` `action: "associate"` with `resourceType: "branch"`, `name`/`uri` set to the branch name, and metadata such as `{ "repo": "...", "base": "main" }`.
6. **Perform the work.** Make focused changes using the normal engineering workflow. Keep the ticket current: record decisions and rationale (`Decision`), constraints, architectural changes (`TechnicalNote`) and relevant modified files.
7. **Record modified files.** Associate important created/modified files with the ticket as resources (`resourceType: "source-file"`, `uri` project-relative path, metadata like change kind) and/or add an `ImplementationDetail` context entry describing what changed and why. File associations need not be exhaustive for tiny edits, but project-relative paths let future sessions locate the work.
8. **Record test and verification results.** Add `TestResult` context entries (command/tool, pass/fail, summary, date) and associate reports/logs as resources when useful. Failures and skipped checks belong there too.
9. **Record commits.** When commits are created, associate each significant commit as a resource (`resourceType: "commit"`, `uri` = commit SHA, metadata `{ "message": "...", "branch": "..." }`) or record them in an `ImplementationDetail` entry. Do not rewrite ticket history when commits change; add a new entry or update the current one.
10. **Comment for narrative.** Add concise comments for questions, review notes, hand-offs and completion summaries. Keep durable facts in context.
11. **Update status as reality changes.** `inProgress` → `inReview` when implementation is ready for verification/review; `blocked` with a `Blocker` context entry if stuck; `completed` only after verification succeeds and outstanding subtasks are resolved.
12. **Close out.** Verify subtasks, record final findings/test results/resources, add a completion comment describing delivery and verification, set `completed`, and check epic/project progress (`progress` / `summary`). Post a status message if a milestone was reached.

## Typical context entries

| Situation | Type | Record |
| --- | --- | --- |
| Chose a design/approach | `Decision` | Chosen option, alternatives, rationale, impact |
| Explored codebase/architecture | `TechnicalNote` | Relevant modules/flow, constraints, risks |
| Implemented changes | `ImplementationDetail` | Branch, files, high-level diff rationale |
| Ran tests/build | `TestResult` | Tool/command, result, failures, coverage note |
| Found a defect cause | `Discovery` | Root cause, reproduction, evidence |
| External dependency missing | `Blocker` | What is blocked, needed to unblock |
| Non-obvious pitfall | `LessonLearned` | What happened and how to avoid it |

## Guardrails

- Do not mark work completed because a commit was made or because you stopped; completion means the objective is delivered and verified.
- Never couple project-management state to a specific VCS provider or claim VCS operations succeeded without evidence.
- If VCS capabilities are absent, continue tracking the same way (files, decisions, tests, resources) without branch operations.
- Keep branch/resource metadata generic so any VCS provider (Git, Mercurial, Perforce, or none) can be represented.
