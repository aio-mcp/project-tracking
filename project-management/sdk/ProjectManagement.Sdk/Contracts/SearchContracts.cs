using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Sdk.Contracts;

/// <summary>Unified search request across projects, epics, tickets, comments, context entries and resources.</summary>
public sealed record ProjectSearchRequest : PageRequest
{
    public string? ProjectId { get; init; }
    public IReadOnlyList<SearchEntityType>? EntityTypes { get; init; }
    public string? Query { get; init; }
    public string? Status { get; init; }
    public Priority? Priority { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
}

/// <summary>A single unified search hit with a short snippet and relevance score.</summary>
public sealed record ProjectSearchResult
{
    public required SearchEntityType EntityType { get; init; }
    public required string Id { get; init; }
    public string? ProjectId { get; init; }
    public required string Title { get; init; }
    public string? Snippet { get; init; }
    public string? Status { get; init; }
    public Priority? Priority { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public double Score { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}
