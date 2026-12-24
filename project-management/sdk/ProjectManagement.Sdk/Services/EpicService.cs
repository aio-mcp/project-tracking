using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;
using ProjectManagement.Sdk.Validation;

namespace ProjectManagement.Sdk.Services;

/// <summary>Default implementation of <see cref="IEpicService"/> over an <see cref="IProjectStorageProvider"/>.</summary>
public sealed class EpicService : IEpicService
{
    private readonly ProjectDataStore _store;
    private readonly ProjectLocks _locks;
    private readonly IActivityService _activity;
    private readonly TimeProvider _timeProvider;
    private readonly IEpicProgressCalculator _progressCalculator;

    public EpicService(
        IProjectStorageProvider storage,
        IActivityService activityService,
        TimeProvider? timeProvider = null,
        IEpicProgressCalculator? progressCalculator = null)
    {
        _store = new ProjectDataStore(storage);
        _locks = new ProjectLocks(storage);
        _activity = activityService ?? throw new ArgumentNullException(nameof(activityService));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _progressCalculator = progressCalculator ?? new DefaultEpicProgressCalculator();
    }

    public async Task<Epic> CreateAsync(CreateEpicRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var projectId = Guard.RequireId(request.ProjectId, nameof(request.ProjectId));
        var title = Guard.RequireString(request.Title, nameof(request.Title), 300);
        var description = Guard.OptionalText(request.Description, nameof(request.Description), 20000) ?? string.Empty;
        if (!Enum.IsDefined(request.Status))
        {
            throw new ValidationException(nameof(request.Status), "status is not a valid ticket status.");
        }

        if (!Enum.IsDefined(request.Priority))
        {
            throw new ValidationException(nameof(request.Priority), "priority is not a valid priority.");
        }

        Guard.ValidateDateRange(request.StartDate, request.DueDate);
        var tags = Guard.NormalizeTags(request.Tags);
        var metadata = Guard.NormalizeMetadata(request.Metadata);
        var author = Guard.OptionalTrimmed(request.Author, nameof(request.Author), 200) ?? "system";
        var now = _timeProvider.GetUtcNow();

        using var lease = await _locks.AcquireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        await _store.RequireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);

        var epic = new Epic
        {
            Id = IdGenerator.New("epc"),
            ProjectId = projectId,
            Title = title,
            Description = description,
            Status = request.Status,
            Priority = request.Priority,
            StartDate = request.StartDate,
            DueDate = request.DueDate,
            CreatedAt = now,
            UpdatedAt = now,
            Tags = tags,
            Metadata = metadata
        };

