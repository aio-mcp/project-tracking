using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Plugin.Capabilities;

/// <summary>Grouped ticket-context capability: add, update, delete, get, list and search context entries.</summary>
public sealed class ContextCapability : ProjectManagementCapabilityBase
{
    public const string Id = ProjectManagementCapabilityIds.Context;

    public ContextCapability()
    {
    }

    public ContextCapability(Func<IPluginContext, ProjectManagementSystem> systems)
        : base(systems)
    {
    }

    public override CapabilityDescriptor Describe() => new()
    {
        Id = Id,
        Name = "Manage Ticket Context",
        Description =
            "Maintain structured, independently addressable persistent context on tickets (research findings, decisions, constraints, discoveries, " +
            "measurements, references, test results and more). Actions: add, update, delete, get, list (all context for a ticket), " +
            "search (filter by types/tags/importance and rank by relevance to a query).",
        Tags = ["context", "ticket-context", "research", "decisions", "findings", "knowledge", "project-management", "create", "read", "write", "update", "delete", "search"],
        Categories = [ProjectManagementCapabilityIds.Category],
        Inputs = ["project-management"],
        Outputs = ["ticket-context"],
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite],
        Version = "1.0.0",
        Skills = ["project-management-context", "project-management", "project-management-software-workflow", "project-management-general-workflow"],
        InputSchema = JsonNode.Parse("""
            {
              "type": "object",
              "properties": {
                "action": {
                  "type": "string",
                  "enum": ["add", "update", "delete", "get", "list", "search"],
                  "description": "Operation to perform."
                },
                "contextId": { "type": "string", "description": "Context entry id for get/update/delete." },
                "ticketId": { "type": "string", "description": "Ticket id (required for add/list/search)." },
                "type": { "type": "string", "description": "Context type; built-ins include General, Research, Decision, TechnicalNote, Requirement, Constraint, Discovery, Blocker, ImplementationDetail, TestResult, Measurement, Reference, LessonLearned. Custom values are allowed." },
                "title": { "type": "string", "description": "Context entry title (required for add)." },
                "content": { "type": "string", "description": "Context entry content (required for add)." },
                "source": { "type": "string", "description": "Information source (URL, document, instrument, person...)." },
                "clearSource": { "type": "boolean", "description": "Clear source on update." },
                "createdBy": { "type": "string", "description": "Author of the context entry." },
                "author": { "type": "string", "description": "Author recorded for updates." },
                "importance": { "type": "string", "enum": ["low", "normal", "high", "critical"] },
                "tags": { "type": "array", "items": { "type": "string" } },
                "metadata": { "type": "object", "additionalProperties": true },
                "relatedResourceIds": { "type": "array", "items": { "type": "string" }, "description": "Resource associations on the same ticket related to this context." },
                "query": { "type": "string", "description": "Search query for search." },
                "types": { "type": "array", "items": { "type": "string" }, "description": "Context type filter for search." },
                "minImportance": { "type": "string", "enum": ["low", "normal", "high", "critical"], "description": "Minimum importance for search." },
                "limit": { "type": "integer", "minimum": 1, "maximum": 500, "description": "Maximum results for search." }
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
            case "add":
            {
                var entry = await system.Context.AddAsync(new AddTicketContextRequest
                {
                    TicketId = input.RequireString("ticketId"),
                    Type = input.GetString("type"),
                    Title = input.RequireString("title"),
                    Content = input.RequireString("content"),
                    Source = input.GetString("source"),
                    CreatedBy = input.GetString("createdBy"),
                    Importance = input.GetEnum<ContextImportance>("importance") ?? ContextImportance.Normal,
                    Tags = input.GetStringList("tags"),
                    Metadata = input.GetMetadata("metadata"),
                    RelatedResourceIds = input.GetStringList("relatedResourceIds")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("context", entry)));
            }
            case "update":
            {
                var entry = await system.Context.UpdateAsync(new UpdateTicketContextRequest
                {
                    ContextId = input.RequireString("contextId"),
                    Type = input.GetString("type"),
                    Title = input.GetString("title"),
                    Content = input.GetString("content"),
                    Source = input.GetString("source"),
                    ClearSource = input.GetBool("clearSource"),
                    Importance = input.GetEnum<ContextImportance>("importance"),
                    Tags = input.GetStringList("tags"),
                    Metadata = input.GetMetadata("metadata"),
                    RelatedResourceIds = input.GetStringList("relatedResourceIds"),
                    Author = input.GetString("author") ?? input.GetString("createdBy")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("context", entry)));
            }
            case "delete":
            case "remove":
            {
                var contextId = input.RequireString("contextId");
                await system.Context.DeleteAsync(contextId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("deleted", true), ("contextId", contextId)));
            }
            case "get":
            {
                var contextId = input.RequireString("contextId");
                var entry = await system.Context.GetAsync(contextId, cancellationToken).ConfigureAwait(false)
                    ?? throw new EntityNotFoundException("TicketContextEntry", contextId);
                return CapabilityResult.Ok(JsonOutput.Object(("context", entry)));
            }
            case "list":
            {
                var ticketId = input.RequireString("ticketId");
                var entries = await system.Context.GetByTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("ticketId", ticketId), ("context", entries), ("count", entries.Count)));
            }
            case "search":
            case "relevant":
            {
                var ticketId = input.RequireString("ticketId");
                var entries = await system.Context.SearchAsync(new TicketContextSearchRequest
                {
                    TicketId = ticketId,
                    Query = input.GetString("query"),
                    Types = input.GetStringList("types"),
                    Tags = input.GetStringList("tags"),
                    Importance = input.GetEnum<ContextImportance>("importance"),
                    MinImportance = input.GetEnum<ContextImportance>("minImportance"),
                    Limit = input.GetInt("limit")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("ticketId", ticketId), ("context", entries), ("count", entries.Count)));
            }
            default:
                throw UnsupportedAction(Id, action, "add", "update", "delete", "get", "list", "search");
        }
    }
}
