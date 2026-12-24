using System.Text.Json;
using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Sdk.Contracts;

public sealed record AddTicketContextRequest
{
    public required string TicketId { get; init; }
    /// <summary>Context type. Defaults to General; custom values are allowed.</summary>
    public string? Type { get; init; }
    public required string Title { get; init; }
    public required string Content { get; init; }
    public string? Source { get; init; }
    public string? CreatedBy { get; init; }
    public ContextImportance Importance { get; init; } = ContextImportance.Normal;
    public IReadOnlyList<string>? Tags { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
    public IReadOnlyList<string>? RelatedResourceIds { get; init; }
}

public sealed record UpdateTicketContextRequest
{
    public required string ContextId { get; init; }
    public string? Type { get; init; }
    public string? Title { get; init; }
    public string? Content { get; init; }
    public string? Source { get; init; }
    public bool ClearSource { get; init; }
    public ContextImportance? Importance { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
    public IReadOnlyList<string>? RelatedResourceIds { get; init; }
    public string? Author { get; init; }
}

public sealed record TicketContextSearchRequest
{
    public required string TicketId { get; init; }
    public string? Query { get; init; }
    public IReadOnlyList<string>? Types { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public ContextImportance? Importance { get; init; }
    public ContextImportance? MinImportance { get; init; }
    public int? Limit { get; init; }
}

public sealed record CreateCommentRequest
{
    public required string TargetId { get; init; }
    public ProjectItemType TargetType { get; init; }
    public required string Author { get; init; }
    public required string Content { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
}

public sealed record UpdateCommentRequest
{
    public required string CommentId { get; init; }
    public required string Content { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
}

public sealed record CreateStatusMessageRequest
{
    /// <summary>Project id. Optional when <see cref="TicketId"/> is supplied (derived from the ticket).</summary>
    public string? ProjectId { get; init; }
    public string? TicketId { get; init; }
    public required string Author { get; init; }
    public required string Message { get; init; }
    /// <summary>Status label. Defaults to "update"; custom values are allowed.</summary>
    public string? Status { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
}

public sealed record UpdateStatusMessageRequest
{
    public required string MessageId { get; init; }
    public string? Message { get; init; }
    public string? Status { get; init; }
    public string? Author { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
}

public sealed record AssociateResourceRequest
{
    public required string TicketId { get; init; }
    public required string ResourceType { get; init; }
    public required string Name { get; init; }
    public string? Uri { get; init; }
    public string? Description { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
    public string? Author { get; init; }
}

public sealed record UpdateResourceRequest
{
    public required string ResourceId { get; init; }
    public string? ResourceType { get; init; }
    public string? Name { get; init; }
    public string? Uri { get; init; }
    public bool ClearUri { get; init; }
    public string? Description { get; init; }
    public bool ClearDescription { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
    public string? Author { get; init; }
}

public sealed record CreateActivityRequest
{
    public required string ProjectId { get; init; }
    public required string TargetId { get; init; }
    public ProjectItemType TargetType { get; init; } = ProjectItemType.Ticket;
    public required string ActivityType { get; init; }
    public required string Description { get; init; }
    public string? Author { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
}

/// <summary>Filtering and pagination contract for activity history queries.</summary>
public sealed record ActivityQuery : PageRequest
{
    public string? ProjectId { get; init; }
    public string? TargetId { get; init; }
    public ProjectItemType? TargetType { get; init; }
    public IReadOnlyList<string>? ActivityTypes { get; init; }
    public string? Author { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
}
