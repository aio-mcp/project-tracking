using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Validation;

namespace ProjectManagement.Sdk.Services;

/// <summary>Default implementation of <see cref="IProjectManagementService"/> over an <see cref="IProjectStorageProvider"/>.</summary>
public sealed class ProjectManagementService : IProjectManagementService
{
    private readonly ProjectDataStore _store;
    private readonly ProjectLocks _locks;
    private readonly IActivityService _activity;
    private readonly TimeProvider _timeProvider;

    public ProjectManagementService(
        IProjectStorageProvider storage,
        IActivityService activityService,
        TimeProvider? timeProvider = null)
    {
        _store = new ProjectDataStore(storage);
        _locks = new ProjectLocks(storage);
        _activity = activityService ?? throw new ArgumentNullException(nameof(activityService));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<Project> CreateProjectAsync(CreateProjectRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var name = Guard.RequireString(request.Name, nameof(request.Name), 200);
        var description = Guard.OptionalText(request.Description, nameof(request.Description), 8000) ?? string.Empty;
        var tags = Guard.NormalizeTags(request.Tags);
        var metadata = Guard.NormalizeMetadata(request.Metadata);
        var author = Guard.OptionalTrimmed(request.Author, nameof(request.Author), 200) ?? "system";
        var now = _timeProvider.GetUtcNow();

        var project = new Project
        {
            Id = IdGenerator.New("prj"),
            Name = name,
            Description = description,
            Status = request.Status,
            Tags = tags,
            Metadata = metadata,
            CreatedAt = now,
            UpdatedAt = now,
            StartedAt = now,
            CompletedAt = request.Status == ProjectStatus.Completed ? now : null
        };

        using var projectsLease = await _locks.AcquireProjectsAsync(cancellationToken).ConfigureAwait(false);
        var key = await _store.GetNewProjectKeyAsync(project.Id, cancellationToken).ConfigureAwait(false);
        await _store.WriteAsync(key, project, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = project.Id,
            TargetId = project.Id,
            TargetType = ProjectItemType.Project,
            ActivityType = ActivityTypes.ProjectCreated,
            Description = $"Project '{project.Name}' created.",
            Author = author,
            Metadata = ActivityMetadata.From(("status", project.Status.ToString()))
        }, cancellationToken).ConfigureAwait(false);

        return project;
    }

    public async Task<Project?> GetProjectAsync(string projectId, CancellationToken cancellationToken = default) =>
        await _store.FindProjectAsync(projectId, cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<Project>> GetProjectsAsync(CancellationToken cancellationToken = default) =>
        _store.ReadAllProjectsAsync(cancellationToken);

    public async Task<Project> UpdateProjectAsync(UpdateProjectRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var projectId = Guard.RequireId(request.ProjectId, nameof(request.ProjectId));

        await _store.RequireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        using var lease = await _locks.AcquireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var (current, key) = await _store.RequireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);

        var name = request.Name is null ? current.Name : Guard.RequireString(request.Name, nameof(request.Name), 200);
        var description = request.Description is null ? current.Description : Guard.OptionalText(request.Description, nameof(request.Description), 8000)!;
        var status = request.Status ?? current.Status;
        if (!Enum.IsDefined(status))
        {
            throw new Exceptions.ValidationException(nameof(request.Status), "status is not a valid project status.");
        }

        var tags = request.Tags is null ? current.Tags : Guard.NormalizeTags(request.Tags);
        var metadata = request.Metadata is null ? current.Metadata : Guard.NormalizeMetadata(request.Metadata);
        var author = Guard.OptionalTrimmed(request.Author, nameof(request.Author), 200);

        var changed = !string.Equals(name, current.Name, StringComparison.Ordinal)
            || !string.Equals(description, current.Description, StringComparison.Ordinal)
            || status != current.Status
            || request.Tags is not null
            || request.Metadata is not null;

        if (!changed)
        {
            return current;
        }

        var now = _timeProvider.GetUtcNow();
        var startedAt = current.StartedAt;
        var completedAt = current.CompletedAt;
        if (status != current.Status)
        {
            if (status == ProjectStatus.Completed)
            {
                startedAt ??= now;
                completedAt ??= now;
            }
            else if (status == ProjectStatus.Archived)
            {
                // Keep completion metadata if the project had already completed; archiving itself does not complete work.
            }
            else
            {
                startedAt ??= now;
                completedAt = null;
            }
        }

        var updated = current with
        {
            Name = name,
            Description = description,
            Status = status,
            Tags = tags,
            Metadata = metadata,
            StartedAt = startedAt,
            CompletedAt = completedAt,
            UpdatedAt = now
        };

        await _store.WriteAsync(key, updated, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = updated.Id,
            TargetId = updated.Id,
            TargetType = ProjectItemType.Project,
            ActivityType = ActivityTypes.ProjectUpdated,
            Description = $"Project '{updated.Name}' updated.",
            Author = author ?? "system",
            Metadata = ActivityMetadata.From(("previousStatus", status != current.Status ? current.Status.ToString() : null), ("status", status != current.Status ? status.ToString() : null))
        }, cancellationToken).ConfigureAwait(false);

