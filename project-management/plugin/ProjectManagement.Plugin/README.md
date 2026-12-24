# ProjectManagement.Plugin

AIO-MCP plugin (`aio.project-management`) exposing the general-purpose project management SDK.

- Plugin id: `aio.project-management`
- Entry class: `ProjectManagement.Plugin.ProjectManagementPlugin`
- Declared permissions: `FileSystemRead`, `FileSystemWrite`
- Storage root: `<workspace>/.aio/project-tracking/` (atomic JSON files)
- Contributions: category `project-management`, 9 grouped capabilities, 4 workflow skills

## Capabilities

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

Every capability takes a required `action` argument; inspect a capability's `inputSchema` with `get_capability` before calling it. Failures return structured messages with stable codes (`invalid_arguments`, `validation_failed`, `not_found`, `conflict`, `circular_reference`, `invalid_status_transition`, `storage_error`, `permission_denied`, `cancelled`, `internal_error`).

## Skills

- `project-management`
- `project-management-context`
- `project-management-software-workflow`
- `project-management-general-workflow`

## Build and test locally

```bash
dotnet build -c Release
aio-mcp dev . list-actions --project /path/to/sample-workspace
aio-mcp dev . call-capability project-management.project '{"action":"create","name":"My Project"}' --project /path/to/sample-workspace
```

Or from the repository root invoke the built-in capability:

```json
{ "path": "project-management/plugin/ProjectManagement.Plugin", "build": true, "check": true }
```

Run the test suites:

```bash
dotnet test project-management/ProjectManagement.slnx
```

## Install

```bash
aio-mcp install ./bin/Release/net10.0 --grant --trust
```

Restart the MCP client after installing. At runtime the plugin creates its shared service system per workspace root and writes data under `<workspace>/.aio/project-tracking/`; it requires `FileSystemRead` and `FileSystemWrite` permissions to be granted.
