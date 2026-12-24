using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Plugin.Capabilities;

/// <summary>Grouped ticket capability: lifecycle, subtasks, dependencies and a composed ticket overview.</summary>
public sealed class TicketCapability : ProjectManagementCapabilityBase
{
    public const string Id = ProjectManagementCapabilityIds.Ticket;

    public TicketCapability()
    {
    }

    public TicketCapability(Func<IPluginContext, ProjectManagementSystem> systems)
        : base(systems)
    {
    }

    public override CapabilityDescriptor Describe() => new()
    {
        Id = Id,
        Name = "Manage Tickets and Subtasks",
        Description =
            "Create, retrieve, list, update, delete and progress tickets; create subtasks and dependencies; and load a full ticket overview. " +
            "Actions: create, get, list (filterable and paginated by status, priority, type, assignee, epic, parent, tags, text), update, delete, " +
            "change-status, create-subtask, get-subtasks (complete hierarchy), add-dependency, remove-dependency, overview " +
            "(ticket plus subtasks, context, comments, resources, status messages and activity).",
        Tags = ["ticket", "task", "subtask", "dependency", "work-item", "project-management", "create", "read", "write", "update", "delete", "overview", "status"],
        Categories = [ProjectManagementCapabilityIds.Category],
        Inputs = ["project-management"],
        Outputs = ["ticket", "ticket-overview"],
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite],
        Version = "1.0.0",
        Skills = ["project-management", "project-management-context", "project-management-software-workflow", "project-management-general-workflow"],
        InputSchema = JsonNode.Parse("""
            {
              "type": "object",
              "properties": {
                "action": {
                  "type": "string",
                  "enum": ["create", "get", "list", "update", "delete", "change-status", "create-subtask", "get-subtasks", "add-dependency", "remove-dependency", "overview"],
                  "description": "Operation to perform."
                },
                "ticketId": { "type": "string", "description": "Ticket identifier (required for get/update/delete/change-status/get-subtasks/dependencies/overview)." },
                "projectId": { "type": "string", "description": "Project identifier. Optional when creating a subtask or when a primary project exists." },
                "epicId": { "type": "string", "description": "Epic to associate the ticket with, or filter for list." },
                "parentTicketId": { "type": "string", "description": "Parent ticket for create or filter for list; parent id alias for create-subtask." },
                "title": { "type": "string", "description": "Ticket title (required for create/create-subtask)." },
                "description": { "type": "string" },
                "status": { "type": "string", "enum": ["backlog", "open", "inProgress", "blocked", "inReview", "completed", "cancelled"] },
                "priority": { "type": "string", "enum": ["low", "normal", "high", "critical"] },
                "type": { "type": "string", "description": "Ticket type; defaults to Task. Built-ins include Bug, Feature, Research, Investigation, Maintenance, Documentation, Design; custom values are allowed." },
                "assignee": { "type": "string", "description": "Assignee for create/update or filter for list." },
                "dueDate": { "type": "string", "format": "date-time" },
                "clearAssignee": { "type": "boolean", "description": "Clear assignee on update." },
                "clearEpicId": { "type": "boolean", "description": "Remove epic association on update." },
                "clearParentTicketId": { "type": "boolean", "description": "Detach from parent ticket on update." },
                "clearDueDate": { "type": "boolean", "description": "Clear due date on update." },
                "dependencyTicketId": { "type": "string", "description": "Ticket this ticket depends on (add-dependency/remove-dependency)." },
                "tags": { "type": "array", "items": { "type": "string" } },
                "metadata": { "type": "object", "additionalProperties": true },
                "author": { "type": "string" },
                "text": { "type": "string", "description": "Text filter for list." },
                "topLevelOnly": { "type": "boolean", "description": "When true, list returns only tickets without a parent ticket." },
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
                var projectId = await ResolveCreateProjectIdAsync(input, system, cancellationToken).ConfigureAwait(false);
                var ticket = await system.Tickets.CreateAsync(new CreateTicketRequest
                {
                    ProjectId = projectId,
                    EpicId = input.GetString("epicId"),
                    ParentTicketId = input.GetString("parentTicketId"),
                    Title = input.RequireString("title"),
                    Description = input.GetString("description"),
                    Status = input.GetEnum<TicketStatus>("status") ?? TicketStatus.Backlog,
                    Priority = input.GetEnum<Priority>("priority") ?? Priority.Normal,
                    Type = input.GetString("type"),
                    Assignee = input.GetString("assignee"),
                    DueDate = input.GetDate("dueDate"),
                    Tags = input.GetStringList("tags"),
                    Metadata = input.GetMetadata("metadata"),
                    Author = input.GetString("author")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("ticket", ticket)));
            }
            case "get":
            {
                var ticketId = input.RequireString("ticketId");
                var ticket = await system.Tickets.GetAsync(ticketId, cancellationToken).ConfigureAwait(false)
                    ?? throw new EntityNotFoundException("Ticket", ticketId);
                return CapabilityResult.Ok(JsonOutput.Object(("ticket", ticket)));
            }
            case "list":
            {
                var projectId = await ProjectDefaults.RequireProjectIdAsync(system, input.GetString("projectId"), cancellationToken).ConfigureAwait(false);
                var paged = await system.Tickets.QueryAsync(new TicketQuery
                {
                    ProjectId = projectId,
                    EpicId = input.GetString("epicId"),
                    ParentTicketId = input.GetString("parentTicketId"),
                    TopLevelOnly = input.GetBool("topLevelOnly") ? true : null,
                    Status = input.GetEnum<TicketStatus>("status"),
                    Priority = input.GetEnum<Priority>("priority"),
                    Type = input.GetString("type"),
                    Assignee = input.GetString("assignee"),
                    Tags = input.GetStringList("tags"),
                    Text = input.GetQuery(),
                    Page = input.GetInt("page", 1),
                    PageSize = input.GetInt("pageSize", PageRequest.DefaultPageSize)
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Paged("tickets", paged));
            }
            case "update":
            {
                var ticket = await system.Tickets.UpdateAsync(new UpdateTicketRequest
                {
                    TicketId = input.RequireString("ticketId"),
                    Title = input.GetString("title"),
                    Description = input.GetString("description"),
                    Status = input.GetEnum<TicketStatus>("status"),
                    Priority = input.GetEnum<Priority>("priority"),
                    Type = input.GetString("type"),
                    Assignee = input.GetString("assignee"),
                    ClearAssignee = input.GetBool("clearAssignee"),
                    EpicId = input.GetString("epicId"),
                    ClearEpicId = input.GetBool("clearEpicId"),
                    ParentTicketId = input.GetString("parentTicketId"),
                    ClearParentTicketId = input.GetBool("clearParentTicketId"),
                    DueDate = input.GetDate("dueDate"),
                    ClearDueDate = input.GetBool("clearDueDate"),
                    Tags = input.GetStringList("tags"),
                    Metadata = input.GetMetadata("metadata"),
                    Author = input.GetString("author")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("ticket", ticket)));
            }
            case "delete":
            case "remove":
            {
                var ticketId = input.RequireString("ticketId");
                await system.Tickets.DeleteAsync(ticketId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("deleted", true), ("ticketId", ticketId)));
            }
            case "changestatus":
            {
                var ticketId = input.RequireString("ticketId");
                var status = input.RequireEnum<TicketStatus>("status");
                var ticket = await system.Tickets.ChangeStatusAsync(ticketId, status, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("ticket", ticket)));
            }
            case "createsubtask":
            {
                var parentId = input.GetString("parentTicketId") ?? input.GetString("ticketId");
                if (string.IsNullOrWhiteSpace(parentId))
                {
                    throw new CapabilityInputException("Argument 'parentTicketId' is required to create a subtask.");
                }

                var ticket = await system.Tickets.CreateSubtaskAsync(parentId, new CreateTicketRequest
                {
                    ProjectId = input.GetString("projectId") ?? string.Empty,
                    EpicId = input.GetString("epicId"),
                    Title = input.RequireString("title"),
                    Description = input.GetString("description"),
                    Status = input.GetEnum<TicketStatus>("status") ?? TicketStatus.Backlog,
                    Priority = input.GetEnum<Priority>("priority") ?? Priority.Normal,
                    Type = input.GetString("type"),
                    Assignee = input.GetString("assignee"),
                    DueDate = input.GetDate("dueDate"),
                    Tags = input.GetStringList("tags"),
                    Metadata = input.GetMetadata("metadata"),
                    Author = input.GetString("author")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("ticket", ticket)));
            }
            case "getsubtasks":
            case "subtasks":
            {
                var ticketId = input.RequireString("ticketId");
                var subtasks = await system.Tickets.GetSubtasksAsync(ticketId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("ticketId", ticketId), ("subtasks", subtasks), ("count", subtasks.Count)));
            }
            case "adddependency":
            {
                var ticket = await system.Tickets.AddDependencyAsync(
                    input.RequireString("ticketId"),
                    input.RequireString("dependencyTicketId"),
                    cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("ticket", ticket)));
            }
            case "removedependency":
            {
                var ticket = await system.Tickets.RemoveDependencyAsync(
                    input.RequireString("ticketId"),
                    input.RequireString("dependencyTicketId"),
                    cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("ticket", ticket)));
            }
            case "overview":
            {
                var ticketId = input.RequireString("ticketId");
                var ticket = await system.Tickets.GetAsync(ticketId, cancellationToken).ConfigureAwait(false)
                    ?? throw new EntityNotFoundException("Ticket", ticketId);
                var subtasks = await system.Tickets.GetSubtasksAsync(ticketId, cancellationToken).ConfigureAwait(false);
                var context = await system.Context.GetByTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
                var comments = await system.Comments.GetByTargetAsync(ticketId, ProjectItemType.Ticket, cancellationToken).ConfigureAwait(false);
                var resources = await system.Resources.GetByTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
                var statusMessages = await system.StatusMessages.GetByTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
                var activity = await system.Activity.GetByTargetAsync(ticketId, ProjectItemType.Ticket, cancellationToken).ConfigureAwait(false);

                return CapabilityResult.Ok(JsonOutput.Object(
                    ("ticket", ticket),
                    ("subtasks", subtasks),
                    ("context", context),
                    ("comments", comments),
                    ("resources", resources),
                    ("statusMessages", statusMessages),
                    ("activity", activity)));
            }
            default:
                throw UnsupportedAction(Id, action,
                    "create", "get", "list", "update", "delete", "change-status", "create-subtask", "get-subtasks",
                    "add-dependency", "remove-dependency", "overview");
        }
    }

    private static async Task<string> ResolveCreateProjectIdAsync(
        CapabilityInput input,
        ProjectManagementSystem system,
        CancellationToken cancellationToken)
    {
        var projectId = input.GetString("projectId");
        var parentTicketId = input.GetString("parentTicketId");
        var epicId = input.GetString("epicId");

        if (string.IsNullOrWhiteSpace(projectId) && !string.IsNullOrWhiteSpace(parentTicketId))
        {
            var parent = await system.Tickets.GetAsync(parentTicketId.Trim(), cancellationToken).ConfigureAwait(false)
                ?? throw new EntityNotFoundException("Ticket", parentTicketId);
            projectId = parent.ProjectId;
        }

        if (string.IsNullOrWhiteSpace(projectId) && !string.IsNullOrWhiteSpace(epicId))
        {
            var epic = await system.Epics.GetAsync(epicId.Trim(), cancellationToken).ConfigureAwait(false)
                ?? throw new EntityNotFoundException("Epic", epicId);
            projectId = epic.ProjectId;
        }

        return await ProjectDefaults.RequireProjectIdAsync(system, projectId, cancellationToken).ConfigureAwait(false);
    }
}