        return updated;
    }

    public async Task ArchiveProjectAsync(string projectId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(projectId, nameof(projectId));
        await _store.RequireProjectAsync(id, cancellationToken).ConfigureAwait(false);
        using var lease = await _locks.AcquireProjectAsync(id, cancellationToken).ConfigureAwait(false);
        var (current, key) = await _store.RequireProjectAsync(id, cancellationToken).ConfigureAwait(false);
        if (current.Status == ProjectStatus.Archived)
        {
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var updated = current with { Status = ProjectStatus.Archived, UpdatedAt = now };
        await _store.WriteAsync(key, updated, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = updated.Id,
            TargetId = updated.Id,
            TargetType = ProjectItemType.Project,
            ActivityType = ActivityTypes.ProjectArchived,
            Description = $"Project '{updated.Name}' archived.",
            Author = "system",
            Metadata = ActivityMetadata.From(("previousStatus", current.Status.ToString()), ("status", updated.Status.ToString()))
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteProjectAsync(string projectId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(projectId, nameof(projectId));

        using var projectsLease = await _locks.AcquireProjectsAsync(cancellationToken).ConfigureAwait(false);
        using var projectLease = await _locks.AcquireProjectAsync(id, cancellationToken).ConfigureAwait(false);
        var (_, key) = await _store.RequireProjectAsync(id, cancellationToken).ConfigureAwait(false);

        var epics = await _store.ReadCollectionAsync<Epic>(ProjectDataStore.EpicsPrefix, cancellationToken).ConfigureAwait(false);
        var tickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);
        var contexts = await _store.ReadCollectionAsync<TicketContextEntry>(ProjectDataStore.ContextPrefix, cancellationToken).ConfigureAwait(false);
        var resources = await _store.ReadCollectionAsync<ResourceAssociation>(ProjectDataStore.ResourcesPrefix, cancellationToken).ConfigureAwait(false);
        var comments = await _store.ReadCollectionAsync<Comment>(ProjectDataStore.CommentsPrefix, cancellationToken).ConfigureAwait(false);
        var statusMessages = await _store.ReadCollectionAsync<StatusMessage>(ProjectDataStore.StatusMessagesPrefix, cancellationToken).ConfigureAwait(false);
        var activities = await _store.ReadCollectionAsync<ActivityEntry>(ProjectDataStore.ActivityPrefix, cancellationToken).ConfigureAwait(false);

        var epicIds = epics.Where(epic => string.Equals(epic.ProjectId, id, StringComparison.Ordinal)).Select(epic => epic.Id).ToHashSet(StringComparer.Ordinal);
        var ticketIds = tickets.Where(ticket => string.Equals(ticket.ProjectId, id, StringComparison.Ordinal)).Select(ticket => ticket.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var context in contexts.Where(context => ticketIds.Contains(context.TicketId)))
        {
            await _store.DeleteAsync(ProjectDataStore.ContextKey(context.Id), cancellationToken).ConfigureAwait(false);
        }

        foreach (var resource in resources.Where(resource => ticketIds.Contains(resource.TicketId)))
        {
            await _store.DeleteAsync(ProjectDataStore.ResourceKey(resource.Id), cancellationToken).ConfigureAwait(false);
        }

        foreach (var comment in comments.Where(comment => IsCommentInProject(comment, id, epicIds, ticketIds)))
        {
            await _store.DeleteAsync(ProjectDataStore.CommentKey(comment.Id), cancellationToken).ConfigureAwait(false);
        }

        foreach (var statusMessage in statusMessages.Where(message => string.Equals(message.ProjectId, id, StringComparison.Ordinal)))
        {
            await _store.DeleteAsync(ProjectDataStore.StatusMessageKey(statusMessage.Id), cancellationToken).ConfigureAwait(false);
        }

        foreach (var epicId in epicIds)
        {
            await _store.DeleteAsync(ProjectDataStore.EpicKey(epicId), cancellationToken).ConfigureAwait(false);
        }

        foreach (var ticketId in ticketIds)
        {
            await _store.DeleteAsync(ProjectDataStore.TicketKey(ticketId), cancellationToken).ConfigureAwait(false);
        }

        foreach (var activity in activities.Where(entry => string.Equals(entry.ProjectId, id, StringComparison.Ordinal)))
        {
            await _store.DeleteAsync(ProjectDataStore.ActivityKey(activity.Id), cancellationToken).ConfigureAwait(false);
        }

        await _store.DeleteAsync(key, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ProjectSummary> GetProjectSummaryAsync(string projectId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(projectId, nameof(projectId));
        var (project, _) = await _store.RequireProjectAsync(id, cancellationToken).ConfigureAwait(false);

        var epics = (await _store.ReadCollectionAsync<Epic>(ProjectDataStore.EpicsPrefix, cancellationToken).ConfigureAwait(false))
            .Where(epic => string.Equals(epic.ProjectId, id, StringComparison.Ordinal))
            .ToList();
        var tickets = (await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false))
            .Where(ticket => string.Equals(ticket.ProjectId, id, StringComparison.Ordinal))
            .ToList();
        var epicIds = epics.Select(epic => epic.Id).ToHashSet(StringComparer.Ordinal);
        var ticketIds = tickets.Select(ticket => ticket.Id).ToHashSet(StringComparer.Ordinal);

        var contexts = (await _store.ReadCollectionAsync<TicketContextEntry>(ProjectDataStore.ContextPrefix, cancellationToken).ConfigureAwait(false))
            .Count(entry => ticketIds.Contains(entry.TicketId));
        var resources = (await _store.ReadCollectionAsync<ResourceAssociation>(ProjectDataStore.ResourcesPrefix, cancellationToken).ConfigureAwait(false))
            .Count(resource => ticketIds.Contains(resource.TicketId));
        var comments = (await _store.ReadCollectionAsync<Comment>(ProjectDataStore.CommentsPrefix, cancellationToken).ConfigureAwait(false))
            .Count(comment => IsCommentInProject(comment, id, epicIds, ticketIds));
        var statusMessages = (await _store.ReadCollectionAsync<StatusMessage>(ProjectDataStore.StatusMessagesPrefix, cancellationToken).ConfigureAwait(false))
            .Count(message => string.Equals(message.ProjectId, id, StringComparison.Ordinal));
        var activityCount = (await _store.ReadCollectionAsync<ActivityEntry>(ProjectDataStore.ActivityPrefix, cancellationToken).ConfigureAwait(false))
            .Count(entry => string.Equals(entry.ProjectId, id, StringComparison.Ordinal));

        var completed = tickets.Count(ticket => ticket.Status == TicketStatus.Completed);
        var cancelled = tickets.Count(ticket => ticket.Status == TicketStatus.Cancelled);
        var activeTickets = tickets.Count - cancelled;
        var progress = activeTickets <= 0 ? 0 : Math.Round(completed * 100.0 / activeTickets, 2, MidpointRounding.AwayFromZero);

        return new ProjectSummary
        {
            Project = project,
            EpicCount = epics.Count,
            TicketCount = tickets.Count,
            CompletedTicketCount = completed,
            InProgressTicketCount = tickets.Count(ticket => ticket.Status == TicketStatus.InProgress),
            BlockedTicketCount = tickets.Count(ticket => ticket.Status == TicketStatus.Blocked),
            CancelledTicketCount = cancelled,
            SubtaskCount = tickets.Count(ticket => ticket.ParentTicketId is not null),
            TicketsByStatus = Enum.GetValues<TicketStatus>().ToDictionary(status => status.ToString(), status => tickets.Count(ticket => ticket.Status == status)),
            EpicsByStatus = Enum.GetValues<TicketStatus>().ToDictionary(status => status.ToString(), status => epics.Count(epic => epic.Status == status)),
            ProgressPercent = progress,
            ContextCount = contexts,
            CommentCount = comments,
            StatusMessageCount = statusMessages,
            ResourceCount = resources,
            ActivityCount = activityCount,
            GeneratedAt = _timeProvider.GetUtcNow()
        };
    }

    private static bool IsCommentInProject(Comment comment, string projectId, HashSet<string> epicIds, HashSet<string> ticketIds) =>
        (comment.TargetType == ProjectItemType.Project && string.Equals(comment.TargetId, projectId, StringComparison.Ordinal))
        || (comment.TargetType == ProjectItemType.Epic && epicIds.Contains(comment.TargetId))
        || (comment.TargetType == ProjectItemType.Ticket && ticketIds.Contains(comment.TargetId));
}
