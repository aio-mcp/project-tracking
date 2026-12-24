# Project Management & Work Tracking

Use `aio.project-management` whenever work is substantial enough that someone (or a future LLM session) would need to understand what is being done, what has been discovered, what remains, and why decisions were made. It is profession-agnostic: software, research, design, trades, field work, operations, maintenance and personal projects all use the same model.

## Model at a glance

- **Project** — top-level container for related work (`.aio/project-tracking/project.json` is the primary project).
- **Epic** — a larger objective grouping related tickets.
- **Ticket** — a unit of work and the persistent container for accumulated context. Subtasks are tickets with a `parentTicketId`.
- **Ticket context** — structured, independently addressable entries (findings, decisions, constraints, measurements, test results...). This is the core memory of a ticket.
- **Comment** — conversational history on a project, epic or ticket.
- **Status message** — a progress report (blocked, awaiting approval, milestone reached), separate from comments.
- **Resource association** — a link from a ticket to any external artifact (file, URL, document, dataset, report, measurement record, branch, commit...).
- **Activity** — append-only audit trail recorded automatically by the service.

## When to create what

1. **Create/reuse a project** before tracking work. Call `project-management.project` with `action: "list"` first; reuse an existing project when it fits. Create one when the work is a distinct body of effort. The first project is automatically the primary default, so later calls can omit `projectId`.
2. **Create an epic** when several tickets serve one larger objective or phase. Small focused work may go straight into tickets without an epic.
3. **Create a ticket** for each concrete unit of work, investigation, problem, objective or deliverable. Use `type` to classify it:
   `Task`, `Bug`, `Feature`, `Research`, `Investigation`, `Maintenance`, `Documentation`, `Design`, or any custom type that fits the profession.
4. **Create subtasks** when a ticket contains several independently trackable steps. Always prefer real subtasks (`create-subtask`) over burying checklists in prose; subtasks carry their own status, priority, context, comments, dependencies and child subtasks.
5. **Add dependencies** (`add-dependency`) when one ticket cannot proceed until another is done. `ticketId` depends on `dependencyTicketId`. Cycles and self-dependencies are rejected. Use `status: "blocked"` when external factors block work; use dependencies for work-item ordering.
6. **Add context** as understanding develops — see the `project-management-context` skill for what to preserve.
7. **Use comments** for discussion, questions, narrative updates and completion notes. Do not use a comment as the only home for a decision or finding that should be retrievable later; record that as structured context.
8. **Use status messages** for progress snapshots (project-wide or ticket-scoped): blocked, awaiting approval, milestone completed, materials received, work resumed.

## Starting work

Before acting on a ticket:

1. Retrieve the ticket and its full state with `project-management.ticket` `{ "action": "overview", "ticketId": "..." }`. That returns the ticket plus subtasks, context, comments, resources, status messages and activity.
2. Read existing context before repeating work. Search context when the ticket is large:
   `project-management.context` `{ "action": "search", "ticketId": "...", "query": "..." }`.
3. For larger efforts inspect the project summary (`project-management.project` `{ "action": "summary" }`) and epic progress (`project-management.epic` `{ "action": "progress", "epicId": "..." }`).
4. Identify missing prerequisites, open questions and outdated context. Update stale context entries rather than duplicating them.
5. Move the ticket to `inProgress` when work actually begins (`change-status` or `update`). Use `blocked` with a Blocked context entry when progress stops. Do not invent progress.

## During work

- Record important discoveries, decisions and rationale as context as soon as they are understood. Search first for an existing entry to update; avoid duplicate entries on the same topic.
- Record constraints, requirements, measurements and results while they are fresh, with sources and importance.
- Associate resources (files, URLs, documents, datasets, reports, branches, commits) with the ticket that uses them. Use generic `resourceType` values and `metadata` for provider-specific details.
- Create a new subtask as soon as independent work emerges instead of expanding the parent ticket into a giant list.
- Add a comment when a human-facing narrative update or question is useful. Keep comments concise; record durable facts as context.
- Post a status message when the state of progress changes materially (blocked, awaiting approval, milestone reached).
- Update the ticket status to reflect reality. Only use `completed` when the work is actually complete and verified.

## Finishing work

1. Check outstanding subtasks (`get-subtasks`) — they must be completed, cancelled or explicitly deferred. Never mark a parent complete while incomplete subtasks are silently ignored.
2. Record final findings, outcomes, remaining risks and lessons learned as context (types `Discovery`, `LessonLearned`, `TestResult`, `Reference`, ...).
3. Associate the deliverables and evidence with the ticket as resources.
4. Add a concise completion comment (or cancel comment) explaining what was delivered and how it was verified.
5. Set the ticket status to `completed` (or `cancelled`). The service records completion activity but never completes work automatically.
6. Update the epic/project picture by checking `project-management.epic` `progress` or `project-management.project` `summary` and posting a status message if appropriate.

**Do not mark work complete merely because you stopped working.** Completion must reflect the real state of the task. If work is paused, leave the ticket `inProgress`/`blocked` and record what remains.

## Capability map (`aio.project-management`)

| Capability | Actions |
| --- | --- |
| `project-management.project` | `create`, `get`, `list`, `update`, `delete`, `archive`, `summary` |
| `project-management.epic` | `create`, `get`, `list`, `update`, `delete`, `progress` |
| `project-management.ticket` | `create`, `get`, `list`, `update`, `delete`, `change-status`, `create-subtask`, `get-subtasks`, `add-dependency`, `remove-dependency`, `overview` |
| `project-management.context` | `add`, `update`, `delete`, `get`, `list`, `search` |
| `project-management.comment` | `add`, `update`, `delete`, `list` |
| `project-management.status` | `create`, `update`, `delete`, `list` |
| `project-management.resource` | `associate`, `update`, `remove`, `get`, `list` |
| `project-management.activity` | `list`, `get` |
| `project-management.search` | `search`, `projects`, `epics`, `tickets`, `context`, `comments`, `resources` |

Common examples:

```json
{ "action": "create", "name": "Site Accessibility Audit", "description": "Assess and remediate accessibility issues." }
```

```json
{ "action": "create", "projectId": "...", "title": "Audit checkout flow", "type": "Investigation", "priority": "high", "tags": ["accessibility"], "assignee": "Alex" }
```

```json
{ "action": "create-subtask", "parentTicketId": "tkt_...", "title": "Capture keyboard-only walkthrough", "priority": "high" }
```

```json
{ "action": "add-dependency", "ticketId": "tkt_b", "dependencyTicketId": "tkt_a" }
```

```json
{ "action": "change-status", "ticketId": "tkt_...", "status": "inReview" }
```

## Working rules

- Read before writing: retrieve `overview`, search for existing tickets/context, and reuse identifiers instead of creating duplicates.
- Keep titles specific and searchable. Prefixes or naming conventions are fine, but never rely on software jargon for non-software work.
- Returned ids are stable — pass the exact ids (`prj_...`, `epc_...`, `tkt_...`, `ctx_...`, `cmt_...`, `msg_...`, `res_...`, `act_...`).
- Errors include a stable error code (`invalid_arguments`, `validation_failed`, `not_found`, `conflict`, `circular_reference`, `invalid_status_transition`, `storage_error`). Fix the arguments or state instead of retrying blindly.
- Deleting a ticket cascades its subtasks, context, resources, comments, status messages and dependency references; activity history is preserved. Deleting an epic unlinks its tickets; deleting a project removes its project-owned records. Prefer `archive` over `delete` for completed projects.
- Do not create a project, epic or ticket for trivial one-off exchanges. Use judgment: track substantial work, not every message.
