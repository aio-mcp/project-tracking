using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Plugin.Capabilities;

/// <summary>Grouped project lifecycle capability: create, get, list, update, delete, archive and summary.</summary>
public sealed class ProjectCapability : ProjectManagementCapabilityBase
{
    public const string Id = ProjectManagementCapabilityIds.Project;

    public ProjectCapability()
    {
    }

    public ProjectCapability(Func<IPluginContext, ProjectManagementSystem> systems)
        : base(systems)
    {
    }

    public override CapabilityDescriptor Describe() => new()
    {
        Id = Id,
        Name = "Manage Projects",
        Description =
            "Create and manage project-management projects in the current workspace. Actions: create, get (defaults to the primary project), " +
            "list (paginated), update, delete (cascades project data), archive, summary (progress and record counts). " +
            "Projects are the top-level containers for epics, tickets and their accumulated context.",
        Tags = ["project", "project-management", "work-tracking", "portfolio", "lifecycle", "create", "read", "write", "update", "delete", "summary"],
        Categories = [ProjectManagementCapabilityIds.Category],
        Inputs = ["project-management"],
        Outputs = ["project", "project-summary"],
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite],
        Version = "1.0.0",
        Skills = ["project-management", "project-management-general-workflow"],
        InputSchema = JsonNode.Parse("""
            {
              "type": "object",
              "properties": {
                "action": {
                  "type": "string",
                  "enum": ["create", "get", "list", "update", "delete", "archive", "summary"],
                  "description": "Operation to perform."
                },
                "projectId": { "type": "string", "description": "Project identifier. Optional for get/update/delete/archive/summary (defaults to the primary project)." },
                "name": { "type": "string", "description": "Project name (required for create)." },
                "description": { "type": "string", "description": "Project description." },
                "status": { "type": "string", "enum": ["active", "onHold", "completed", "archived"], "description": "Project status." },
                "tags": { "type": "array", "items": { "type": "string" } },
                "metadata": { "type": "object", "additionalProperties": true },
                "author": { "type": "string", "description": "Optional author recorded in activity history." },
                "page": { "type": "integer", "minimum": 1, "description": "Page number for list (default 1)." },
                "pageSize": { "type": "integer", "minimum": 1, "maximum": 200, "description": "Page size for list (default 50)." }
              },
              "required": ["action"],
              "additionalProperties": false
            }
            """)
    };

    protected override async Task<CapabilityResult> ExecuteActionAsync(
        string action,
        CapabilityInput input,
        CapabilityInvocation invocation,
        ProjectManagementSystem system,
        CancellationToken cancellationToken)
    {
        switch (NormalizeAction(action))
        {
            case "create":
            {
                var project = await system.Projects.CreateProjectAsync(new CreateProjectRequest
                {
                    Name = input.RequireString("name"),
                    Description = input.GetString("description"),
                    Status = input.GetEnum<ProjectStatus>("status") ?? ProjectStatus.Active,
                    Tags = input.GetStringList("tags"),
                    Metadata = input.GetMetadata("metadata"),
                    Author = input.GetString("author")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("project", project)));
            }
            case "get":
            {
                var projectId = await ResolveProjectIdAsync(input, system, cancellationToken).ConfigureAwait(false);
                var project = await system.Projects.GetProjectAsync(projectId, cancellationToken).ConfigureAwait(false)
                    ?? throw new EntityNotFoundException("Project", projectId);
                return CapabilityResult.Ok(JsonOutput.Object(("project", project)));
            }
            case "list":
            {
                var projects = await system.Projects.GetProjectsAsync(cancellationToken).ConfigureAwait(false);
                var paged = PagedResult<Project>.From(projects, input.GetInt("page", 1), input.GetInt("pageSize", PageRequest.DefaultPageSize));
                return CapabilityResult.Ok(JsonOutput.Paged("projects", paged));
            }
            case "update":
            {
                var projectId = await ResolveProjectIdAsync(input, system, cancellationToken).ConfigureAwait(false);
                var project = await system.Projects.UpdateProjectAsync(new UpdateProjectRequest
                {
                    ProjectId = projectId,
                    Name = input.GetString("name"),
                    Description = input.GetString("description"),
                    Status = input.GetEnum<ProjectStatus>("status"),
                    Tags = input.GetStringList("tags"),
                    Metadata = input.GetMetadata("metadata"),
                    Author = input.GetString("author")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("project", project)));
            }
            case "delete":
            case "remove":
            {
                var projectId = await ResolveProjectIdAsync(input, system, cancellationToken).ConfigureAwait(false);
                await system.Projects.DeleteProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("deleted", true), ("projectId", projectId)));
            }
            case "archive":
            {
                var projectId = await ResolveProjectIdAsync(input, system, cancellationToken).ConfigureAwait(false);
                await system.Projects.ArchiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
                var project = await system.Projects.GetProjectAsync(projectId, cancellationToken).ConfigureAwait(false)
                    ?? throw new EntityNotFoundException("Project", projectId);
                return CapabilityResult.Ok(JsonOutput.Object(("project", project)));
            }
            case "summary":
            case "status":
            {
                var projectId = await ResolveProjectIdAsync(input, system, cancellationToken).ConfigureAwait(false);
                var summary = await system.Projects.GetProjectSummaryAsync(projectId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("summary", summary)));
            }
            default:
                throw UnsupportedAction(Id, action, "create", "get", "list", "update", "delete", "archive", "summary");
        }
    }

    private static Task<string> ResolveProjectIdAsync(CapabilityInput input, ProjectManagementSystem system, CancellationToken cancellationToken) =>
        ProjectDefaults.RequireProjectIdAsync(system, input.GetString("projectId"), cancellationToken);
}
