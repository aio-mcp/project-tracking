using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Plugin.Capabilities;

/// <summary>Grouped comment capability: add, update, delete and list comments on projects, epics or tickets.</summary>
public sealed class CommentCapability : ProjectManagementCapabilityBase
{
    public const string Id = ProjectManagementCapabilityIds.Comment;

    public CommentCapability()
    {
    }

    public CommentCapability(Func<IPluginContext, ProjectManagementSystem> systems)
        : base(systems)
    {
    }

    public override CapabilityDescriptor Describe() => new()
    {
        Id = Id,
        Name = "Manage Comments",
        Description =
            "Add, edit, delete and list conversational comments attached to a project, epic or ticket. " +
            "Comments capture discussion history; structured findings and decisions belong in ticket context instead.",
        Tags = ["comment", "discussion", "conversation", "history", "project-management", "create", "read", "write", "update", "delete"],
        Categories = [ProjectManagementCapabilityIds.Category],
        Inputs = ["project-management"],
        Outputs = ["comment"],
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite],
        Version = "1.0.0",
        Skills = ["project-management", "project-management-software-workflow", "project-management-general-workflow"],
        InputSchema = JsonNode.Parse("""
            {
              "type": "object",
              "properties": {
                "action": { "type": "string", "enum": ["add", "update", "delete", "list"], "description": "Operation to perform." },
                "commentId": { "type": "string", "description": "Comment id for update/delete." },
                "targetId": { "type": "string", "description": "Target entity id (project, epic or ticket id); required for add/list." },
                "targetType": { "type": "string", "enum": ["project", "epic", "ticket"], "description": "Target entity type; required for add/list." },
                "author": { "type": "string", "description": "Comment author (human or AI); required for add." },
                "content": { "type": "string", "description": "Comment text; required for add/update." },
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
            case "add":
            {
                var comment = await system.Comments.CreateAsync(new CreateCommentRequest
                {
                    TargetId = input.RequireString("targetId"),
                    TargetType = input.RequireEnum<ProjectItemType>("targetType"),
                    Author = input.RequireString("author"),
                    Content = input.RequireString("content"),
                    Metadata = input.GetMetadata("metadata")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("comment", comment)));
            }
            case "update":
            {
                var comment = await system.Comments.UpdateAsync(new UpdateCommentRequest
                {
                    CommentId = input.RequireString("commentId"),
                    Content = input.RequireString("content"),
                    Metadata = input.GetMetadata("metadata")
                }, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("comment", comment)));
            }
            case "delete":
            case "remove":
            {
                var commentId = input.RequireString("commentId");
                await system.Comments.DeleteAsync(commentId, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("deleted", true), ("commentId", commentId)));
            }
            case "list":
            {
                var targetId = input.RequireString("targetId");
                var targetType = input.RequireEnum<ProjectItemType>("targetType");
                var comments = await system.Comments.GetByTargetAsync(targetId, targetType, cancellationToken).ConfigureAwait(false);
                return CapabilityResult.Ok(JsonOutput.Object(("targetId", targetId), ("targetType", targetType), ("comments", comments), ("count", comments.Count)));
            }
            default:
                throw UnsupportedAction(Id, action, "add", "update", "delete", "list");
        }
    }
}
