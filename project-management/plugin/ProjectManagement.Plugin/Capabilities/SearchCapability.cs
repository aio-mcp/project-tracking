using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Plugin.Capabilities;

/// <summary>Unified search capability across projects, epics, tickets, comments, context entries and resources.</summary>
public sealed class SearchCapability : ProjectManagementCapabilityBase
{
    public const string Id = ProjectManagementCapabilityIds.Search;

    public SearchCapability()
    {
    }

    public SearchCapability(Func<IPluginContext, ProjectManagementSystem> systems)
        : base(systems)
    {
    }

    public override CapabilityDescriptor Describe() => new()
    {
        Id = Id,
        Name = "Search Project Management Data",
        Description =
            "Search across projects, epics, tickets, comments, ticket context and resources with text, status, priority, tags, entity type and " +
            "project filters; results are ranked and paginated. Use action 'search' for unified search or projects/epics/tickets/context/comments/resources " +
            "as shorthand for a single entity type.",
        Tags = ["search", "query", "find", "filter", "project", "epic", "ticket", "context", "comments", "resources", "project-management", "read"],
        Categories = [ProjectManagementCapabilityIds.Category],
        Inputs = ["project-management"],
        Outputs = ["search-results"],
        Permissions = [AioPermission.FileSystemRead],
        Version = "1.0.0",
        Skills = ["project-management", "project-management-context"],
        InputSchema = JsonNode.Parse("""
            {
              "type": "object",
              "properties": {
                "action": {
                  "type": "string",
                  "enum": ["search", "projects", "epics", "tickets", "context", "comments", "resources"],
                  "description": "Unified search or a single-entity-type search."
                },
                "projectId": { "type": "string", "description": "Restrict search to a project; defaults to the primary project." },
                "allProjects": { "type": "boolean", "description": "When true, search across all projects." },
                "query": { "type": "string", "description": "Text query; all terms must match." },
                "entityTypes": {
                  "type": "array",
                  "items": { "type": "string", "enum": ["project", "epic", "ticket", "comment", "context", "resource"] },
                  "description": "Entity type filter for unified search."
                },
                "status": { "type": "string", "description": "Status filter matching entity status names (for example active, completed, inProgress, blocked)." },
                "priority": { "type": "string", "enum": ["low", "normal", "high", "critical"] },
                "tags": { "type": "array", "items": { "type": "string" }, "description": "All specified tags must be present." },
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
        IReadOnlyList<SearchEntityType>? entityTypes;
        switch (NormalizeAction(action))
        {
            case "search":
                entityTypes = input.GetEnumList<SearchEntityType>("entityTypes");
                break;
            case "projects":
                entityTypes = [SearchEntityType.Project];
                break;
            case "epics":
                entityTypes = [SearchEntityType.Epic];
                break;
            case "tickets":
                entityTypes = [SearchEntityType.Ticket];
                break;
            case "context":
                entityTypes = [SearchEntityType.Context];
                break;
            case "comments":
                entityTypes = [SearchEntityType.Comment];
                break;
            case "resources":
                entityTypes = [SearchEntityType.Resource];
                break;
            default:
                throw UnsupportedAction(Id, action, "search", "projects", "epics", "tickets", "context", "comments", "resources");
        }

        var projectId = input.GetString("projectId");
        if (input.GetBool("allProjects"))
        {
            projectId = null;
        }
        else if (string.IsNullOrWhiteSpace(projectId))
        {
            projectId = await ProjectDefaults.TryGetDefaultProjectIdAsync(system, cancellationToken).ConfigureAwait(false);
        }

        var paged = await system.Search.SearchAsync(new ProjectSearchRequest
        {
            ProjectId = string.IsNullOrWhiteSpace(projectId) ? null : projectId,
            EntityTypes = entityTypes,
            Query = input.GetString("query"),
            Status = input.GetString("status"),
            Priority = input.GetEnum<Priority>("priority"),
            Tags = input.GetStringList("tags"),
            Page = input.GetInt("page", 1),
            PageSize = input.GetInt("pageSize", PageRequest.DefaultPageSize)
        }, cancellationToken).ConfigureAwait(false);

        return CapabilityResult.Ok(JsonOutput.Paged("results", paged));
    }
}
