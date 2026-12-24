namespace ProjectManagement.Sdk.Domain;

/// <summary>Suggested built-in ticket types. Any non-empty custom string is also accepted.</summary>
public static class TicketTypes
{
    public const string Task = "Task";
    public const string Bug = "Bug";
    public const string Feature = "Feature";
    public const string Research = "Research";
    public const string Investigation = "Investigation";
    public const string Maintenance = "Maintenance";
    public const string Documentation = "Documentation";
    public const string Design = "Design";
}

/// <summary>Suggested built-in context entry types. Any non-empty custom string is also accepted.</summary>
public static class TicketContextTypes
{
    public const string General = "General";
    public const string Research = "Research";
    public const string Decision = "Decision";
    public const string TechnicalNote = "TechnicalNote";
    public const string Requirement = "Requirement";
    public const string Constraint = "Constraint";
    public const string Discovery = "Discovery";
    public const string Blocker = "Blocker";
    public const string ImplementationDetail = "ImplementationDetail";
    public const string TestResult = "TestResult";
    public const string Measurement = "Measurement";
    public const string Reference = "Reference";
    public const string LessonLearned = "LessonLearned";
}

/// <summary>Activity type identifiers recorded in the append-only activity history.</summary>
public static class ActivityTypes
{
    public const string ProjectCreated = "project.created";
    public const string ProjectUpdated = "project.updated";
    public const string ProjectArchived = "project.archived";
    public const string ProjectDeleted = "project.deleted";

    public const string EpicCreated = "epic.created";
    public const string EpicUpdated = "epic.updated";
    public const string EpicDeleted = "epic.deleted";

    public const string TicketCreated = "ticket.created";
    public const string TicketUpdated = "ticket.updated";
    public const string TicketStatusChanged = "ticket.status_changed";
    public const string TicketPriorityChanged = "ticket.priority_changed";
    public const string TicketAssigned = "ticket.assigned";
    public const string TicketCompleted = "ticket.completed";
    public const string TicketDeleted = "ticket.deleted";
    public const string TicketSubtaskCreated = "ticket.subtask_created";
    public const string TicketDependencyAdded = "ticket.dependency_added";
    public const string TicketDependencyRemoved = "ticket.dependency_removed";

    public const string ContextAdded = "context.added";
    public const string ContextUpdated = "context.updated";
    public const string ContextRemoved = "context.removed";

    public const string CommentAdded = "comment.added";
    public const string CommentUpdated = "comment.updated";
    public const string CommentRemoved = "comment.removed";

    public const string StatusMessageCreated = "status_message.created";
    public const string StatusMessageUpdated = "status_message.updated";
    public const string StatusMessageRemoved = "status_message.removed";

    public const string ResourceAssociated = "resource.associated";
    public const string ResourceUpdated = "resource.updated";
    public const string ResourceRemoved = "resource.removed";
}

/// <summary>Suggested status labels for status messages. Any non-empty custom string is also accepted.</summary>
public static class StatusMessageStatuses
{
    public const string Update = "update";
    public const string Blocked = "blocked";
    public const string InProgress = "in_progress";
    public const string AwaitingApproval = "awaiting_approval";
    public const string OnHold = "on_hold";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";
}