        await _store.WriteAsync(ProjectDataStore.EpicKey(epic.Id), epic, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = projectId,
            TargetId = epic.Id,
            TargetType = ProjectItemType.Epic,
            ActivityType = ActivityTypes.EpicCreated,
            Description = $"Epic '{epic.Title}' created.",
            Author = author,
            Metadata = ActivityMetadata.From(("status", epic.Status.ToString()), ("priority", epic.Priority.ToString()))
        }, cancellationToken).ConfigureAwait(false);

        return epic;
    }

    public Task<Epic?> GetAsync(string epicId, CancellationToken cancellationToken = default) =>
        _store.FindEpicAsync(epicId, cancellationToken);

    public async Task<IReadOnlyList<Epic>> GetByProjectAsync(string projectId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(projectId, nameof(projectId));
        await _store.RequireProjectAsync(id, cancellationToken).ConfigureAwait(false);
        var epics = await _store.ReadCollectionAsync<Epic>(ProjectDataStore.EpicsPrefix, cancellationToken).ConfigureAwait(false);
        return epics
            .Where(epic => string.Equals(epic.ProjectId, id, StringComparison.Ordinal))
            .OrderBy(epic => epic.CreatedAt)
            .ThenBy(epic => epic.Id, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<PagedResult<Epic>> QueryAsync(EpicQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        Guard.ValidatePage(query);
        var projectId = Guard.RequireId(query.ProjectId, nameof(query.ProjectId));
        await _store.RequireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);

        var filterTags = query.Tags is { Count: > 0 } ? Guard.NormalizeTags(query.Tags) : null;
        var terms = TokenText.SplitTerms(query.Text);
        var epics = await _store.ReadCollectionAsync<Epic>(ProjectDataStore.EpicsPrefix, cancellationToken).ConfigureAwait(false);

        var filtered = epics
            .Where(epic => string.Equals(epic.ProjectId, projectId, StringComparison.Ordinal))
            .Where(epic => query.Status is null || epic.Status == query.Status.Value)
            .Where(epic => query.Priority is null || epic.Priority == query.Priority.Value)
            .Where(epic => Guard.TagsMatch(epic.Tags, filterTags))
            .Where(epic => terms.Length == 0 || Guard.ContainsAllTerms(BuildSearchFields(epic), terms))
            .OrderBy(epic => epic.CreatedAt)
            .ThenBy(epic => epic.Id, StringComparer.Ordinal)
            .ToList();

        return PagedResult<Epic>.From(filtered, query);
    }

    public async Task<Epic> UpdateAsync(UpdateEpicRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var epicId = Guard.RequireId(request.EpicId, nameof(request.EpicId));
        var existing = await _store.RequireEpicAsync(epicId, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(existing.ProjectId, cancellationToken).ConfigureAwait(false);
        var current = await _store.RequireEpicAsync(epicId, cancellationToken).ConfigureAwait(false);

        var title = request.Title is null ? current.Title : Guard.RequireString(request.Title, nameof(request.Title), 300);
        var description = request.Description is null ? current.Description : Guard.OptionalText(request.Description, nameof(request.Description), 20000)!;
        var status = request.Status ?? current.Status;
        if (!Enum.IsDefined(status))
        {
            throw new ValidationException(nameof(request.Status), "status is not a valid ticket status.");
        }

        var priority = request.Priority ?? current.Priority;
        if (!Enum.IsDefined(priority))
        {
            throw new ValidationException(nameof(request.Priority), "priority is not a valid priority.");
        }

        if (request.ClearStartDate && request.StartDate is not null)
        {
            throw new ValidationException(nameof(request.StartDate), "StartDate cannot be set while ClearStartDate is true.");
        }

        if (request.ClearDueDate && request.DueDate is not null)
        {
            throw new ValidationException(nameof(request.DueDate), "DueDate cannot be set while ClearDueDate is true.");
        }

        var startDate = request.ClearStartDate ? null : request.StartDate ?? current.StartDate;
        var dueDate = request.ClearDueDate ? null : request.DueDate ?? current.DueDate;
        Guard.ValidateDateRange(startDate, dueDate);

        var tags = request.Tags is null ? current.Tags : Guard.NormalizeTags(request.Tags);
        var metadata = request.Metadata is null ? current.Metadata : Guard.NormalizeMetadata(request.Metadata);
        var author = Guard.OptionalTrimmed(request.Author, nameof(request.Author), 200);

        var changed = !string.Equals(title, current.Title, StringComparison.Ordinal)
            || !string.Equals(description, current.Description, StringComparison.Ordinal)
            || status != current.Status
            || priority != current.Priority
            || startDate != current.StartDate
            || dueDate != current.DueDate
            || request.Tags is not null
            || request.Metadata is not null;

        if (!changed)
        {
            return current;
        }

        var now = _timeProvider.GetUtcNow();
        var updated = current with
        {
            Title = title,
            Description = description,
            Status = status,
            Priority = priority,
            StartDate = startDate,
            DueDate = dueDate,
            Tags = tags,
            Metadata = metadata,
            UpdatedAt = now
        };

        await _store.WriteAsync(ProjectDataStore.EpicKey(epicId), updated, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = updated.ProjectId,
            TargetId = updated.Id,
            TargetType = ProjectItemType.Epic,
            ActivityType = ActivityTypes.EpicUpdated,
            Description = $"Epic '{updated.Title}' updated.",
            Author = author ?? "system",
            Metadata = ActivityMetadata.From(
                ("previousStatus", status != current.Status ? current.Status.ToString() : null),
                ("status", status != current.Status ? status.ToString() : null),
                ("previousPriority", priority != current.Priority ? current.Priority.ToString() : null),
                ("priority", priority != current.Priority ? priority.ToString() : null))
        }, cancellationToken).ConfigureAwait(false);

        return updated;
    }

    public async Task DeleteAsync(string epicId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(epicId, nameof(epicId));
        var existing = await _store.RequireEpicAsync(id, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(existing.ProjectId, cancellationToken).ConfigureAwait(false);
        var epic = await _store.RequireEpicAsync(id, cancellationToken).ConfigureAwait(false);
        var now = _timeProvider.GetUtcNow();

        var tickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);
        foreach (var ticket in tickets.Where(ticket => string.Equals(ticket.EpicId, id, StringComparison.Ordinal)))
        {
            var unlinked = ticket with { EpicId = null, UpdatedAt = now };
            await _store.WriteAsync(ProjectDataStore.TicketKey(ticket.Id), unlinked, cancellationToken).ConfigureAwait(false);
            await _activity.RecordAsync(new CreateActivityRequest
            {
                ProjectId = ticket.ProjectId,
                TargetId = ticket.Id,
                TargetType = ProjectItemType.Ticket,
                ActivityType = ActivityTypes.TicketUpdated,
                Description = $"Ticket '{ticket.Title}' unlinked from deleted epic '{epic.Title}'.",
                Author = "system"
            }, cancellationToken).ConfigureAwait(false);
        }

        var comments = await _store.ReadCollectionAsync<Comment>(ProjectDataStore.CommentsPrefix, cancellationToken).ConfigureAwait(false);
        foreach (var comment in comments.Where(comment => comment.TargetType == ProjectItemType.Epic && string.Equals(comment.TargetId, id, StringComparison.Ordinal)))
        {
            await _store.DeleteAsync(ProjectDataStore.CommentKey(comment.Id), cancellationToken).ConfigureAwait(false);
        }

        await _store.DeleteAsync(ProjectDataStore.EpicKey(id), cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = epic.ProjectId,
            TargetId = epic.Id,
            TargetType = ProjectItemType.Epic,
            ActivityType = ActivityTypes.EpicDeleted,
            Description = $"Epic '{epic.Title}' deleted.",
            Author = "system"
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<EpicProgress> GetProgressAsync(string epicId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(epicId, nameof(epicId));
        var epic = await _store.RequireEpicAsync(id, cancellationToken).ConfigureAwait(false);
        var tickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);
        var epicTickets = tickets
            .Where(ticket => string.Equals(ticket.EpicId, epic.Id, StringComparison.Ordinal))
            .ToList();
        return _progressCalculator.Calculate(epic, epicTickets, _timeProvider.GetUtcNow());
    }

    private static IEnumerable<string> BuildSearchFields(Epic epic)
    {
        yield return epic.Title;
        yield return epic.Description;
        yield return epic.Status.ToString();
        yield return epic.Priority.ToString();
        foreach (var tag in epic.Tags)
        {
            yield return tag;
        }
    }
}
