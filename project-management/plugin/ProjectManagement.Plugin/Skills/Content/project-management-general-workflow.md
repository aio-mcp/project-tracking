# General Research & Real-World Work Tracking

The project management model is deliberately profession-agnostic. Do not force software terminology or a software workflow onto research, fieldwork, trades, design, operations, events, maintenance or other real-world work. Tickets can represent any unit of work, investigation, problem, objective or deliverable.

## Mapping work to the model

- **Project** — a study, renovation, event, case, campaign, investigation, service line or any substantial body of work.
- **Epic** — a major phase or objective (e.g. "Data collection", "Permitting", "Site preparation", "Literature review").
- **Ticket** — a concrete piece of work: run an experiment, collect samples, draft a plan, obtain approval, inspect a site, order materials, interview participants, analyse data, produce a report.
- **Custom ticket types** — use whatever fits: `Research`, `Investigation`, `Design`, `Maintenance`, `Documentation`, `Task`... or custom values like `SampleCollection`, `PermitApplication`, `Interview`, `Inspection`, `Procurement`. Also store domain details in `metadata` and `tags`.
- **Subtasks** — independent steps inside a ticket (e.g. ticket "Soil sampling at Plot A" → subtasks "Prepare sampling kit", "Collect samples", "Label and store", "Record GPS coordinates").
- **Dependencies** — prerequisites such as approvals before ordering materials, or data collection before analysis. `add-dependency` models ordering between tickets; `blocked` status plus a `Blocker` context entry models external impediments.
- **Status messages** — progress reports that are not comments: "Fieldwork blocked by weather", "Samples sent to lab", "Awaiting ethics approval", "Materials received", "Analysis milestone completed".

## Context types for general work

Use `project-management.context` with the built-in types or custom values:

| Type | Use it for |
| --- | --- |
| `Research` | Literature, precedent, background findings |
| `Discovery` | Observations and findings from the work itself |
| `Measurement` | Readings with units, conditions, instrument and timestamp |
| `Decision` | Chosen approach/material/vendor/plan and its rationale |
| `Constraint` | Budget, safety, legal, physical or time constraints |
| `Requirement` | Must-haves, acceptance criteria, specifications |
| `Blocker` | What stops progress and what is needed to unblock |
| `Reference` | Sources, permits, standards, contact/record references |
| `LessonLearned` | What to repeat or avoid next time |
| `ImplementationDetail` | How the work was carried out (when a generic type does not fit) |
| `TestResult` | Verification/inspection outcomes (including non-software checks) |

Preserve sources and units. Record only information that will materially help continuation; do not log every interaction.

## Resources for real-world work

`project-management.resource` is generic — a resource is not necessarily a file path. Use `resourceType` and `metadata` for the domain:

- `document` (proposal, permit, contract, report)
- `image` / `photo` / `site-photo`
- `dataset` (CSV, spreadsheet, measurement export)
- `measurement-record` / `instrument-log`
- `url` / `reference`
- `design-file` / `drawing` / `plan`
- `deliverable` / `report`
- any custom type with appropriate metadata.

`uri` can be a URL, shared path, catalog id or locator; keep local project-relative paths when the artifact lives in the workspace.

## Research loop

1. Identify information relevant to the ticket's question or objective.
2. Evaluate its usefulness and reliability.
3. Add meaningful findings as context (`Research`/`Discovery`) with `source` and `importance`.
4. Associate documents, datasets and sources as resources; link their ids via `relatedResourceIds`.
5. Record conclusions (`Decision` with rationale) and unresolved questions/tags (`open-question`).

## Field / general work loop

1. Record observations and conditions as they occur.
2. Record measurements with units, time and conditions (`Measurement`).
3. Record materials, equipment, people, permits and other resources (`resource` + `Constraint`/`Reference`).
4. Record plan changes and decisions with rationale (`Decision`).
5. Track progress, blocked work and outstanding actions (`status` messages + context).

## Starting, maintaining, finishing

- **Start:** create or reuse a project; create an epic if the work has phases; create tickets for units; decompose complex tickets into subtasks; identify dependencies and constraints. Retrieve an existing ticket's `overview` before starting work.
- **During:** read existing context first; add or update context as understanding changes; associate resources; comment for dialogue; post status messages at milestones or blockers; change status to match reality (`open`, `inProgress`, `blocked`, `inReview`, `completed`, `cancelled`).
- **Finish:** verify outstanding subtasks; record final findings, measurements and deliverables; associate reports/evidence; add a completion comment; set the status to `completed` only when the work is genuinely done; check project summary/epic progress.

Example (field research):

```json
{ "action": "add", "ticketId": "tkt_...", "type": "Measurement", "title": "Plot A baseline moisture", "content": "14.2% volumetric moisture at 10 cm depth, sensor S2, dry conditions.", "importance": "high", "tags": ["baseline", "plot-a"] }
```

```json
{ "action": "associate", "ticketId": "tkt_...", "resourceType": "dataset", "name": "Plot A sensor export", "uri": "data/plot-a-sensor-2026-05.csv", "description": "Raw 15-minute readings for the sampling week." }
```

```json
{ "action": "create", "ticketId": "tkt_...", "author": "Field lead", "status": "blocked", "message": "Sampling postponed: site access closed after heavy rain. Reopen expected Thursday." }
```

Keep the ticket as the durable source of truth. Completion must reflect the actual state of the work, never merely the end of a session.
