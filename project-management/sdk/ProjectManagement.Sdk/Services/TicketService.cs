using System.Text.Json;
using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;
using ProjectManagement.Sdk.Validation;

namespace ProjectManagement.Sdk.Services;

/// <summary>Default implementation of <see cref="ITicketService"/> over an <see cref="IProjectStorageProvider"/>.</summary>
public sealed class TicketService : ITicketService
{
    private readonly ProjectDataStore _store;
    private readonly ProjectLocks _locks;
    private readonly IActivityService _activity;
    private readonly TimeProvider _timeProvider;
    private readonly ITicketWorkflow _workflow;

    public TicketService(
        IProjectStorageProvider storage,
        IActivityService activityService,
        TimeProvider? timeProvider = null,
        ITicketWorkflow? workflow = null)
    {
        _store = new ProjectDataStore(storage);
        _locks = new ProjectLocks(storage);
        _activity = activityService ?? throw new ArgumentNullException(nameof(activityService));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _workflow = workflow ?? new DefaultTicketWorkflow();
    }

    public async Task<Ticket> CreateAsync(CreateTicketRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var projectId = Guard.RequireId(request.ProjectId, nameof(request.ProjectId));
        var title = Guard.RequireString(request.Title, nameof(request.Title), 300);
        var description = Guard.OptionalText(request.Description, nameof(request.Description), 20000) ?? string.Empty;
        var type = request.Type is null ? TicketTypes.Task : Guard.RequireString(request.Type, nameof(request.Type), 100);
        var assignee = Guard.OptionalTrimmed(request.Assignee, nameof(request.Assignee), 200);
        var tags = Guard.NormalizeTags(request.Tags);
        var metadata = Guard.NormalizeMetadata(request.Metadata);
        var author = Guard.OptionalTrimmed(request.Author, nameof(request.Author), 200) ?? "system";

        if (!Enum.IsDefined(request.Status))
        {
            throw new ValidationException(nameof(request.Status), "status is not a valid ticket status.");
        }

        if (!Enum.IsDefined(request.Priority))
        {
            throw new ValidationException(nameof(request.Priority), "priority is not a valid priority.");
        }

        var epicId = request.EpicId is null ? null : Guard.RequireId(request.EpicId, nameof(request.EpicId));
        var parentTicketId = request.ParentTicketId is null ? null : Guard.RequireId(request.ParentTicketId, nameof(request.ParentTicketId));

        using var lease = await _locks.AcquireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        await _store.RequireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);

        if (epicId is not null)
        {
            var epic = await _store.RequireEpicAsync(epicId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(epic.ProjectId, projectId, StringComparison.Ordinal))
            {
                throw new ValidationException(nameof(request.EpicId), "Epic must belong to the same project as the ticket.");
            }
        }

        Ticket? parent = null;
        if (parentTicketId is not null)
        {
            parent = await _store.RequireTicketAsync(parentTicketId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(parent.ProjectId, projectId, StringComparison.Ordinal))
            {
                throw new ValidationException(nameof(request.ParentTicketId), "Parent ticket must belong to the same project as the ticket.");
            }
        }

        var now = _timeProvider.GetUtcNow();
        var (startedAt, completedAt) = ComputeStatusTimes(request.Status, null, now);
        var ticket = new Ticket
        {
            Id = IdGenerator.New("tkt"),
            ProjectId = projectId,
            EpicId = epicId,
            ParentTicketId = parentTicketId,
            Title = title,
            Description = description,
            Status = request.Status,
            Priority = request.Priority,
            Type = type,
            Assignee = assignee,
            CreatedAt = now,
            UpdatedAt = now,
            StartedAt = startedAt,
            CompletedAt = completedAt,
            DueDate = request.DueDate,
            Tags = tags,
            Metadata = metadata,
            Dependencies = []
        };

        await _store.WriteAsync(ProjectDataStore.TicketKey(ticket.Id), ticket, cancellationToken).ConfigureAwait(false);

