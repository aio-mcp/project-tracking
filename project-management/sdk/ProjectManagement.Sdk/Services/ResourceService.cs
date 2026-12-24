using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;
using ProjectManagement.Sdk.Validation;

namespace ProjectManagement.Sdk.Services;

/// <summary>Default implementation of <see cref="IResourceService"/> over an <see cref="IProjectStorageProvider"/>.</summary>
public sealed class ResourceService : IResourceService
{
    private readonly ProjectDataStore _store;
    private readonly ProjectLocks _locks;
    private readonly IActivityService _activity;
    private readonly TimeProvider _timeProvider;

    public ResourceService(
        IProjectStorageProvider storage,
        IActivityService activityService,
        TimeProvider? timeProvider = null)
    {
        _store = new ProjectDataStore(storage);
        _locks = new ProjectLocks(storage);
        _activity = activityService ?? throw new ArgumentNullException(nameof(activityService));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<ResourceAssociation> AssociateAsync(AssociateResourceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ticketId = Guard.RequireId(request.TicketId, nameof(request.TicketId));
        var resourceType = Guard.RequireString(request.ResourceType, nameof(request.ResourceType), 100);
        var name = Guard.RequireString(request.Name, nameof(request.Name), 300);
        var uri = Guard.OptionalTrimmed(request.Uri, nameof(request.Uri), 2000);
        var description = Guard.OptionalText(request.Description, nameof(request.Description), 4000);
        var metadata = Guard.NormalizeMetadata(request.Metadata);
        var author = Guard.OptionalTrimmed(request.Author, nameof(request.Author), 200) ?? "system";

        var initialTicket = await _store.RequireTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
        using var lease = await _locks.AcquireProjectAsync(initialTicket.ProjectId, cancellationToken).ConfigureAwait(false);
        var ticket = await _store.RequireTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);

        var now = _timeProvider.GetUtcNow();
        var resource = new ResourceAssociation
        {
            Id = IdGenerator.New("res"),
            TicketId = ticketId,
            ResourceType = resourceType,
            Name = name,
            Uri = uri,
            Description = description,
            CreatedAt = now,
            UpdatedAt = now,
            Metadata = metadata
        };

        await _store.WriteAsync(ProjectDataStore.ResourceKey(resource.Id), resource, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = ticket.ProjectId,
            TargetId = ticket.Id,
            TargetType = ProjectItemType.Ticket,
            ActivityType = ActivityTypes.ResourceAssociated,
            Description = $"Resource '{resource.Name}' ({resource.ResourceType}) associated with ticket '{ticket.Title}'.",
            Author = author,
            Metadata = ActivityMetadata.From(("resourceId", resource.Id), ("resourceType", resource.ResourceType), ("uri", resource.Uri))
        }, cancellationToken).ConfigureAwait(false);

        return resource;
    }

    public Task<ResourceAssociation?> GetAsync(string resourceId, CancellationToken cancellationToken = default) =>
        _store.FindResourceAsync(resourceId, cancellationToken);

    public async Task<IReadOnlyList<ResourceAssociation>> GetByTicketAsync(string ticketId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(ticketId, nameof(ticketId));
        await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);
        var resources = await _store.ReadCollectionAsync<ResourceAssociation>(ProjectDataStore.ResourcesPrefix, cancellationToken).ConfigureAwait(false);
        return resources
            .Where(resource => string.Equals(resource.TicketId, id, StringComparison.Ordinal))
            .OrderBy(resource => resource.CreatedAt)
            .ThenBy(resource => resource.Id, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<ResourceAssociation> UpdateAsync(UpdateResourceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resourceId = Guard.RequireId(request.ResourceId, nameof(request.ResourceId));
        var existing = await _store.RequireResourceAsync(resourceId, cancellationToken).ConfigureAwait(false);
        var existingTicket = await _store.RequireTicketAsync(existing.TicketId, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(existingTicket.ProjectId, cancellationToken).ConfigureAwait(false);
        var current = await _store.RequireResourceAsync(resourceId, cancellationToken).ConfigureAwait(false);
        var ticket = await _store.RequireTicketAsync(current.TicketId, cancellationToken).ConfigureAwait(false);

        var resourceType = request.ResourceType is null ? current.ResourceType : Guard.RequireString(request.ResourceType, nameof(request.ResourceType), 100);
        var name = request.Name is null ? current.Name : Guard.RequireString(request.Name, nameof(request.Name), 300);

        if (request.ClearUri && request.Uri is not null)
        {
            throw new ValidationException(nameof(request.Uri), "Uri cannot be set while ClearUri is true.");
        }

        var uri = request.ClearUri
            ? null
            : request.Uri is null
                ? current.Uri
                : Guard.RequireString(request.Uri, nameof(request.Uri), 2000);

        if (request.ClearDescription && request.Description is not null)
        {
            throw new ValidationException(nameof(request.Description), "Description cannot be set while ClearDescription is true.");
        }

        var description = request.ClearDescription
            ? null
            : request.Description is null
                ? current.Description
                : Guard.OptionalText(request.Description, nameof(request.Description), 4000);

        var metadata = request.Metadata is null ? current.Metadata : Guard.NormalizeMetadata(request.Metadata);
        var author = Guard.OptionalTrimmed(request.Author, nameof(request.Author), 200);

        var changed = !string.Equals(resourceType, current.ResourceType, StringComparison.Ordinal)
            || !string.Equals(name, current.Name, StringComparison.Ordinal)
            || !string.Equals(uri, current.Uri, StringComparison.Ordinal)
            || !string.Equals(description, current.Description, StringComparison.Ordinal)
            || request.Metadata is not null;

        if (!changed)
        {
            return current;
        }

        var updated = current with
        {
            ResourceType = resourceType,
            Name = name,
            Uri = uri,
            Description = description,
            Metadata = metadata,
            UpdatedAt = _timeProvider.GetUtcNow()
        };

        await _store.WriteAsync(ProjectDataStore.ResourceKey(updated.Id), updated, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = ticket.ProjectId,
            TargetId = ticket.Id,
            TargetType = ProjectItemType.Ticket,
            ActivityType = ActivityTypes.ResourceUpdated,
            Description = $"Resource '{updated.Name}' updated on ticket '{ticket.Title}'.",
            Author = author ?? "system",
            Metadata = ActivityMetadata.From(("resourceId", updated.Id), ("resourceType", updated.ResourceType))
        }, cancellationToken).ConfigureAwait(false);

        return updated;
    }

    public async Task RemoveAsync(string resourceId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(resourceId, nameof(resourceId));
        var existing = await _store.RequireResourceAsync(id, cancellationToken).ConfigureAwait(false);
        var existingTicket = await _store.RequireTicketAsync(existing.TicketId, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(existingTicket.ProjectId, cancellationToken).ConfigureAwait(false);
        var current = await _store.RequireResourceAsync(id, cancellationToken).ConfigureAwait(false);
        var ticket = await _store.RequireTicketAsync(current.TicketId, cancellationToken).ConfigureAwait(false);

        await _store.DeleteAsync(ProjectDataStore.ResourceKey(id), cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = ticket.ProjectId,
            TargetId = ticket.Id,
            TargetType = ProjectItemType.Ticket,
            ActivityType = ActivityTypes.ResourceRemoved,
            Description = $"Resource '{current.Name}' ({current.ResourceType}) removed from ticket '{ticket.Title}'.",
            Author = "system",
            Metadata = ActivityMetadata.From(("resourceId", current.Id), ("resourceType", current.ResourceType))
        }, cancellationToken).ConfigureAwait(false);
    }
}
