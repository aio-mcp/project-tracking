using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Plugin.Capabilities;

/// <summary>Grouped epic capability: create, get, list, update, delete and progress.</summary>
public sealed class EpicCapability : ProjectManagementCapabilityBase
{
    public const string Id = ProjectManagementCapabilityIds.Epic;

    public EpicCapability()
    {
    }

    public EpicCapability(Func<IPluginContext, ProjectManagementSystem> systems)
        : base(systems)
    {
    }

    public override CapabilityDescriptor Describe() => new()
    {
        Id = Id,
        Name = "Manage Epics",
        Description =
            "Create and manage epics (larger objectives containing related tickets). Actions: create, get, list (filterable and paginated), " +
            "update, delete (unlinks tickets) and progress (calculated from associated tickets).",
        Tags = ["epic", "project-management", "objective", "milestone", "progress", "create", "read", "write", "update", "delete"],
        Categories = [ProjectManagementCapabilityIds.Category],
        Inputs = ["project-management"],
        Outputs = ["epic", "epic-progress"],
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite],
        Version = "1.0.0",
        Skills = ["project-management", "project-management-general-workflow"],
        InputSchema = JsonNode.Parse("""
            {
              "type": "object",
              "properties": {
                "action": {
                  "type": "string",
                  "enum": ["create", "get", "list", "update", "delete", "progress"],
                  "description": "Operation to perform."
                },
                "epicId": { "type": "string", "description": "Epic identifier (required for get/update/delete/progress)." },
                "projectId": { "type": "string", "description": "Project identifier. Defaults to the primary project." },
                "title": { "type": "string", "description": "Epic title (required for create)." },
                "description": { "type": "string" },
                "status": { "type": "string", "enum": ["backlog", "open", "inProgress", "blocked", "inReview", "completed", "cancelled"] },
                "priority": { "type": "string", "enum": ["low", "normal", "high", "critical"] },
                "startDate": { "type": "string", "format": "date-time" },
                "dueDate": { "type": "string", "format": "date-time" },
                "clearStartDate": { "type": "boolean", "description": "Clear startDate on update." },
                "clearDueDate": { "type": "boolean", "description": "Clear dueDate on update." },
                "tags": { "type": "array", "items": { "type": "string" } },
                "metadata": { "type": "object", "additionalProperties": true },
                "author": { "type": "string" },
                "text": { "type": "string", "description": "Text filter for list actions." },
                "page": { "type": "integer", "minimum": 1 },
                "pageSize": { "type": "integer", "minimum": 1, "maximum": 200 }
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
                var projectId = await ProjectDefaults.RequireProjectIdAsync(system, input.GetString("projectId"), cancellationToken).ConfigureAwait(false);
                var epic = await system.Epics.CreateAsync(new CreateEpicRequest
                {
                    ProjectId = projectId,
                    Title = input.RequireString("title"),
                    Description = input.GetString("description"),
                    Status = input.GetEnum<TicketStatus>("status") ?? TicketStatus.Backlog,
                    Priority = input.GetEnum<Priority>("priority") ?? Priority.Normal,
                    StartDate = input.GetDate("startDate"),
                    DueDate = input.GetDate("dueDate"),
                    Tags = input.GetStringList("tags"),
                    Metadata = input.GetMetadata("metadata"),
                    Author = input.GetString("author")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("epic", epic)));
            }
            case "get":
            {
                var epicId = input.RequireString("epicId");
                var epic = await system.Epics.GetAsync(epicId, cancellationToken).ConfigureAwait(false)
                    ?? throw new EntityNotFoundException("Epic", epicId);
                return CapabilityResult.Ok(JsonOutput.Object(("epic", epic)));
            }
            case "list":
            {
                var projectId = await ProjectDefaults.RequireProjectIdAsync(system, input.GetString("projectId"), cancellationToken).ConfigureAwait(false);
                var paged = await system.Epics.QueryAsync(new EpicQuery
                {
                    ProjectId = projectId,
                    Status = input.GetEnum<TicketStatus>("status"),
                    Priority = input.GetEnum<Priority>("priority"),
                    Tags = input.GetStringList("tags"),
                    Text = input.GetQuery(),
                    Page = input.GetInt("page", 1),
                    PageSize = input.GetInt("pageSize", PageRequest.DefaultPageSize)
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Paged("epics", paged));
            }
            case "update":
            {
                var epicId = input.RequireString("epicId");
                var epic = await system.Epics.UpdateAsync(new UpdateEpicRequest
                {
                    EpicId = epicId,
                    Title = input.GetString("title"),
                    Description = input.GetString("description"),
                    Status = input.GetEnum<TicketStatus>("status"),
                    Priority = input.GetEnum<Priority>("priority"),
                    StartDate = input.GetDate("startDate"),
                    DueDate = input.GetDate("dueDate"),
                    ClearStartDate = input.GetBool("clearStartDate"),
                    ClearDueDate = input.GetBool("clearDueDate"),
                    Tags = input.GetStringList("tags"),
                    Metadata = input.GetMetadata("metadata"),
                    Author = input.GetString("author")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("epic", epic)));
            }
            case "delete":
            case "remove":
            {
                var epicId = input.RequireString("epicId");
                await system.Epics.DeleteAsync(epicId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("deleted", true), ("epicId", epicId)));
            }
            case "progress":
            {
                var epicId = input.RequireString("epicId");
                var progress = await system.Epics.GetProgressAsync(epicId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("progress", progress)));
            }
            default:
                throw UnsupportedAction(Id, action, "create", "get", "list", "update", "delete", "progress");
        }
    }
}
