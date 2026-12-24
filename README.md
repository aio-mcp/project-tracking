# project-tracking

General-purpose, profession-agnostic project management and AI work tracking for [AIO MCP](https://github.com/aio-mcp): a reusable .NET SDK plus the `aio.project-management` plugin.

- SDK: `project-management/sdk/ProjectManagement.Sdk/`
- Plugin: `project-management/plugin/ProjectManagement.Plugin/`
- Tests: `project-management/tests/`
- Full architecture, capability table, storage layout, skills and build instructions: [project-management/README.md](project-management/README.md)

## Quick start

```bash
dotnet test project-management/ProjectManagement.slnx -c Release
aio-mcp install project-management/plugin/ProjectManagement.Plugin/bin/Release/net10.0 --grant --trust
```
