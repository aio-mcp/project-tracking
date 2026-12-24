using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;
using ProjectManagement.Sdk.Validation;

namespace ProjectManagement.Sdk.Services;

/// <summary>Default implementation of <see cref="ITicketContextService"/> over an <see cref="IProjectStorageProvider"/>.</summary>
public sealed class TicketContextService : ITicketContextService
{
    private readonly ProjectDataStore _store;
    private readonly ProjectLocks _locks;
    private readonly IActivityService _activity;
    private readonly TimeProvider _timeProvider;

    public TicketContextService(
        IProjectStorageProvider storage,
        IActivityService activityService,
        TimeProvider? timeProvider = null)
    {
        _store = new ProjectDataStore(storage);
        _locks = new ProjectLocks(storage);
        _activity = activityService ?? throw new ArgumentNullException(nameof(activityService));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<TicketContextEntry> AddAsync(AddTicketContextRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ticketId = Guard.RequireId(request.TicketId, nameof(request.TicketId));
        var title = Guard.RequireString(request.Title, nameof(request.Title), 300);
        var content = Guard.RequireString(request.Content, nameof(request.Content), 50000);
        var type = request.Type is null ? TicketContextTypes.General : Guard.RequireString(request.Type, nameof(request.Type), 100);
        var source = Guard.OptionalTrimmed(request.Source, nameof(request.Source), 2000);
        var createdBy = Guard.OptionalTrimmed(request.CreatedBy, nameof(request.CreatedBy), 200);
        if (!Enum.IsDefined(request.Importance))
        {
            throw new ValidationException(nameof(request.Importance), "importance is not a valid importance level.");
        }

        var tags = Guard.NormalizeTags(request.Tags);
        var metadata = Guard.NormalizeMetadata(request.Metadata);
        var relatedResourceIds = Guard.NormalizeRelatedIds(request.RelatedResourceIds, nameof(request.RelatedResourceIds));

        var existingTicket = await _store.RequireTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
        using var lease = await _locks.AcquireProjectAsync(existingTicket.ProjectId, cancellationToken).ConfigureAwait(false);
        var ticket = await _store.RequireTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);
        await ValidateRelatedResourcesAsync(ticket.Id, relatedResourceIds, cancellationToken).ConfigureAwait(false);

        var now = _timeProvider.GetUtcNow();
        var entry = new TicketContextEntry
        {
            Id = IdGenerator.New("ctx"),
            TicketId = ticketId,
            Type = type,
            Title = title,
            Content = content,
            Source = source,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = createdBy,
            Importance = request.Importance,
            Tags = tags,
            Metadata = metadata,
            RelatedResourceIds = relatedResourceIds
        };

        await _store.WriteAsync(ProjectDataStore.ContextKey(entry.Id), entry, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = ticket.ProjectId,
            TargetId = ticket.Id,
            TargetType = ProjectItemType.Ticket,
            ActivityType = ActivityTypes.ContextAdded,
            Description = $"Context '{entry.Title}' ({entry.Type}) added to ticket '{ticket.Title}'.",
            Author = createdBy ?? "system",
            Metadata = ActivityMetadata.From(("contextId", entry.Id), ("contextType", entry.Type), ("importance", entry.Importance.ToString()))
        }, cancellationToken).ConfigureAwait(false);

