using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Plugin.Capabilities;

/// <summary>Grouped resource-association capability: associate, update, remove, get and list external resources on tickets.</summary>
public sealed class ResourceCapability : ProjectManagementCapabilityBase
{
    public const string Id = ProjectManagementCapabilityIds.Resource;

    public ResourceCapability()
    {
    }

    public ResourceCapability(Func<IPluginContext, ProjectManagementSystem> systems)
        : base(systems)
    {
    }

    public override CapabilityDescriptor Describe() => new()
    {
        Id = Id,
        Name = "Manage Ticket Resources",
        Description =
            "Associate external resources with tickets and manage those associations. Resources are generic (source files, documents, images, " +
            "URLs, research papers, reports, datasets, design files, measurement records) described by resourceType, name, optional uri and metadata. " +
            "Actions: associate, update, remove, get, list.",
        Tags = ["resource", "file", "document", "artifact", "uri", "dataset", "reference", "project-management", "create", "read", "write", "update", "delete"],
        Categories = [ProjectManagementCapabilityIds.Category],
        Inputs = ["project-management"],
        Outputs = ["resource"],
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite],
        Version = "1.0.0",
        Skills = ["project-management-context", "project-management-software-workflow", "project-management-general-workflow"],
        InputSchema = JsonNode.Parse("""
            {
              "type": "object",
              "properties": {
                "action": { "type": "string", "enum": ["associate", "update", "remove", "get", "list"], "description": "Operation to perform." },
                "resourceId": { "type": "string", "description": "Resource association id for update/remove/get." },
                "ticketId": { "type": "string", "description": "Ticket id (required for associate/list)." },
                "resourceType": { "type": "string", "description": "Resource type such as source-file, document, image, url, dataset, report, measurement, branch, commit; custom values allowed." },
                "name": { "type": "string", "description": "Resource name (required for associate)." },
                "uri": { "type": "string", "description": "Optional URI, path or locator (not necessarily a filesystem path)." },
                "clearUri": { "type": "boolean", "description": "Clear uri on update." },
                "description": { "type": "string" },
                "clearDescription": { "type": "boolean", "description": "Clear description on update." },
                "metadata": { "type": "object", "additionalProperties": true },
                "author": { "type": "string" }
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
            case "associate":
            case "add":
            {
                var resource = await system.Resources.AssociateAsync(new AssociateResourceRequest
                {
                    TicketId = input.RequireString("ticketId"),
                    ResourceType = input.RequireString("resourceType"),
                    Name = input.RequireString("name"),
                    Uri = input.GetString("uri"),
                    Description = input.GetString("description"),
                    Metadata = input.GetMetadata("metadata"),
                    Author = input.GetString("author")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("resource", resource)));
            }
            case "update":
            {
                var resource = await system.Resources.UpdateAsync(new UpdateResourceRequest
                {
                    ResourceId = input.RequireString("resourceId"),
                    ResourceType = input.GetString("resourceType"),
                    Name = input.GetString("name"),
                    Uri = input.GetString("uri"),
                    ClearUri = input.GetBool("clearUri"),
                    Description = input.GetString("description"),
                    ClearDescription = input.GetBool("clearDescription"),
                    Metadata = input.GetMetadata("metadata"),
                    Author = input.GetString("author")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("resource", resource)));
            }
            case "remove":
            case "delete":
            {
                var resourceId = input.RequireString("resourceId");
                await system.Resources.RemoveAsync(resourceId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("removed", true), ("resourceId", resourceId)));
            }
            case "get":
            {
                var resourceId = input.RequireString("resourceId");
                var resource = await system.Resources.GetAsync(resourceId, cancellationToken).ConfigureAwait(false)
                    ?? throw new EntityNotFoundException("ResourceAssociation", resourceId);
                return CapabilityResult.Ok(JsonOutput.Object(("resource", resource)));
            }
            case "list":
            {
                var ticketId = input.RequireString("ticketId");
                var resources = await system.Resources.GetByTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("ticketId", ticketId), ("resources", resources), ("count", resources.Count)));
            }
            default:
                throw UnsupportedAction(Id, action, "associate", "update", "remove", "get", "list");
        }
    }
}
