using ProjectManagement.Sdk.Contracts;

namespace ProjectManagement.Sdk.Exceptions;

/// <summary>Base exception for project management domain and storage errors. Carries a stable machine-readable error code.</summary>
public class ProjectManagementException : Exception
{
    public ProjectManagementException(string message, string errorCode = "project_management_error", Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }

    /// <summary>Stable error code suitable for mapping to MCP tool failures.</summary>
    public string ErrorCode { get; }
}

/// <summary>Thrown when a request fails domain validation.</summary>
public sealed class ValidationException : ProjectManagementException
{
    public ValidationException(string message)
        : this([new ValidationError(string.Empty, message)])
    {
    }

    public ValidationException(string field, string message)
        : this([new ValidationError(field, message)])
    {
    }

    public ValidationException(IReadOnlyList<ValidationError> errors)
        : base(errors.Count == 0 ? "Validation failed." : string.Join(" ", errors.Select(error => error.Message)), "validation_failed")
    {
        Errors = errors;
    }

    public IReadOnlyList<ValidationError> Errors { get; }
}

/// <summary>Thrown when a referenced entity does not exist.</summary>
public sealed class EntityNotFoundException : ProjectManagementException
{
    public EntityNotFoundException(string entityType, string entityId)
        : base($"{entityType} '{entityId}' was not found.", "not_found")
    {
        EntityType = entityType;
        EntityId = entityId;
    }

    public string EntityType { get; }
    public string EntityId { get; }
}

/// <summary>Thrown when an operation conflicts with the current state of a resource.</summary>
public class ConflictException : ProjectManagementException
{
    public ConflictException(string message, string errorCode = "conflict")
        : base(message, errorCode)
    {
    }
}

/// <summary>Thrown when a parent, dependency, or relationship change would introduce a cycle.</summary>
public sealed class CircularReferenceException : ConflictException
{
    public CircularReferenceException(string message)
        : base(message, "circular_reference")
    {
    }
}

/// <summary>Thrown when a configured ticket workflow does not allow a status transition.</summary>
public sealed class InvalidStatusTransitionException : ConflictException
{
    public InvalidStatusTransitionException(ProjectManagement.Sdk.Domain.TicketStatus from, ProjectManagement.Sdk.Domain.TicketStatus to)
        : base($"Ticket status transition from '{from}' to '{to}' is not allowed by the configured workflow.", "invalid_status_transition")
    {
        From = from;
        To = to;
    }

    public ProjectManagement.Sdk.Domain.TicketStatus From { get; }
    public ProjectManagement.Sdk.Domain.TicketStatus To { get; }
}

/// <summary>Thrown by a storage provider when persisted data is unreadable, corrupt, or cannot be written safely.</summary>
public sealed class StorageProviderException : ProjectManagementException
{
    public StorageProviderException(string message, Exception? innerException = null)
        : base(message, "storage_error", innerException)
    {
    }
}
