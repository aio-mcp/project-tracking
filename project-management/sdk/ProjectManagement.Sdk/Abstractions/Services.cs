using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Sdk.Abstractions;

/// <summary>Primary entry point for project lifecycle operations and project-level summaries.</summary>
public interface IProjectManagementService
{
    Task<Project> CreateProjectAsync(CreateProjectRequest request, CancellationToken cancellationToken = default);
    Task<Project?> GetProjectAsync(string projectId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Project>> GetProjectsAsync(CancellationToken cancellationToken = default);
    Task<Project> UpdateProjectAsync(UpdateProjectRequest request, CancellationToken cancellationToken = default);
    Task DeleteProjectAsync(string projectId, CancellationToken cancellationToken = default);
    Task<ProjectSummary> GetProjectSummaryAsync(string projectId, CancellationToken cancellationToken = default);
    Task ArchiveProjectAsync(string projectId, CancellationToken cancellationToken = default);
}

/// <summary>Manages epics and their progress within projects.</summary>
public interface IEpicService
{
    Task<Epic> CreateAsync(CreateEpicRequest request, CancellationToken cancellationToken = default);
    Task<Epic?> GetAsync(string epicId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Epic>> GetByProjectAsync(string projectId, CancellationToken cancellationToken = default);
    Task<PagedResult<Epic>> QueryAsync(EpicQuery query, CancellationToken cancellationToken = default);
    Task<Epic> UpdateAsync(UpdateEpicRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(string epicId, CancellationToken cancellationToken = default);
    Task<EpicProgress> GetProgressAsync(string epicId, CancellationToken cancellationToken = default);
}

/// <summary>Manages tickets, subtasks, dependencies and ticket status transitions.</summary>
public interface ITicketService
{
    Task<Ticket> CreateAsync(CreateTicketRequest request, CancellationToken cancellationToken = default);
    Task<Ticket?> GetAsync(string ticketId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Ticket>> GetByProjectAsync(string projectId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Ticket>> GetByEpicAsync(string epicId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Ticket>> GetSubtasksAsync(string ticketId, CancellationToken cancellationToken = default);
    Task<PagedResult<Ticket>> QueryAsync(TicketQuery query, CancellationToken cancellationToken = default);
    Task<Ticket> UpdateAsync(UpdateTicketRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(string ticketId, CancellationToken cancellationToken = default);
    Task<Ticket> ChangeStatusAsync(string ticketId, TicketStatus status, CancellationToken cancellationToken = default);
    Task<Ticket> CreateSubtaskAsync(string parentTicketId, CreateTicketRequest request, CancellationToken cancellationToken = default);
    Task<Ticket> AddDependencyAsync(string ticketId, string dependencyTicketId, CancellationToken cancellationToken = default);
    Task<Ticket> RemoveDependencyAsync(string ticketId, string dependencyTicketId, CancellationToken cancellationToken = default);
}

/// <summary>Manages independently addressable, persistent ticket context entries.</summary>
public interface ITicketContextService
{
    Task<TicketContextEntry> AddAsync(AddTicketContextRequest request, CancellationToken cancellationToken = default);
    Task<TicketContextEntry> UpdateAsync(UpdateTicketContextRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(string contextId, CancellationToken cancellationToken = default);
    Task<TicketContextEntry?> GetAsync(string contextId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TicketContextEntry>> GetByTicketAsync(string ticketId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TicketContextEntry>> SearchAsync(TicketContextSearchRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Manages conversational comments attached to projects, epics and tickets.</summary>
public interface ICommentService
{
    Task<Comment> CreateAsync(CreateCommentRequest request, CancellationToken cancellationToken = default);
    Task<Comment> UpdateAsync(UpdateCommentRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(string commentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Comment>> GetByTargetAsync(string targetId, ProjectItemType targetType, CancellationToken cancellationToken = default);
}

/// <summary>Manages progress-report status messages for projects and tickets.</summary>
public interface IStatusMessageService
{
    Task<StatusMessage> CreateAsync(CreateStatusMessageRequest request, CancellationToken cancellationToken = default);
    Task<StatusMessage> UpdateAsync(UpdateStatusMessageRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(string messageId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StatusMessage>> GetByProjectAsync(string projectId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StatusMessage>> GetByTicketAsync(string ticketId, CancellationToken cancellationToken = default);
}

/// <summary>Associates, updates, retrieves and removes external resources on tickets.</summary>
public interface IResourceService
{
    Task<ResourceAssociation> AssociateAsync(AssociateResourceRequest request, CancellationToken cancellationToken = default);
    Task<ResourceAssociation?> GetAsync(string resourceId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ResourceAssociation>> GetByTicketAsync(string ticketId, CancellationToken cancellationToken = default);
    Task<ResourceAssociation> UpdateAsync(UpdateResourceRequest request, CancellationToken cancellationToken = default);
    Task RemoveAsync(string resourceId, CancellationToken cancellationToken = default);
}

/// <summary>Records append-only domain activity and retrieves activity history.</summary>
public interface IActivityService
{
    Task<ActivityEntry> RecordAsync(CreateActivityRequest request, CancellationToken cancellationToken = default);
    Task<ActivityEntry?> GetAsync(string activityId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ActivityEntry>> GetByProjectAsync(string projectId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ActivityEntry>> GetByTargetAsync(string targetId, ProjectItemType? targetType = null, CancellationToken cancellationToken = default);
    Task<PagedResult<ActivityEntry>> QueryAsync(ActivityQuery query, CancellationToken cancellationToken = default);
}

/// <summary>Provides unified search and filtering across all project-management entity types.</summary>
public interface IProjectSearchService
{
    Task<PagedResult<ProjectSearchResult>> SearchAsync(ProjectSearchRequest request, CancellationToken cancellationToken = default);
}