        await RecordAsync(projectId, ticket.Id, ProjectItemType.Ticket, ActivityTypes.TicketCreated,
            $"Ticket '{ticket.Title}' created.",
            author,
            cancellationToken,
            ActivityMetadata.From(("status", ticket.Status.ToString()), ("priority", ticket.Priority.ToString()), ("type", ticket.Type))).ConfigureAwait(false);

        if (parent is not null)
        {
            await RecordAsync(projectId, parent.Id, ProjectItemType.Ticket, ActivityTypes.TicketSubtaskCreated,
                $"Subtask '{ticket.Title}' created under ticket '{parent.Title}'.",
                author,
                cancellationToken,
                ActivityMetadata.From(("subtaskId", ticket.Id))).ConfigureAwait(false);
        }

        return ticket;
    }

    public Task<Ticket?> GetAsync(string ticketId, CancellationToken cancellationToken = default) =>
        _store.FindTicketAsync(ticketId, cancellationToken);

    public async Task<IReadOnlyList<Ticket>> GetByProjectAsync(string projectId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(projectId, nameof(projectId));
        await _store.RequireProjectAsync(id, cancellationToken).ConfigureAwait(false);
        var tickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);
        return tickets
            .Where(ticket => string.Equals(ticket.ProjectId, id, StringComparison.Ordinal))
            .OrderBy(ticket => ticket.CreatedAt)
            .ThenBy(ticket => ticket.Id, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<IReadOnlyList<Ticket>> GetByEpicAsync(string epicId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(epicId, nameof(epicId));
        await _store.RequireEpicAsync(id, cancellationToken).ConfigureAwait(false);
        var tickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);
        return tickets
            .Where(ticket => string.Equals(ticket.EpicId, id, StringComparison.Ordinal))
            .OrderBy(ticket => ticket.CreatedAt)
            .ThenBy(ticket => ticket.Id, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<IReadOnlyList<Ticket>> GetSubtasksAsync(string ticketId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(ticketId, nameof(ticketId));
        await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);
        var tickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);

        var childrenByParent = tickets
            .Where(ticket => ticket.ParentTicketId is not null)
            .GroupBy(ticket => ticket.ParentTicketId!, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(ticket => ticket.CreatedAt).ThenBy(ticket => ticket.Id, StringComparer.Ordinal).ToList(),
                StringComparer.Ordinal);

        var result = new List<Ticket>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { id };
        var queue = new Queue<string>();
        queue.Enqueue(id);

        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            if (!childrenByParent.TryGetValue(currentId, out var children))
            {
                continue;
            }

            foreach (var child in children)
            {
                if (visited.Add(child.Id))
                {
                    result.Add(child);
                    queue.Enqueue(child.Id);
                }
            }
        }

        return result;
    }

    public async Task<PagedResult<Ticket>> QueryAsync(TicketQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        Guard.ValidatePage(query);
        var projectId = Guard.RequireId(query.ProjectId, nameof(query.ProjectId));
        await _store.RequireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);

        if (query.EpicId is not null)
        {
            Guard.ValidateId(query.EpicId, nameof(query.EpicId));
        }

        if (query.ParentTicketId is not null)
        {
            Guard.ValidateId(query.ParentTicketId, nameof(query.ParentTicketId));
        }

        var filterTags = query.Tags is { Count: > 0 } ? Guard.NormalizeTags(query.Tags) : null;
        var terms = TokenText.SplitTerms(query.Text);
        var tickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);

        var filtered = tickets
            .Where(ticket => string.Equals(ticket.ProjectId, projectId, StringComparison.Ordinal))
            .Where(ticket => query.EpicId is null || string.Equals(ticket.EpicId, query.EpicId.Trim(), StringComparison.Ordinal))
            .Where(ticket => query.ParentTicketId is null || string.Equals(ticket.ParentTicketId, query.ParentTicketId.Trim(), StringComparison.Ordinal))
            .Where(ticket => query.TopLevelOnly != true || ticket.ParentTicketId is null)
            .Where(ticket => query.Status is null || ticket.Status == query.Status.Value)
            .Where(ticket => query.Priority is null || ticket.Priority == query.Priority.Value)
            .Where(ticket => string.IsNullOrWhiteSpace(query.Type) || string.Equals(ticket.Type, query.Type.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(ticket => string.IsNullOrWhiteSpace(query.Assignee) || string.Equals(ticket.Assignee, query.Assignee.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(ticket => Guard.TagsMatch(ticket.Tags, filterTags))
            .Where(ticket => terms.Length == 0 || Guard.ContainsAllTerms(BuildSearchFields(ticket), terms))
            .OrderBy(ticket => ticket.CreatedAt)
            .ThenBy(ticket => ticket.Id, StringComparer.Ordinal)
            .ToList();

        return PagedResult<Ticket>.From(filtered, query);
    }

    public async Task<Ticket> UpdateAsync(UpdateTicketRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ticketId = Guard.RequireId(request.TicketId, nameof(request.TicketId));
        var existing = await _store.RequireTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(existing.ProjectId, cancellationToken).ConfigureAwait(false);
        var current = await _store.RequireTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);

        var title = request.Title is null ? current.Title : Guard.RequireString(request.Title, nameof(request.Title), 300);
        var description = request.Description is null ? current.Description : Guard.OptionalText(request.Description, nameof(request.Description), 20000)!;
        var type = request.Type is null ? current.Type : Guard.RequireString(request.Type, nameof(request.Type), 100);
        var priority = request.Priority ?? current.Priority;
        if (!Enum.IsDefined(priority))
        {
            throw new ValidationException(nameof(request.Priority), "priority is not a valid priority.");
        }

        var status = request.Status ?? current.Status;
        if (!Enum.IsDefined(status))
        {
            throw new ValidationException(nameof(request.Status), "status is not a valid ticket status.");
        }

        if (request.ClearAssignee && request.Assignee is not null)
        {
            throw new ValidationException(nameof(request.Assignee), "Assignee cannot be set while ClearAssignee is true.");
        }

        var assignee = request.ClearAssignee
            ? null
            : request.Assignee is null
                ? current.Assignee
                : Guard.RequireString(request.Assignee, nameof(request.Assignee), 200);

        var epicId = await ResolveUpdatedEpicAsync(current, request, cancellationToken).ConfigureAwait(false);
        var parentTicketId = await ResolveUpdatedParentAsync(current, request, cancellationToken).ConfigureAwait(false);

        if (request.ClearDueDate && request.DueDate is not null)
        {
            throw new ValidationException(nameof(request.DueDate), "DueDate cannot be set while ClearDueDate is true.");
        }

        var dueDate = request.ClearDueDate ? null : request.DueDate ?? current.DueDate;
        var tags = request.Tags is null ? current.Tags : Guard.NormalizeTags(request.Tags);
        var metadata = request.Metadata is null ? current.Metadata : Guard.NormalizeMetadata(request.Metadata);
        var author = Guard.OptionalTrimmed(request.Author, nameof(request.Author), 200);

        if (status != current.Status && !_workflow.CanTransition(current.Status, status))
        {
            throw new InvalidStatusTransitionException(current.Status, status);
        }

        var changed = !string.Equals(title, current.Title, StringComparison.Ordinal)
            || !string.Equals(description, current.Description, StringComparison.Ordinal)
            || status != current.Status
            || priority != current.Priority
            || !string.Equals(type, current.Type, StringComparison.Ordinal)
            || !string.Equals(assignee, current.Assignee, StringComparison.Ordinal)
            || !string.Equals(epicId, current.EpicId, StringComparison.Ordinal)
            || !string.Equals(parentTicketId, current.ParentTicketId, StringComparison.Ordinal)
            || dueDate != current.DueDate
            || request.Tags is not null
            || request.Metadata is not null;

        if (!changed)
        {
            return current;
        }

        var now = _timeProvider.GetUtcNow();
        var (startedAt, completedAt) = ComputeStatusTimes(status, current, now);
        var updated = current with
        {
            Title = title,
            Description = description,
            Status = status,
            Priority = priority,
            Type = type,
            Assignee = assignee,
            EpicId = epicId,
            ParentTicketId = parentTicketId,
            DueDate = dueDate,
            Tags = tags,
            Metadata = metadata,
            StartedAt = startedAt,
            CompletedAt = completedAt,
            UpdatedAt = now
        };

        await _store.WriteAsync(ProjectDataStore.TicketKey(updated.Id), updated, cancellationToken).ConfigureAwait(false);

        var activityAuthor = author ?? "system";
        if (status != current.Status)
        {
            await RecordAsync(updated.ProjectId, updated.Id, ProjectItemType.Ticket, ActivityTypes.TicketStatusChanged,
                $"Ticket '{updated.Title}' status changed from {current.Status} to {status}.",
                activityAuthor,
                cancellationToken,
                ActivityMetadata.From(("from", current.Status.ToString()), ("to", status.ToString()))).ConfigureAwait(false);
            if (status == TicketStatus.Completed)
            {
                await RecordAsync(updated.ProjectId, updated.Id, ProjectItemType.Ticket, ActivityTypes.TicketCompleted,
                    $"Ticket '{updated.Title}' completed.",
                    activityAuthor,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        if (priority != current.Priority)
        {
            await RecordAsync(updated.ProjectId, updated.Id, ProjectItemType.Ticket, ActivityTypes.TicketPriorityChanged,
                $"Ticket '{updated.Title}' priority changed from {current.Priority} to {priority}.",
                activityAuthor,
                cancellationToken,
                ActivityMetadata.From(("from", current.Priority.ToString()), ("to", priority.ToString()))).ConfigureAwait(false);
        }

        if (!string.Equals(assignee, current.Assignee, StringComparison.Ordinal))
        {
            await RecordAsync(updated.ProjectId, updated.Id, ProjectItemType.Ticket, ActivityTypes.TicketAssigned,
                assignee is null
                    ? $"Ticket '{updated.Title}' unassigned."
                    : $"Ticket '{updated.Title}' assigned to {assignee}.",
                activityAuthor,
                cancellationToken,
                ActivityMetadata.From(("assignee", assignee))).ConfigureAwait(false);
        }

        var otherChanged = !string.Equals(title, current.Title, StringComparison.Ordinal)
            || !string.Equals(description, current.Description, StringComparison.Ordinal)
            || !string.Equals(type, current.Type, StringComparison.Ordinal)
            || !string.Equals(epicId, current.EpicId, StringComparison.Ordinal)
            || !string.Equals(parentTicketId, current.ParentTicketId, StringComparison.Ordinal)
            || dueDate != current.DueDate
            || request.Tags is not null
            || request.Metadata is not null;

        if (otherChanged)
        {
            await RecordAsync(updated.ProjectId, updated.Id, ProjectItemType.Ticket, ActivityTypes.TicketUpdated,
                $"Ticket '{updated.Title}' updated.",
                activityAuthor,
                cancellationToken).ConfigureAwait(false);
        }

        return updated;
    }

    public async Task<Ticket> ChangeStatusAsync(string ticketId, TicketStatus status, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(ticketId, nameof(ticketId));
        if (!Enum.IsDefined(status))
        {
            throw new ValidationException(nameof(status), "status is not a valid ticket status.");
        }

        var existing = await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);
        using var lease = await _locks.AcquireProjectAsync(existing.ProjectId, cancellationToken).ConfigureAwait(false);
        var current = await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);

        if (current.Status == status)
        {
            return current;
        }

        if (!_workflow.CanTransition(current.Status, status))
        {
            throw new InvalidStatusTransitionException(current.Status, status);
        }

        var now = _timeProvider.GetUtcNow();
        var (startedAt, completedAt) = ComputeStatusTimes(status, current, now);
        var updated = current with
        {
            Status = status,
            StartedAt = startedAt,
            CompletedAt = completedAt,
            UpdatedAt = now
        };

        await _store.WriteAsync(ProjectDataStore.TicketKey(updated.Id), updated, cancellationToken).ConfigureAwait(false);
        await RecordAsync(updated.ProjectId, updated.Id, ProjectItemType.Ticket, ActivityTypes.TicketStatusChanged,
            $"Ticket '{updated.Title}' status changed from {current.Status} to {status}.",
            "system",
            cancellationToken,
            ActivityMetadata.From(("from", current.Status.ToString()), ("to", status.ToString()))).ConfigureAwait(false);

        if (status == TicketStatus.Completed)
        {
            await RecordAsync(updated.ProjectId, updated.Id, ProjectItemType.Ticket, ActivityTypes.TicketCompleted,
                $"Ticket '{updated.Title}' completed.",
                "system",
                cancellationToken).ConfigureAwait(false);
        }

        return updated;
    }

    public async Task<Ticket> CreateSubtaskAsync(string parentTicketId, CreateTicketRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parentId = Guard.RequireId(parentTicketId, nameof(parentTicketId));
        var parent = await _store.RequireTicketAsync(parentId, cancellationToken).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(request.ProjectId)
            && !string.Equals(request.ProjectId.Trim(), parent.ProjectId, StringComparison.Ordinal))
        {
            throw new ValidationException(nameof(request.ProjectId), "Subtask project must match the parent ticket project.");
        }

        if (!string.IsNullOrWhiteSpace(request.ParentTicketId)
            && !string.Equals(request.ParentTicketId.Trim(), parentId, StringComparison.Ordinal))
        {
            throw new ValidationException(nameof(request.ParentTicketId), "ParentTicketId must match the supplied parent ticket.");
        }

        var subtaskRequest = request with
        {
            ProjectId = parent.ProjectId,
            ParentTicketId = parentId,
            EpicId = request.EpicId ?? parent.EpicId
        };

        return await CreateAsync(subtaskRequest, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Ticket> AddDependencyAsync(string ticketId, string dependencyTicketId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(ticketId, nameof(ticketId));
        var dependencyId = Guard.RequireId(dependencyTicketId, nameof(dependencyTicketId));
        if (string.Equals(id, dependencyId, StringComparison.Ordinal))
        {
            throw new ValidationException(nameof(dependencyTicketId), "A ticket cannot depend on itself.");
        }

        var existing = await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);
        using var lease = await _locks.AcquireProjectAsync(existing.ProjectId, cancellationToken).ConfigureAwait(false);
        var ticket = await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);
        var dependency = await _store.RequireTicketAsync(dependencyId, cancellationToken).ConfigureAwait(false);

        if (!string.Equals(ticket.ProjectId, dependency.ProjectId, StringComparison.Ordinal))
        {
            throw new ValidationException(nameof(dependencyTicketId), "Dependencies must reference tickets in the same project.");
        }

        if (ticket.Dependencies.Contains(dependencyId, StringComparer.Ordinal))
        {
            return ticket;
        }

        var allTickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);
        if (Reaches(allTickets, dependencyId, id))
        {
            throw new CircularReferenceException($"Adding a dependency on ticket '{dependencyId}' would create a circular dependency.");
        }

        var dependencies = ticket.Dependencies.ToList();
        dependencies.Add(dependencyId);
        var now = _timeProvider.GetUtcNow();
        var updated = ticket with { Dependencies = dependencies, UpdatedAt = now };
        await _store.WriteAsync(ProjectDataStore.TicketKey(updated.Id), updated, cancellationToken).ConfigureAwait(false);

        await RecordAsync(updated.ProjectId, updated.Id, ProjectItemType.Ticket, ActivityTypes.TicketDependencyAdded,
            $"Ticket '{updated.Title}' now depends on ticket '{dependency.Title}'.",
            "system",
            cancellationToken,
            ActivityMetadata.From(("dependencyTicketId", dependencyId))).ConfigureAwait(false);

        return updated;
    }

    public async Task<Ticket> RemoveDependencyAsync(string ticketId, string dependencyTicketId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(ticketId, nameof(ticketId));
        var dependencyId = Guard.RequireId(dependencyTicketId, nameof(dependencyTicketId));

        var existing = await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);
        using var lease = await _locks.AcquireProjectAsync(existing.ProjectId, cancellationToken).ConfigureAwait(false);
        var ticket = await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);
        var dependency = await _store.RequireTicketAsync(dependencyId, cancellationToken).ConfigureAwait(false);

        if (!ticket.Dependencies.Contains(dependencyId, StringComparer.Ordinal))
        {
            return ticket;
        }

        var now = _timeProvider.GetUtcNow();
        var dependencies = ticket.Dependencies.Where(value => !string.Equals(value, dependencyId, StringComparison.Ordinal)).ToList();
        var updated = ticket with { Dependencies = dependencies, UpdatedAt = now };
        await _store.WriteAsync(ProjectDataStore.TicketKey(updated.Id), updated, cancellationToken).ConfigureAwait(false);

        await RecordAsync(updated.ProjectId, updated.Id, ProjectItemType.Ticket, ActivityTypes.TicketDependencyRemoved,
            $"Ticket '{updated.Title}' no longer depends on ticket '{dependency.Title}'.",
            "system",
            cancellationToken,
            ActivityMetadata.From(("dependencyTicketId", dependencyId))).ConfigureAwait(false);

        return updated;
    }

    public async Task DeleteAsync(string ticketId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(ticketId, nameof(ticketId));
        var existing = await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(existing.ProjectId, cancellationToken).ConfigureAwait(false);
        var root = await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);
        var allTickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);
        var byId = allTickets.ToDictionary(ticket => ticket.Id, StringComparer.Ordinal);

        var childrenByParent = allTickets
            .Where(ticket => ticket.ParentTicketId is not null)
            .GroupBy(ticket => ticket.ParentTicketId!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(ticket => ticket.Id).ToList(), StringComparer.Ordinal);

        var deletedIds = new HashSet<string>(StringComparer.Ordinal) { root.Id };
        var queue = new Queue<string>();
        queue.Enqueue(root.Id);
        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            if (!childrenByParent.TryGetValue(currentId, out var childIds))
            {
                continue;
            }

            foreach (var childId in childIds)
            {
                if (deletedIds.Add(childId))
                {
                    queue.Enqueue(childId);
                }
            }
        }

        var deletedTickets = deletedIds.Where(byId.ContainsKey).Select(childId => byId[childId]).OrderBy(ticket => ticket.CreatedAt).ToList();
        var now = _timeProvider.GetUtcNow();

        foreach (var ticket in allTickets.Where(ticket => !deletedIds.Contains(ticket.Id) && ticket.Dependencies.Any(deletedIds.Contains)))
        {
            var removedDependencies = ticket.Dependencies.Where(deletedIds.Contains).ToList();
            var remainingDependencies = ticket.Dependencies.Where(dependencyId => !deletedIds.Contains(dependencyId)).ToList();
            var updated = ticket with { Dependencies = remainingDependencies, UpdatedAt = now };
            await _store.WriteAsync(ProjectDataStore.TicketKey(ticket.Id), updated, cancellationToken).ConfigureAwait(false);
            await RecordAsync(updated.ProjectId, updated.Id, ProjectItemType.Ticket, ActivityTypes.TicketUpdated,
                $"Removed dependencies on deleted ticket(s) from ticket '{updated.Title}'.",
                "system",
                cancellationToken,
                ActivityMetadata.FromMany(("removedDependencyTicketIds", removedDependencies))).ConfigureAwait(false);
        }

        var contexts = await _store.ReadCollectionAsync<TicketContextEntry>(ProjectDataStore.ContextPrefix, cancellationToken).ConfigureAwait(false);
        foreach (var context in contexts.Where(context => deletedIds.Contains(context.TicketId)))
        {
            await _store.DeleteAsync(ProjectDataStore.ContextKey(context.Id), cancellationToken).ConfigureAwait(false);
        }

        var resources = await _store.ReadCollectionAsync<ResourceAssociation>(ProjectDataStore.ResourcesPrefix, cancellationToken).ConfigureAwait(false);
        foreach (var resource in resources.Where(resource => deletedIds.Contains(resource.TicketId)))
        {
            await _store.DeleteAsync(ProjectDataStore.ResourceKey(resource.Id), cancellationToken).ConfigureAwait(false);
        }

        var comments = await _store.ReadCollectionAsync<Comment>(ProjectDataStore.CommentsPrefix, cancellationToken).ConfigureAwait(false);
        foreach (var comment in comments.Where(comment => comment.TargetType == ProjectItemType.Ticket && deletedIds.Contains(comment.TargetId)))
        {
            await _store.DeleteAsync(ProjectDataStore.CommentKey(comment.Id), cancellationToken).ConfigureAwait(false);
        }

        var statusMessages = await _store.ReadCollectionAsync<StatusMessage>(ProjectDataStore.StatusMessagesPrefix, cancellationToken).ConfigureAwait(false);
        foreach (var message in statusMessages.Where(message => message.TicketId is not null && deletedIds.Contains(message.TicketId)))
        {
            await _store.DeleteAsync(ProjectDataStore.StatusMessageKey(message.Id), cancellationToken).ConfigureAwait(false);
        }

        foreach (var deletedId in deletedIds)
        {
            await _store.DeleteAsync(ProjectDataStore.TicketKey(deletedId), cancellationToken).ConfigureAwait(false);
        }

        foreach (var deletedTicket in deletedTickets)
        {
            await RecordAsync(deletedTicket.ProjectId, deletedTicket.Id, ProjectItemType.Ticket, ActivityTypes.TicketDeleted,
                $"Ticket '{deletedTicket.Title}' deleted.",
                "system",
                cancellationToken,
                ActivityMetadata.From(("deletedByDeletingTicketId", root.Id))).ConfigureAwait(false);
        }
    }

    private async Task<string?> ResolveUpdatedEpicAsync(Ticket current, UpdateTicketRequest request, CancellationToken cancellationToken)
    {
        if (request.ClearEpicId && request.EpicId is not null)
        {
            throw new ValidationException(nameof(request.EpicId), "EpicId cannot be set while ClearEpicId is true.");
        }

        if (request.ClearEpicId)
        {
            return null;
        }

        if (request.EpicId is null)
        {
            return current.EpicId;
        }

        var epicId = Guard.RequireId(request.EpicId, nameof(request.EpicId));
        var epic = await _store.RequireEpicAsync(epicId, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(epic.ProjectId, current.ProjectId, StringComparison.Ordinal))
        {
            throw new ValidationException(nameof(request.EpicId), "Epic must belong to the same project as the ticket.");
        }

        return epicId;
    }

    private async Task<string?> ResolveUpdatedParentAsync(Ticket current, UpdateTicketRequest request, CancellationToken cancellationToken)
    {
        if (request.ClearParentTicketId && request.ParentTicketId is not null)
        {
            throw new ValidationException(nameof(request.ParentTicketId), "ParentTicketId cannot be set while ClearParentTicketId is true.");
        }

        if (request.ClearParentTicketId)
        {
            return null;
        }

        if (request.ParentTicketId is null)
        {
            return current.ParentTicketId;
        }

        var parentId = Guard.RequireId(request.ParentTicketId, nameof(request.ParentTicketId));
        if (string.Equals(parentId, current.Id, StringComparison.Ordinal))
        {
            throw new CircularReferenceException("A ticket cannot be its own parent.");
        }

        var parent = await _store.RequireTicketAsync(parentId, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(parent.ProjectId, current.ProjectId, StringComparison.Ordinal))
        {
            throw new ValidationException(nameof(request.ParentTicketId), "Parent ticket must belong to the same project as the ticket.");
        }

        var allTickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);
        if (IsAncestor(allTickets, parentId, current.Id))
        {
            throw new CircularReferenceException("The selected parent ticket would create a circular subtask relationship.");
        }

        return parentId;
    }

    private static bool IsAncestor(IReadOnlyList<Ticket> tickets, string startId, string potentialAncestorId)
    {
        var byId = tickets.ToDictionary(ticket => ticket.Id, StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        queue.Enqueue(startId);

        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            if (!visited.Add(currentId))
            {
                continue;
            }

            if (string.Equals(currentId, potentialAncestorId, StringComparison.Ordinal))
            {
                return true;
            }

            if (byId.TryGetValue(currentId, out var ticket) && ticket.ParentTicketId is not null)
            {
                queue.Enqueue(ticket.ParentTicketId);
            }
        }

        return false;
    }

    private static bool Reaches(IReadOnlyList<Ticket> tickets, string startId, string targetId)
    {
        var byId = tickets.ToDictionary(ticket => ticket.Id, StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        queue.Enqueue(startId);

        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            if (!visited.Add(currentId))
            {
                continue;
            }

            if (string.Equals(currentId, targetId, StringComparison.Ordinal))
            {
                return true;
            }

            if (byId.TryGetValue(currentId, out var ticket))
            {
                foreach (var dependencyId in ticket.Dependencies)
                {
                    if (!visited.Contains(dependencyId))
                    {
                        queue.Enqueue(dependencyId);
                    }
                }
            }
        }

        return false;
    }

    private static (DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt) ComputeStatusTimes(
        TicketStatus status,
        Ticket? existing,
        DateTimeOffset now)
    {
        var startedAt = existing?.StartedAt;
        var completedAt = existing?.CompletedAt;

        switch (status)
        {
            case TicketStatus.Backlog:
                startedAt = null;
                completedAt = null;
                break;
            case TicketStatus.Open:
                completedAt = null;
                break;
            case TicketStatus.InProgress:
            case TicketStatus.InReview:
                startedAt ??= now;
                completedAt = null;
                break;
            case TicketStatus.Blocked:
                completedAt = null;
                break;
            case TicketStatus.Completed:
                startedAt ??= now;
                completedAt ??= now;
                break;
            case TicketStatus.Cancelled:
                completedAt = null;
                break;
        }

        return (startedAt, completedAt);
    }

    private static IEnumerable<string> BuildSearchFields(Ticket ticket)
    {
        yield return ticket.Id;
        yield return ticket.Title;
        yield return ticket.Description;
        yield return ticket.Type;
        yield return ticket.Status.ToString();
        yield return ticket.Priority.ToString();
        if (ticket.Assignee is not null)
        {
            yield return ticket.Assignee;
        }

        foreach (var tag in ticket.Tags)
        {
            yield return tag;
        }
    }

    private Task RecordAsync(
        string projectId,
        string targetId,
        ProjectItemType targetType,
        string activityType,
        string description,
        string author,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, JsonElement>? metadata = null) =>
        _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = projectId,
            TargetId = targetId,
            TargetType = targetType,
            ActivityType = activityType,
            Description = description,
            Author = author,
            Metadata = metadata
        }, cancellationToken);
}
