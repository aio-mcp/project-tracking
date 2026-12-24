using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Contracts;

namespace ProjectManagement.Plugin.Capabilities;

/// <summary>Grouped status-message capability: create, update, delete and list progress updates.</summary>
public sealed class StatusMessageCapability : ProjectManagementCapabilityBase
{
    public const string Id = ProjectManagementCapabilityIds.Status;

    public StatusMessageCapability()
    {
    }

    public StatusMessageCapability(Func<IPluginContext, ProjectManagementSystem> systems)
        : base(systems)
    {
    }

    public override CapabilityDescriptor Describe() => new()
    {
        Id = Id,
        Name = "Manage Status Messages",
        Description =
            "Create, update, delete and list progress-reporting status messages for a project or ticket (for example blocked, awaiting approval, " +
            "milestone completed). Status messages are distinct from comments and structured context.",
        Tags = ["status", "status-message", "progress", "update", "report", "blocked", "milestone", "project-management", "create", "read", "write", "update", "delete"],
        Categories = [ProjectManagementCapabilityIds.Category],
        Inputs = ["project-management"],
        Outputs = ["status-message"],
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite],
        Version = "1.0.0",
        Skills = ["project-management", "project-management-software-workflow", "project-management-general-workflow"],
        InputSchema = JsonNode.Parse("""
            {
              "type": "object",
              "properties": {
                "action": { "type": "string", "enum": ["create", "update", "delete", "list"], "description": "Operation to perform." },
                "messageId": { "type": "string", "description": "Status message id for update/delete." },
                "projectId": { "type": "string", "description": "Project id; defaults to the primary project when ticketId is omitted." },
                "ticketId": { "type": "string", "description": "Optional ticket id to associate the status message with. Required for ticket-scoped list." },
                "author": { "type": "string", "description": "Author of the message; required for create." },
                "message": { "type": "string", "description": "Status message text; required for create." },
                "status": { "type": "string", "description": "Status label such as update, blocked, in_progress, awaiting_approval, on_hold, completed, cancelled, or a custom value." },
                "metadata": { "type": "object", "additionalProperties": true }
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
            case "add":
            {
                var ticketId = input.GetString("ticketId");
                var projectId = input.GetString("projectId");
                if (string.IsNullOrWhiteSpace(ticketId))
                {
                    projectId = await ProjectDefaults.RequireProjectIdAsync(system, projectId, cancellationToken).ConfigureAwait(false);
                }

                var message = await system.StatusMessages.CreateAsync(new CreateStatusMessageRequest
                {
                    ProjectId = projectId,
                    TicketId = ticketId,
                    Author = input.RequireString("author"),
                    Message = input.RequireString("message"),
                    Status = input.GetString("status"),
                    Metadata = input.GetMetadata("metadata")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("statusMessage", message)));
            }
            case "update":
            {
                var message = await system.StatusMessages.UpdateAsync(new UpdateStatusMessageRequest
                {
                    MessageId = input.RequireString("messageId"),
                    Message = input.GetString("message"),
                    Status = input.GetString("status"),
                    Author = input.GetString("author"),
                    Metadata = input.GetMetadata("metadata")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("statusMessage", message)));
            }
            case "delete":
            case "remove":
            {
                var messageId = input.RequireString("messageId");
                await system.StatusMessages.DeleteAsync(messageId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("deleted", true), ("messageId", messageId)));
            }
            case "list":
            {
                var ticketId = input.GetString("ticketId");
                if (!string.IsNullOrWhiteSpace(ticketId))
                {
                    var ticketMessages = await system.StatusMessages.GetByTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
                    return CapabilityResult.Ok(JsonOutput.Object(("ticketId", ticketId), ("statusMessages", ticketMessages), ("count", ticketMessages.Count)));
                }

                var projectId = await ProjectDefaults.RequireProjectIdAsync(system, input.GetString("projectId"), cancellationToken).ConfigureAwait(false);
                var projectMessages = await system.StatusMessages.GetByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("projectId", projectId), ("statusMessages", projectMessages), ("count", projectMessages.Count)));
            }
            default:
                throw UnsupportedAction(Id, action, "create", "update", "delete", "list");
        }
    }
}
