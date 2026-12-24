using System.Text.Json;

namespace ProjectManagement.Sdk.Domain;

/// <summary>A project: a self-contained collection of epics, tickets, context and related work records.</summary>
public sealed record Project
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = string.Empty;
    public ProjectStatus Status { get; init; } = ProjectStatus.Active;
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];

    public bool Equals(Project? other) =>
        other is not null
        && string.Equals(Id, other.Id, StringComparison.Ordinal)
        && string.Equals(Name, other.Name, StringComparison.Ordinal)
        && string.Equals(Description, other.Description, StringComparison.Ordinal)
        && Status == other.Status
        && ModelEquality.MetadataEqual(Metadata, other.Metadata)
        && CreatedAt == other.CreatedAt
        && UpdatedAt == other.UpdatedAt
        && StartedAt == other.StartedAt
        && CompletedAt == other.CompletedAt
        && ModelEquality.SequenceEqual(Tags, other.Tags);

    public override int GetHashCode() => HashCode.Combine(Id, UpdatedAt);
}

/// <summary>An epic groups related tickets under a larger objective within a project.</summary>
public sealed record Epic
{
    public required string Id { get; init; }
    public required string ProjectId { get; init; }
    public required string Title { get; init; }
    public string Description { get; init; } = string.Empty;
    public TicketStatus Status { get; init; } = TicketStatus.Backlog;
    public Priority Priority { get; init; } = Priority.Normal;
    public DateTimeOffset? StartDate { get; init; }
    public DateTimeOffset? DueDate { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();

    public bool Equals(Epic? other) =>
        other is not null
        && string.Equals(Id, other.Id, StringComparison.Ordinal)
        && string.Equals(ProjectId, other.ProjectId, StringComparison.Ordinal)
        && string.Equals(Title, other.Title, StringComparison.Ordinal)
        && string.Equals(Description, other.Description, StringComparison.Ordinal)
        && Status == other.Status
        && Priority == other.Priority
        && StartDate == other.StartDate
        && DueDate == other.DueDate
        && CreatedAt == other.CreatedAt
        && UpdatedAt == other.UpdatedAt
        && ModelEquality.SequenceEqual(Tags, other.Tags)
        && ModelEquality.MetadataEqual(Metadata, other.Metadata);

    public override int GetHashCode() => HashCode.Combine(Id, UpdatedAt);
}

/// <summary>
/// A ticket: the primary unit of work and the persistent container for accumulated work context.
/// Subtasks are tickets with <see cref="ParentTicketId"/> set; dependencies are ticket ids in <see cref="Dependencies"/>
/// that this ticket depends on.
/// </summary>
public sealed record Ticket
{
    public required string Id { get; init; }
    public required string ProjectId { get; init; }
    public string? EpicId { get; init; }
    public string? ParentTicketId { get; init; }
    public required string Title { get; init; }
    public string Description { get; init; } = string.Empty;
    public TicketStatus Status { get; init; } = TicketStatus.Backlog;
    public Priority Priority { get; init; } = Priority.Normal;
    public string Type { get; init; } = TicketTypes.Task;
    public string? Assignee { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public DateTimeOffset? DueDate { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
    public IReadOnlyList<string> Dependencies { get; init; } = [];

    public bool Equals(Ticket? other) =>
        other is not null
        && string.Equals(Id, other.Id, StringComparison.Ordinal)
        && string.Equals(ProjectId, other.ProjectId, StringComparison.Ordinal)
        && string.Equals(EpicId, other.EpicId, StringComparison.Ordinal)
        && string.Equals(ParentTicketId, other.ParentTicketId, StringComparison.Ordinal)
        && string.Equals(Title, other.Title, StringComparison.Ordinal)
        && string.Equals(Description, other.Description, StringComparison.Ordinal)
        && Status == other.Status
        && Priority == other.Priority
        && string.Equals(Type, other.Type, StringComparison.Ordinal)
        && string.Equals(Assignee, other.Assignee, StringComparison.Ordinal)
        && CreatedAt == other.CreatedAt
        && UpdatedAt == other.UpdatedAt
        && StartedAt == other.StartedAt
        && CompletedAt == other.CompletedAt
        && DueDate == other.DueDate
        && ModelEquality.SequenceEqual(Tags, other.Tags)
        && ModelEquality.MetadataEqual(Metadata, other.Metadata)
        && ModelEquality.SequenceEqual(Dependencies, other.Dependencies);

    public override int GetHashCode() => HashCode.Combine(Id, UpdatedAt);
}

/// <summary>An independently addressable piece of persistent context attached to a ticket.</summary>
public sealed record TicketContextEntry
{
    public required string Id { get; init; }
    public required string TicketId { get; init; }
    public string Type { get; init; } = TicketContextTypes.General;
    public required string Title { get; init; }
    public required string Content { get; init; }
    public string? Source { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public string? CreatedBy { get; init; }
    public ContextImportance Importance { get; init; } = ContextImportance.Normal;
    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
    public IReadOnlyList<string> RelatedResourceIds { get; init; } = [];

    public bool Equals(TicketContextEntry? other) =>
        other is not null
        && string.Equals(Id, other.Id, StringComparison.Ordinal)
        && string.Equals(TicketId, other.TicketId, StringComparison.Ordinal)
        && string.Equals(Type, other.Type, StringComparison.Ordinal)
        && string.Equals(Title, other.Title, StringComparison.Ordinal)
        && string.Equals(Content, other.Content, StringComparison.Ordinal)
        && string.Equals(Source, other.Source, StringComparison.Ordinal)
        && CreatedAt == other.CreatedAt
        && UpdatedAt == other.UpdatedAt
        && string.Equals(CreatedBy, other.CreatedBy, StringComparison.Ordinal)
        && Importance == other.Importance
        && ModelEquality.SequenceEqual(Tags, other.Tags)
        && ModelEquality.MetadataEqual(Metadata, other.Metadata)
        && ModelEquality.SequenceEqual(RelatedResourceIds, other.RelatedResourceIds);

    public override int GetHashCode() => HashCode.Combine(Id, UpdatedAt);
}

/// <summary>A conversational comment attached to a project, epic or ticket.</summary>
public sealed record Comment
{
    public required string Id { get; init; }
    public required string TargetId { get; init; }
    public ProjectItemType TargetType { get; init; }
    public required string Author { get; init; }
    public required string Content { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();

    public bool Equals(Comment? other) =>
        other is not null
        && string.Equals(Id, other.Id, StringComparison.Ordinal)
        && string.Equals(TargetId, other.TargetId, StringComparison.Ordinal)
        && TargetType == other.TargetType
        && string.Equals(Author, other.Author, StringComparison.Ordinal)
        && string.Equals(Content, other.Content, StringComparison.Ordinal)
        && CreatedAt == other.CreatedAt
        && UpdatedAt == other.UpdatedAt
        && ModelEquality.MetadataEqual(Metadata, other.Metadata);

    public override int GetHashCode() => HashCode.Combine(Id, UpdatedAt);
}

/// <summary>A progress report associated with a project or a specific ticket. Distinct from comments.</summary>
public sealed record StatusMessage
{
    public required string Id { get; init; }
    public required string ProjectId { get; init; }
    public string? TicketId { get; init; }
    public required string Author { get; init; }
    public required string Message { get; init; }
    public string Status { get; init; } = StatusMessageStatuses.Update;
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();

    public bool Equals(StatusMessage? other) =>
        other is not null
        && string.Equals(Id, other.Id, StringComparison.Ordinal)
        && string.Equals(ProjectId, other.ProjectId, StringComparison.Ordinal)
        && string.Equals(TicketId, other.TicketId, StringComparison.Ordinal)
        && string.Equals(Author, other.Author, StringComparison.Ordinal)
        && string.Equals(Message, other.Message, StringComparison.Ordinal)
        && string.Equals(Status, other.Status, StringComparison.Ordinal)
        && CreatedAt == other.CreatedAt
        && UpdatedAt == other.UpdatedAt
        && ModelEquality.MetadataEqual(Metadata, other.Metadata);

    public override int GetHashCode() => HashCode.Combine(Id, UpdatedAt);
}

/// <summary>An association between a ticket and an external resource (file, URL, document, dataset, report, measurement record...).</summary>
public sealed record ResourceAssociation
{
    public required string Id { get; init; }
    public required string TicketId { get; init; }
    public required string ResourceType { get; init; }
    public required string Name { get; init; }
    public string? Uri { get; init; }
    public string? Description { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();

    public bool Equals(ResourceAssociation? other) =>
        other is not null
        && string.Equals(Id, other.Id, StringComparison.Ordinal)
        && string.Equals(TicketId, other.TicketId, StringComparison.Ordinal)
        && string.Equals(ResourceType, other.ResourceType, StringComparison.Ordinal)
        && string.Equals(Name, other.Name, StringComparison.Ordinal)
        && string.Equals(Uri, other.Uri, StringComparison.Ordinal)
        && string.Equals(Description, other.Description, StringComparison.Ordinal)
        && CreatedAt == other.CreatedAt
        && UpdatedAt == other.UpdatedAt
        && ModelEquality.MetadataEqual(Metadata, other.Metadata);

    public override int GetHashCode() => HashCode.Combine(Id, UpdatedAt);
}

/// <summary>An append-only record of a significant project-management operation.</summary>
public sealed record ActivityEntry
{
    public required string Id { get; init; }
    public required string ProjectId { get; init; }
    public required string TargetId { get; init; }
    public ProjectItemType TargetType { get; init; }
    public required string ActivityType { get; init; }
    public required string Description { get; init; }
    public required string Author { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();

    public bool Equals(ActivityEntry? other) =>
        other is not null
        && string.Equals(Id, other.Id, StringComparison.Ordinal)
        && string.Equals(ProjectId, other.ProjectId, StringComparison.Ordinal)
        && string.Equals(TargetId, other.TargetId, StringComparison.Ordinal)
        && TargetType == other.TargetType
        && string.Equals(ActivityType, other.ActivityType, StringComparison.Ordinal)
        && string.Equals(Description, other.Description, StringComparison.Ordinal)
        && string.Equals(Author, other.Author, StringComparison.Ordinal)
        && CreatedAt == other.CreatedAt
        && ModelEquality.MetadataEqual(Metadata, other.Metadata);

    public override int GetHashCode() => HashCode.Combine(Id, CreatedAt);
}
