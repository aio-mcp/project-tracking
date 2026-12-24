using System.Text.Json;
using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Sdk.Contracts;

public sealed record CreateProjectRequest
{
    public required string Name { get; init; }
    public string? Description { get; init; }
    public ProjectStatus Status { get; init; } = ProjectStatus.Active;
    public IReadOnlyList<string>? Tags { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
    public string? Author { get; init; }
}

public sealed record UpdateProjectRequest
{
    public required string ProjectId { get; init; }
    public string? Name { get; init; }
    public string? Description { get; init; }
    public ProjectStatus? Status { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
    public string? Author { get; init; }
}

public sealed record CreateEpicRequest
{
    public required string ProjectId { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public TicketStatus Status { get; init; } = TicketStatus.Backlog;
    public Priority Priority { get; init; } = Priority.Normal;
    public DateTimeOffset? StartDate { get; init; }
    public DateTimeOffset? DueDate { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
    public string? Author { get; init; }
}

public sealed record UpdateEpicRequest
{
    public required string EpicId { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public TicketStatus? Status { get; init; }
    public Priority? Priority { get; init; }
    public DateTimeOffset? StartDate { get; init; }
    public DateTimeOffset? DueDate { get; init; }
    public bool ClearStartDate { get; init; }
    public bool ClearDueDate { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
    public string? Author { get; init; }
}

public sealed record EpicQuery : PageRequest
{
    public required string ProjectId { get; init; }
    public TicketStatus? Status { get; init; }
    public Priority? Priority { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public string? Text { get; init; }
}

public sealed record CreateTicketRequest
{
    /// <summary>Project id. May be omitted only when creating a subtask via <c>CreateSubtaskAsync</c> (inherited from the parent).</summary>
    public string ProjectId { get; init; } = string.Empty;
    public string? EpicId { get; init; }
    public string? ParentTicketId { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public TicketStatus Status { get; init; } = TicketStatus.Backlog;
    public Priority Priority { get; init; } = Priority.Normal;
    /// <summary>Ticket type. Defaults to <see cref="TicketTypes.Task"/>; custom values are allowed.</summary>
    public string? Type { get; init; }
    public string? Assignee { get; init; }
    public DateTimeOffset? DueDate { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
    public string? Author { get; init; }
}

public sealed record UpdateTicketRequest
{
    public required string TicketId { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public TicketStatus? Status { get; init; }
    public Priority? Priority { get; init; }
    public string? Type { get; init; }
    public string? Assignee { get; init; }
    public bool ClearAssignee { get; init; }
    public string? EpicId { get; init; }
    public bool ClearEpicId { get; init; }
    public string? ParentTicketId { get; init; }
    public bool ClearParentTicketId { get; init; }
    public DateTimeOffset? DueDate { get; init; }
    public bool ClearDueDate { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; init; }
    public string? Author { get; init; }
}

/// <summary>Filtering and pagination contract for ticket queries.</summary>
public sealed record TicketQuery : PageRequest
{
    public required string ProjectId { get; init; }
    public string? EpicId { get; init; }
    public string? ParentTicketId { get; init; }
    public bool? TopLevelOnly { get; init; }
    public TicketStatus? Status { get; init; }
    public Priority? Priority { get; init; }
    public string? Type { get; init; }
    public string? Assignee { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public string? Text { get; init; }
}
