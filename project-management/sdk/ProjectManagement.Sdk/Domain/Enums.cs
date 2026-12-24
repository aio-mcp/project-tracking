namespace ProjectManagement.Sdk.Domain;

/// <summary>Lifecycle status of a project.</summary>
public enum ProjectStatus
{
    Active,
    OnHold,
    Completed,
    Archived
}

/// <summary>Lifecycle status shared by epics and tickets.</summary>
public enum TicketStatus
{
    Backlog,
    Open,
    InProgress,
    Blocked,
    InReview,
    Completed,
    Cancelled
}

/// <summary>Priority of an epic or ticket.</summary>
public enum Priority
{
    Low,
    Normal,
    High,
    Critical
}

/// <summary>The project-management entity types that can be commented on.</summary>
public enum ProjectItemType
{
    Project,
    Epic,
    Ticket
}

/// <summary>Importance of an individual ticket context entry.</summary>
public enum ContextImportance
{
    Low,
    Normal,
    High,
    Critical
}

/// <summary>Entity types covered by unified project search.</summary>
public enum SearchEntityType
{
    Project,
    Epic,
    Ticket,
    Comment,
    Context,
    Resource
}