        return entry;
    }

    public async Task<TicketContextEntry> UpdateAsync(UpdateTicketContextRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var contextId = Guard.RequireId(request.ContextId, nameof(request.ContextId));
        var existing = await _store.RequireContextAsync(contextId, cancellationToken).ConfigureAwait(false);
        var existingTicket = await _store.RequireTicketAsync(existing.TicketId, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(existingTicket.ProjectId, cancellationToken).ConfigureAwait(false);
        var current = await _store.RequireContextAsync(contextId, cancellationToken).ConfigureAwait(false);
        var ticket = await _store.RequireTicketAsync(current.TicketId, cancellationToken).ConfigureAwait(false);

        var type = request.Type is null ? current.Type : Guard.RequireString(request.Type, nameof(request.Type), 100);
        var title = request.Title is null ? current.Title : Guard.RequireString(request.Title, nameof(request.Title), 300);
        var content = request.Content is null ? current.Content : Guard.RequireString(request.Content, nameof(request.Content), 50000);

        if (request.ClearSource && request.Source is not null)
        {
            throw new ValidationException(nameof(request.Source), "Source cannot be set while ClearSource is true.");
        }

        var source = request.ClearSource
            ? null
            : request.Source is null
                ? current.Source
                : Guard.RequireString(request.Source, nameof(request.Source), 2000);

        var importance = request.Importance ?? current.Importance;
        if (!Enum.IsDefined(importance))
        {
            throw new ValidationException(nameof(request.Importance), "importance is not a valid importance level.");
        }

        var tags = request.Tags is null ? current.Tags : Guard.NormalizeTags(request.Tags);
        var metadata = request.Metadata is null ? current.Metadata : Guard.NormalizeMetadata(request.Metadata);

        IReadOnlyList<string> relatedResourceIds;
        if (request.RelatedResourceIds is null)
        {
            relatedResourceIds = current.RelatedResourceIds;
        }
        else
        {
            relatedResourceIds = Guard.NormalizeRelatedIds(request.RelatedResourceIds, nameof(request.RelatedResourceIds));
            await ValidateRelatedResourcesAsync(ticket.Id, relatedResourceIds, cancellationToken).ConfigureAwait(false);
        }

        var author = Guard.OptionalTrimmed(request.Author, nameof(request.Author), 200);

        var changed = !string.Equals(type, current.Type, StringComparison.Ordinal)
            || !string.Equals(title, current.Title, StringComparison.Ordinal)
            || !string.Equals(content, current.Content, StringComparison.Ordinal)
            || !string.Equals(source, current.Source, StringComparison.Ordinal)
            || importance != current.Importance
            || request.Tags is not null
            || request.Metadata is not null
            || request.RelatedResourceIds is not null;

        if (!changed)
        {
            return current;
        }

        var updated = current with
        {
            Type = type,
            Title = title,
            Content = content,
            Source = source,
            Importance = importance,
            Tags = tags,
            Metadata = metadata,
            RelatedResourceIds = relatedResourceIds,
            UpdatedAt = _timeProvider.GetUtcNow()
        };

        await _store.WriteAsync(ProjectDataStore.ContextKey(updated.Id), updated, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = ticket.ProjectId,
            TargetId = ticket.Id,
            TargetType = ProjectItemType.Ticket,
            ActivityType = ActivityTypes.ContextUpdated,
            Description = $"Context '{updated.Title}' updated on ticket '{ticket.Title}'.",
            Author = author ?? "system",
            Metadata = ActivityMetadata.From(("contextId", updated.Id), ("contextType", updated.Type))
        }, cancellationToken).ConfigureAwait(false);

        return updated;
    }

    public async Task DeleteAsync(string contextId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(contextId, nameof(contextId));
        var existing = await _store.RequireContextAsync(id, cancellationToken).ConfigureAwait(false);
        var existingTicket = await _store.RequireTicketAsync(existing.TicketId, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(existingTicket.ProjectId, cancellationToken).ConfigureAwait(false);
        var entry = await _store.RequireContextAsync(id, cancellationToken).ConfigureAwait(false);
        var ticket = await _store.RequireTicketAsync(entry.TicketId, cancellationToken).ConfigureAwait(false);

        await _store.DeleteAsync(ProjectDataStore.ContextKey(id), cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = ticket.ProjectId,
            TargetId = ticket.Id,
            TargetType = ProjectItemType.Ticket,
            ActivityType = ActivityTypes.ContextRemoved,
            Description = $"Context '{entry.Title}' ({entry.Type}) removed from ticket '{ticket.Title}'.",
            Author = "system",
            Metadata = ActivityMetadata.From(("contextId", entry.Id), ("contextType", entry.Type))
        }, cancellationToken).ConfigureAwait(false);
    }

    public Task<TicketContextEntry?> GetAsync(string contextId, CancellationToken cancellationToken = default) =>
        _store.FindContextAsync(contextId, cancellationToken);

    public async Task<IReadOnlyList<TicketContextEntry>> GetByTicketAsync(string ticketId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(ticketId, nameof(ticketId));
        await _store.RequireTicketAsync(id, cancellationToken).ConfigureAwait(false);
        var entries = await _store.ReadCollectionAsync<TicketContextEntry>(ProjectDataStore.ContextPrefix, cancellationToken).ConfigureAwait(false);
        return entries
            .Where(entry => string.Equals(entry.TicketId, id, StringComparison.Ordinal))
            .OrderBy(entry => entry.CreatedAt)
            .ThenBy(entry => entry.Id, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<IReadOnlyList<TicketContextEntry>> SearchAsync(TicketContextSearchRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ticketId = Guard.RequireId(request.TicketId, nameof(request.TicketId));
        Guard.ValidateLimit(request.Limit);
        await _store.RequireTicketAsync(ticketId, cancellationToken).ConfigureAwait(false);

        var typeFilter = request.Types is { Count: > 0 }
            ? request.Types.Select(TokenText.Normalize).Where(value => value.Length > 0).ToHashSet(StringComparer.Ordinal)
            : null;
        var tagFilter = request.Tags is { Count: > 0 } ? Guard.NormalizeTags(request.Tags) : null;
        var terms = TokenText.SplitTerms(request.Query);
        var fullQuery = request.Query?.Trim();

        var entries = await _store.ReadCollectionAsync<TicketContextEntry>(ProjectDataStore.ContextPrefix, cancellationToken).ConfigureAwait(false);
        var scored = new List<(TicketContextEntry Entry, double Score)>();

        foreach (var entry in entries.Where(entry => string.Equals(entry.TicketId, ticketId, StringComparison.Ordinal)))
        {
            if (typeFilter is not null && !typeFilter.Contains(TokenText.Normalize(entry.Type)))
            {
                continue;
            }

            if (!Guard.TagsMatch(entry.Tags, tagFilter))
            {
                continue;
            }

            if (request.Importance is not null && entry.Importance != request.Importance.Value)
            {
                continue;
            }

            if (request.MinImportance is not null && entry.Importance < request.MinImportance.Value)
            {
                continue;
            }

            if (terms.Length > 0 && !Guard.ContainsAllTerms(BuildSearchFields(entry), terms))
            {
                continue;
            }

            var score = 1 + (int)entry.Importance;
            if (terms.Length > 0)
            {
                foreach (var term in terms)
                {
                    if (TokenText.ContainsToken(entry.Title, term))
                    {
                        score += 4;
                    }

                    if (TokenText.ContainsToken(entry.Content, term))
                    {
                        score += 2;
                    }

                    if (TokenText.ContainsToken(entry.Source, term))
                    {
                        score += 1;
                    }

                    if (entry.Tags.Any(tag => tag.Contains(term, StringComparison.OrdinalIgnoreCase)))
                    {
                        score += 1;
                    }
                }

                if (!string.IsNullOrEmpty(fullQuery) && TokenText.ContainsToken(entry.Title, fullQuery))
                {
                    score += 3;
                }
            }

            scored.Add((entry, score));
        }

        var ordered = scored
            .OrderByDescending(pair => pair.Score)
            .ThenByDescending(pair => pair.Entry.Importance)
            .ThenByDescending(pair => pair.Entry.UpdatedAt)
            .ThenBy(pair => pair.Entry.Id, StringComparer.Ordinal)
            .Select(pair => pair.Entry);

        if (request.Limit is not null)
        {
            ordered = ordered.Take(request.Limit.Value);
        }

        return ordered.ToList();
    }

    private async Task ValidateRelatedResourcesAsync(string ticketId, IReadOnlyList<string> resourceIds, CancellationToken cancellationToken)
    {
        foreach (var resourceId in resourceIds)
        {
            var resource = await _store.RequireResourceAsync(resourceId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(resource.TicketId, ticketId, StringComparison.Ordinal))
            {
                throw new ValidationException(nameof(resourceId), $"Resource '{resourceId}' does not belong to ticket '{ticketId}'.");
            }
        }
    }

    private static IEnumerable<string> BuildSearchFields(TicketContextEntry entry)
    {
        yield return entry.Title;
        yield return entry.Content;
        yield return entry.Type;
        if (entry.Source is not null)
        {
            yield return entry.Source;
        }

        foreach (var tag in entry.Tags)
        {
            yield return tag;
        }
    }
}
