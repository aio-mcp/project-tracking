# Ticket Context: Persistent Memory for Work

A ticket is not just a status and a title. It is a persistent container for the context accumulated throughout the life of a task. The goal is continuity: an LLM (or person) picking up the ticket later should understand what has already been done, what was learned, what was decided and why, what constraints apply, and what remains — without reconstructing everything from scratch.

Use the `project-management.context` capability to maintain structured context entries. Each entry is independently addressable, so update an entry in place instead of rewriting the ticket or appending duplicates.

## Entry anatomy

`{"action":"add","ticketId":"tkt_...","type":"Research","title":"...","content":"...","source":"...","importance":"high","tags":["..."],"relatedResourceIds":["res_..."]}`

- **type** — use built-in types or custom values:
  `General`, `Research`, `Decision`, `TechnicalNote`, `Requirement`, `Constraint`, `Discovery`, `Blocker`, `ImplementationDetail`, `TestResult`, `Measurement`, `Reference`, `LessonLearned`.
- **title** — short searchable label for the entry.
- **content** — self-contained explanation, finding, decision, numbers with units, rationale, or remaining question.
- **source** — where it came from (URL, document, person, instrument, command, dataset). Preserve sources when available.
- **importance** — `low`, `normal`, `high`, `critical`. Use high/critical for information that must not be missed.
- **tags** — cross-cutting keywords for filtering.
- **relatedResourceIds** — ids of resource associations on the same ticket that the entry relies on.
- **createdBy** — author identity (human or AI) when useful.

## What to preserve — and what not to

Do **not** blindly save every interaction or log. Preserve information that will materially help someone continue the work later:

- findings and observations that changed understanding;
- decisions and their rationale, including alternatives rejected;
- requirements, constraints, limits and assumptions;
- measurements with units, conditions and sources;
- blockers, their cause and what would unblock them;
- references, sources and related resources;
- completed work and verification evidence (test results, inspections, approvals);
- unresolved questions and outstanding work.

Skip ephemeral chatter, duplicated facts, raw tool output with no lasting value, and unverified guesses (label uncertainty explicitly if you must record it).

## Research loop

When conducting research (literature, market, technical, scientific, investigative, due diligence...):

1. Identify information relevant to the ticket.
2. Evaluate whether it materially changes or supports the work.
3. Add meaningful findings to the ticket with `type: "Research"` or `"Discovery"`, with `source` and `importance`.
4. Associate important sources/documents/datasets as resources (`project-management.resource`), then link them via `relatedResourceIds`.
5. Record conclusions and decisions (`Decision` with rationale) and unresolved questions (`Discovery`/`General` flagged as open, tagged `open-question`).
6. Update outdated earlier findings instead of creating contradictory duplicates.

## Software implementation loop

When working on software (see also `project-management-software-workflow`):

1. Record important implementation decisions and architectural changes as `Decision`/`TechnicalNote` entries.
2. Record relevant files created or modified (associate them as resources and/or record `ImplementationDetail` context referencing them).
3. Record test results and verification evidence as `TestResult`.
4. Record outstanding work, TODOs and known limitations.
5. Keep context in step with the code as the understanding evolves; update in place.

## General work loop

For non-software work (field research, trades, maintenance, design, events, operations...):

1. Record relevant observations and site/condition findings.
2. Record measurements and constraints with units and conditions.
3. Record materials, equipment, permits, suppliers and other resources.
4. Record decisions and rationale (e.g., selected material, changed plan).
5. Record progress, outstanding actions and what is needed to continue.

## Maintaining context over time

- **Before work:** retrieve `overview` or `context` `action: "search"` with a query (or `minImportance: "high"`) to load the most relevant entries first.
- **During work:** `add` new entries; `update` the existing entry when facts change (`contextId`, changed fields). Use `clearSource: true` only when deliberately removing a source; do not pass both `source` and `clearSource`.
- **Cleanup:** `delete` entries that are wrong, obsolete or accidentally duplicated. Record the correction if it matters.
- **Filtering:** `list` returns every entry for the ticket; `search` accepts `query`, `types`, `tags`, `importance`, `minImportance`, `limit` and ranks by phrase match and importance. No query returns the most important/recent entries first.
- **Resources:** associate evidence with `project-management.resource` (`resourceType` such as `document`, `dataset`, `image`, `measurement`, `report`, `url`, `source-file`, `branch`, `commit`), then reference those ids in context entries.

## Finishing a ticket

Before completing, make sure context reflects reality:

- final findings, outcomes and deliverables are recorded;
- stale blockers are resolved or clearly marked;
- outstanding work is either done, cancelled or explicitly deferred;
- important sources/resources are associated;
- lessons learned are captured (`LessonLearned`).

Context entries and comments are distinct: comments are conversational; context is durable structured knowledge. Record durable information as context.
