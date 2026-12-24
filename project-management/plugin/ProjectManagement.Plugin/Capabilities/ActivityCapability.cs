using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Plugin.Capabilities;

/// <summary>Activity-history capability: list (filterable/paginated) and get append-only activity entries.</summary>
public sealed class ActivityCapability : ProjectManagementCapabilityBase
{
    public const string Id = ProjectManagementCapabilityIds.Activity;

    public ActivityCapability()
    {
    }

    public ActivityCapability(Func<IPluginContext, ProjectManagementSystem> systems)
        : base(systems)
    {
    }

    public override CapabilityDescriptor Describe() => new()
    {
        Id = Id,
        Name = "Retrieve Activity History",
        Description =
            "Retrieve append-only project activity history. Actions: list (filter by project, target, target type, activity types, author and date range; " +
            "paginated) and get (single activity entry by id).",
        Tags = ["activity", "history", "audit", "timeline", "log", "project-management", "read"],
        Categories = [ProjectManagementCapabilityIds.Category],
        Inputs = ["project-management"],
        Outputs = ["activity"],
        Permissions = [AioPermission.FileSystemRead],
        Version = "1.0.0",
        Skills = ["project-management", "project-management-context"],
        InputSchema = JsonNode.Parse("""
            {
              "type": "object",
              "properties": {
                "action": { "type": "string", "enum": ["list", "get"], "description": "Operation to perform." },
                "activityId": { "type": "string", "description": "Activity entry id for get." },
                "projectId": { "type": "string", "description": "Filter by project; defaults to the primary project when targetId is omitted." },
                "targetId": { "type": "string", "description": "Filter by target entity id (project, epic or ticket)." },
                "targetType": { "type": "string", "enum": ["project", "epic", "ticket"] },
                "activityTypes": { "type": "array", "items": { "type": "string" }, "description": "Activity type filter such as ticket.status_changed, context.added, comment.added." },
                "author": { "type": "string" },
                "from": { "type": "string", "format": "date-time" },
                "to": { "type": "string", "format": "date-time" },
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
            case "list":
            case "history":
            {
                var targetId = input.GetString("targetId");
                var projectId = input.GetString("projectId");
                if (string.IsNullOrWhiteSpace(targetId) && string.IsNullOrWhiteSpace(projectId))
                {
                    projectId = await ProjectDefaults.RequireProjectIdAsync(system, null, cancellationToken).ConfigureAwait(false);
                }

                var paged = await system.Activity.QueryAsync(new ActivityQuery
                {
                    ProjectId = string.IsNullOrWhiteSpace(projectId) ? null : projectId,
                    TargetId = targetId,
                    TargetType = input.GetEnum<ProjectItemType>("targetType"),
                    ActivityTypes = input.GetStringList("activityTypes"),
                    Author = input.GetString("author"),
                    From = input.GetDate("from"),
                    To = input.GetDate("to"),
                    Page = input.GetInt("page", 1),
                    PageSize = input.GetInt("pageSize", PageRequest.DefaultPageSize)
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Paged("activity", paged));
            }
            case "get":
            {
                var activityId = input.RequireString("activityId");
                var entry = await system.Activity.GetAsync(activityId, cancellationToken).ConfigureAwait(false)
                    ?? throw new EntityNotFoundException("ActivityEntry", activityId);
                return CapabilityResult.Ok(JsonOutput.Object(("activity", entry)));
            }
            default:
                throw UnsupportedAction(Id, action, "list", "get");
        }
    }
}
