# AIO Project Management

General-purpose, profession-agnostic project management and AI work-tracking infrastructure for [AIO MCP](https://github.com/aio-mcp). It is designed for any project-based work — software, research, design, trades, fieldwork, maintenance, operations, events — and makes **tickets persistent containers for accumulated context** so an LLM can pick up work later and continue without reconstructing everything from scratch.

The repository contains two independent .NET 10 modules plus tests:

```text
project-management/
├── ProjectManagement.slnx
├── sdk/ProjectManagement.Sdk/          # reusable, storage-agnostic SDK (no AIO dependency)
├── plugin/ProjectManagement.Plugin/    # AIO-MCP plugin adapter + JSON filesystem provider
└── tests/
    ├── ProjectManagement.Sdk.Tests/    # SDK behaviour, validation and workflows
    └── ProjectManagement.Plugin.Tests/ # filesystem, registration, capabilities, concurrency, E2E
```

## Architecture at a glance

| Layer | Responsibility |
| --- | --- |
| **ProjectManagement.Sdk** | Domain records, enums/constants, request/response/filtering/pagination contracts, domain exceptions, validation rules, service interfaces, storage/workflow/progress abstractions and the storage-agnostic default services. Has **no AIO-MCP or filesystem dependency**. |
| **ProjectManagement.Plugin** | `aio.project-management` plugin: registers a task category, 9 grouped capabilities and 4 skills; owns the atomic JSON filesystem provider (`IProjectStorageProvider`); translates capability arguments into SDK calls and returns concise structured JSON. |

### Domain model

| Entity | Purpose | Key fields |
| --- | --- | --- |
| `Project` | Top-level container for related work | name, description, `ProjectStatus`, timestamps, tags, metadata |
| `Epic` | Larger objective grouping tickets | projectId, title, `TicketStatus`, `Priority`, start/due dates, tags, metadata |
| `Ticket` | Unit of work and persistent context container | projectId, optional `EpicId`/`ParentTicketId`, title, description, status, priority, extensible `Type`, assignee, timestamps, due date, tags, metadata, dependency ids |
| `TicketContextEntry` | Independently addressable persistent context | ticketId, extensible `Type`, title, content, source, importance, author, tags, metadata, related resource ids |
| `Comment` | Conversational history on a project, epic or ticket | targetId, `ProjectItemType`, author, content, timestamps, metadata |
| `StatusMessage` | Progress report distinct from comments | projectId, optional ticketId, author, message, status label, timestamps, metadata |
| `ResourceAssociation` | Generic link to any external artifact | ticketId, resourceType, name, optional uri/description, metadata |
| `ActivityEntry` | Append-only audit history | projectId, target, activityType, description, author, timestamp, metadata |

**Enums/constants:** `ProjectStatus`, `TicketStatus`, `Priority`, `ProjectItemType`, `ContextImportance`, `SearchEntityType`; extensible `TicketTypes`, `TicketContextTypes`, `ActivityTypes`, `StatusMessageStatuses`. Ticket types, context types, resource types, status labels and metadata are **strings/customizable**, so no profession is forced into software terminology.

### SDK service abstractions (`ProjectManagement.Sdk.Abstractions`)

- `IProjectManagementService` — project CRUD, archive, list, summary.
- `IEpicService` — epic CRUD, project listing, filtered `QueryAsync`, progress.
- `ITicketService` — ticket CRUD, project/epic listing, filtered/paginated `QueryAsync`, status changes, subtasks, dependencies.
- `ITicketContextService` — add/update/delete/get/list/search context entries.
- `ICommentService` — comment CRUD and target history.
- `IStatusMessageService` — project/ticket status message CRUD and listing.
- `IResourceService` — associate/get/list/update/remove external resources.
- `IActivityService` — append-only record and retrieval/query of activity.
- `IProjectSearchService` — unified search with entity type, status, priority, tags, text and project filters and pagination.
- `IProjectStorageProvider` — key-value persistence abstraction (`ReadAsync`, `WriteAsync`, `DeleteAsync`, `ExistsAsync`, `ListKeysAsync`).
- `ITicketWorkflow` / `DefaultTicketWorkflow` — configurable status transition rules (default permits all transitions; supply a map to restrict).
- `IEpicProgressCalculator` / `DefaultEpicProgressCalculator` — pluggable progress formula (default: completed / non-cancelled tickets × 100).

Default implementations live in `ProjectManagement.Sdk.Services` and are built solely on `IProjectStorageProvider`. They are reusable outside AIO-MCP, and projects sharing one provider instance coordinate read-modify-write operations through process-wide project-scoped async locks.

### Plugin capabilities (`aio.project-management`)

Capabilities are grouped by domain with an `action` argument rather than one tool per interface method. All responses are camelCase JSON with omitted nulls; failures use stable error codes (`invalid_arguments`, `validation_failed`, `not_found`, `conflict`, `circular_reference`, `invalid_status_transition`, `storage_error`, `permission_denied`, `cancelled`, `internal_error`).

| Capability id | Actions |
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

`ticket` `overview` composes ticket + subtasks + context + comments + resources + status messages + activity in one call, which is the recommended way to pick up a ticket.

Project-scoped actions default to the primary project (`project.json`) when `projectId` is omitted. Ticket creation can infer the project from `parentTicketId`/`epicId` or fall back to the primary project.

### Storage layout (default filesystem provider)

```text
<workspace>/.aio/project-tracking/
├── project.json                 # primary project
├── projects/{project-id}.json   # additional projects (multi-project listing)
├── epics/{epic-id}.json
├── tickets/{ticket-id}.json
├── comments/{comment-id}.json
├── status-messages/{message-id}.json
├── context/{context-id}.json
├── resources/{resource-id}.json
└── activity/{activity-id}.json
```

- JSON is camelCase with enum strings and omitted nulls, written to a temp file in the destination directory with write-through and then atomically moved into place; per-path gates serialize writers, and temp files are never listed as keys.
- Keys are confined to the storage root; traversal, absolute paths, empty segments and invalid characters are rejected.
- Missing files read as `null`; corrupt/empty JSON raises `StorageProviderException` (`storage_error`) rather than silently losing data.
- Services refuse unknown references and cycles, avoid loading unrelated entities for simple reads, and expose pagination/filtering for lists and search.

### Skills

1. `project-management` — core lifecycle: when to create projects/epics/tickets/subtasks, dependencies, context vs comments vs status, progress, closing work, never auto-completing.
2. `project-management-context` — how to maintain persistent context: entry anatomy, what to preserve vs skip, research/implementation/general loops, updating vs duplicating.
3. `project-management-software-workflow` — software work with **optional** VCS capabilities: branch decisions, `feature/`/`bugfix/`/`hotfix/`/`refactor/` naming, associating branches/files/commits/resources, recording decisions and test results. No VCS capability is required and the domain model is VCS-agnostic.
4. `project-management-general-workflow` — non-software research/field/trade/operations work: observations, measurements, materials, documents, decisions, constraints, deliverables and custom types.

### Behavioural decisions and assumptions

- **Multi-project:** the primary project is stored at `project.json` per the specified layout; additional projects use `projects/{id}.json` so `GetProjectsAsync`/`list` work. If the primary is deleted, the next project created becomes primary.
- **Ticket lifecycle:** default creation status is `Backlog`, default type `Task`, default priority `Normal`. Status transitions set/clear `StartedAt`/`CompletedAt` sensibly; a configured workflow can restrict transitions.
- **Subtasks:** tickets with `ParentTicketId`; arbitrary nesting with cycle prevention; subtasks inherit project and (unless overridden) epic from the parent; parent lookup (`get-subtasks`) returns the flattened descendant hierarchy.
- **Dependencies:** `A depends on B` is stored on `A.Dependencies`; self, cross-project and circular dependencies are rejected. Deleting a ticket removes its id from other tickets' dependency lists.
- **Cascades:** deleting a ticket deletes its subtask hierarchy, context, resources, ticket comments and ticket status messages while retaining activity history. Deleting an epic unlinks its tickets, removes its comments and records activity. Deleting a project removes all project-owned records including its activity so no orphaned data remains.
- **Activity:** append-only (no update/delete API); recorded automatically for project/epic/ticket/context/comment/status/resource/dependency operations.
- **Progress:** default epic and project progress = completed tickets / (all tickets − cancelled) × 100, rounded to 2 decimals; replaceable via `IEpicProgressCalculator`.
- **Unified search:** matches all terms across title/body/type/status/priority/tags/extra fields; ranks by term matches in title/body/tags and title phrase; filters by entity type, status (case/separator-insensitive), priority, all specified tags and project; paginated.
- **VCS:** not referenced by the SDK; branch/commit/file details are recorded as generic resources and context entries by the LLM skills when VCS capabilities exist.

## Build, test and run

Requirements: .NET 10 SDK, locally cached/restorable `AIO.Sdk` 0.0.9, `xunit` 2.9.3.

```bash
dotnet build project-management/ProjectManagement.slnx -c Release
dotnet test project-management/ProjectManagement.slnx -c Release
```

Plugin development without installing:

```bash
dotnet build project-management/plugin/ProjectManagement.Plugin -c Release
aio-mcp dev project-management/plugin/ProjectManagement.Plugin list-actions --project /path/to/sample-workspace
aio-mcp dev project-management/plugin/ProjectManagement.Plugin call-capability project-management.project '{"action":"create","name":"My Project"}' --project /path/to/sample-workspace
```

Or call the built-in test capability:

```json
{ "path": "project-management/plugin/ProjectManagement.Plugin", "build": true, "check": true, "capability_id": "project-management.project", "arguments": { "action": "list" } }
```

Install (declares `FileSystemRead`, `FileSystemWrite`; `--grant` grants them and `--trust` trusts the skills):

```bash
aio-mcp install project-management/plugin/ProjectManagement.Plugin/bin/Release/net10.0 --grant --trust
```

## Test coverage summary

- **SDK (56 tests):** project/epic/ticket lifecycles, validation, timestamps, custom workflow restriction, subtask hierarchy and cycle prevention, dependency chains/cycles/cleanup, context CRUD/filter/search/relevance, comments, status messages, resources, append-only activity/query, unified search/filtering/pagination, cascades, multi-project primary/secondary layout, JSON round-trip equality, non-software soil-study and maintenance workflows.
- **Plugin (24 tests):** filesystem provider atomic writes, temp cleanup, corrupt/empty JSON handling, invalid key/path traversal rejection, concurrent same-key/different-key writes; manifest/entry-point/category/9 capabilities/4 skills consistency; every capability action and error mapping; specified storage layout; persistence after service recreation; capability-level non-software workflow; concurrent capability invocations; default host factory workspace caching.
