using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;
using ProjectManagement.Sdk.Validation;

namespace ProjectManagement.Sdk.Services;

/// <summary>Default implementation of <see cref="IStatusMessageService"/> over an <see cref="IProjectStorageProvider"/>.</summary>
public sealed class StatusMessageService : IStatusMessageService
{
    private readonly ProjectDataStore _store;
    private readonly ProjectLocks _locks;
    private readonly IActivityService _activity;
    private readonly TimeProvider _timeProvider;

    public StatusMessageService(
        IProjectStorageProvider storage,
        IActivityService activityService,
        TimeProvider? timeProvider = null)
    {
        _store = new ProjectDataStore(storage);
        _locks = new ProjectLocks(storage);
        _activity = activityService ?? throw new ArgumentNullException(nameof(activityService));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<StatusMessage> CreateAsync(CreateStatusMessageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var author = Guard.RequireString(request.Author, nameof(request.Author), 200);
        var message = Guard.RequireString(request.Message, nameof(request.Message), 10000);
        var status = request.Status is null
            ? StatusMessageStatuses.Update
            : Guard.RequireString(request.Status, nameof(request.Status), 100);
        var metadata = Guard.NormalizeMetadata(request.Metadata);
        var ticketId = request.TicketId is null ? null : Guard.RequireId(request.TicketId, nameof(request.TicketId));
        var projectId = string.IsNullOrWhiteSpace(request.ProjectId) ? null : Guard.RequireId(request.ProjectId, nameof(request.ProjectId));

        if (ticketId is not null)
        {
            var ticket = await _store.RequireTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
            if (projectId is null)
            {
                projectId = ticket.ProjectId;
            }
            else if (!string.Equals(projectId, ticket.ProjectId, StringComparison.Ordinal))
            {
                throw new ValidationException(nameof(request.ProjectId), "ProjectId must match the ticket's project.");
            }
        }
        else if (projectId is null)
        {
            throw new ValidationException(nameof(request.ProjectId), "Either projectId or ticketId is required.");
        }

        using var lease = await _locks.AcquireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        await _store.RequireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (ticketId is not null)
        {
            await _store.RequireTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
        }

        var now = _timeProvider.GetUtcNow();
        var entry = new StatusMessage
        {
            Id = IdGenerator.New("msg"),
            ProjectId = projectId,
            TicketId = ticketId,
            Author = author,
            Message = message,
            Status = status,
            CreatedAt = now,
            UpdatedAt = now,
            Metadata = metadata
        };

        await _store.WriteAsync(ProjectDataStore.StatusMessageKey(entry.Id), entry, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = projectId,
            TargetId = ticketId ?? projectId,
            TargetType = ticketId is not null ? ProjectItemType.Ticket : ProjectItemType.Project,
            ActivityType = ActivityTypes.StatusMessageCreated,
            Description = $"Status message added ({status}) by {author}.",
            Author = author,
            Metadata = ActivityMetadata.From(("messageId", entry.Id), ("status", status), ("ticketId", ticketId))
        }, cancellationToken).ConfigureAwait(false);

        return entry;
    }

    public async Task<StatusMessage> UpdateAsync(UpdateStatusMessageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var messageId = Guard.RequireId(request.MessageId, nameof(request.MessageId));
        var existing = await _store.RequireStatusMessageAsync(messageId, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(existing.ProjectId, cancellationToken).ConfigureAwait(false);
        var current = await _store.RequireStatusMessageAsync(messageId, cancellationToken).ConfigureAwait(false);

        var message = request.Message is null ? current.Message : Guard.RequireString(request.Message, nameof(request.Message), 10000);
        var status = request.Status is null ? current.Status : Guard.RequireString(request.Status, nameof(request.Status), 100);
        var author = request.Author is null ? current.Author : Guard.RequireString(request.Author, nameof(request.Author), 200);
        var metadata = request.Metadata is null ? current.Metadata : Guard.NormalizeMetadata(request.Metadata);

        var changed = !string.Equals(message, current.Message, StringComparison.Ordinal)
            || !string.Equals(status, current.Status, StringComparison.Ordinal)
            || !string.Equals(author, current.Author, StringComparison.Ordinal)
            || request.Metadata is not null;

        if (!changed)
        {
            return current;
        }

        var updated = current with
        {
            Message = message,
            Status = status,
            Author = author,
            Metadata = metadata,
            UpdatedAt = _timeProvider.GetUtcNow()
        };

        await _store.WriteAsync(ProjectDataStore.StatusMessageKey(updated.Id), updated, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = updated.ProjectId,
            TargetId = updated.TicketId ?? updated.ProjectId,
            TargetType = updated.TicketId is not null ? ProjectItemType.Ticket : ProjectItemType.Project,
            ActivityType = ActivityTypes.StatusMessageUpdated,
            Description = $"Status message updated to '{updated.Status}'.",
            Author = updated.Author,
            Metadata = ActivityMetadata.From(("messageId", updated.Id), ("status", updated.Status))
        }, cancellationToken).ConfigureAwait(false);

        return updated;
    }

    public async Task DeleteAsync(string messageId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(messageId, nameof(messageId));
        var existing = await _store.RequireStatusMessageAsync(id, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(existing.ProjectId, cancellationToken).ConfigureAwait(false);
        var current = await _store.RequireStatusMessageAsync(id, cancellationToken).ConfigureAwait(false);

        await _store.DeleteAsync(ProjectDataStore.StatusMessageKey(id), cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = current.ProjectId,
            TargetId = current.TicketId ?? current.ProjectId,
            TargetType = current.TicketId is not null ? ProjectItemType.Ticket : ProjectItemType.Project,
            ActivityType = ActivityTypes.StatusMessageRemoved,
            Description = $"Status message ({current.Status}) removed.",
            Author = current.Author,
            Metadata = ActivityMetadata.From(("messageId", current.Id), ("status", current.Status))
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StatusMessage>> GetByProjectAsync(string projectId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(projectId, nameof(projectId));
        await _store.RequireProjectAsync(id, cancellationToken).ConfigureAwait(false);
        var messages = await _store.ReadCollectionAsync<StatusMessage>(ProjectDataStore.StatusMessagesPrefix, cancellationToken).ConfigureAwait(false);
        return messages
            .Where(message => string.Equals(message.ProjectId, id, StringComparison.Ordinal))
            .OrderByDescending(message => message.CreatedAt)
            .ThenBy(message => message.Id, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<IReadOnlyList<StatusMessage>> GetByTicketAsync(string ticketId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(ticketId, nameof(ticketId));
        await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);
        var messages = await _store.ReadCollectionAsync<StatusMessage>(ProjectDataStore.StatusMessagesPrefix, cancellationToken).ConfigureAwait(false);
        return messages
            .Where(message => string.Equals(message.TicketId, id, StringComparison.Ordinal))
            .OrderByDescending(message => message.CreatedAt)
            .ThenBy(message => message.Id, StringComparer.Ordinal)
            .ToList();
    }
}
