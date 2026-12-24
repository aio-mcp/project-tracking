using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Validation;

namespace ProjectManagement.Sdk.Services;

/// <summary>Default unified search implementation over an <see cref="IProjectStorageProvider"/>.</summary>
public sealed class ProjectSearchService : IProjectSearchService
{
    private readonly ProjectDataStore _store;

    public ProjectSearchService(IProjectStorageProvider storage)
    {
        _store = new ProjectDataStore(storage);
    }

    public async Task<PagedResult<ProjectSearchResult>> SearchAsync(ProjectSearchRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        Guard.ValidatePage(request);

        var scopeProjectId = string.IsNullOrWhiteSpace(request.ProjectId)
            ? null
            : Guard.RequireId(request.ProjectId, nameof(request.ProjectId));
        if (scopeProjectId is not null)
        {
            await _store.RequireProjectAsync(scopeProjectId, cancellationToken).ConfigureAwait(false);
        }

        var projects = await _store.ReadCollectionAsync<Project>(ProjectDataStore.ProjectsPrefix, cancellationToken).ConfigureAwait(false);
        var allProjects = new List<Project>();
        var primary = await _store.ReadAsync<Project>(ProjectDataStore.PrimaryProjectKey, cancellationToken).ConfigureAwait(false);
        if (primary is not null)
        {
            allProjects.Add(primary);
        }

        allProjects.AddRange(projects);

        var epics = await _store.ReadCollectionAsync<Epic>(ProjectDataStore.EpicsPrefix, cancellationToken).ConfigureAwait(false);
        var tickets = await _store.ReadCollectionAsync<Ticket>(ProjectDataStore.TicketsPrefix, cancellationToken).ConfigureAwait(false);
        var comments = await _store.ReadCollectionAsync<Comment>(ProjectDataStore.CommentsPrefix, cancellationToken).ConfigureAwait(false);
        var contexts = await _store.ReadCollectionAsync<TicketContextEntry>(ProjectDataStore.ContextPrefix, cancellationToken).ConfigureAwait(false);
        var resources = await _store.ReadCollectionAsync<ResourceAssociation>(ProjectDataStore.ResourcesPrefix, cancellationToken).ConfigureAwait(false);

        var epicById = epics.GroupBy(epic => epic.Id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var ticketById = tickets.GroupBy(ticket => ticket.Id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var projectById = allProjects.GroupBy(project => project.Id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        var candidates = new List<SearchCandidate>();

        foreach (var project in projectById.Values)
        {
            candidates.Add(new SearchCandidate(
                SearchEntityType.Project,
                project.Id,
                project.Id,
                project.Name,
                project.Description,
                project.Status.ToString(),
                null,
                project.Tags,
                project.UpdatedAt,
                []));
        }

        foreach (var epic in epicById.Values)
        {
            candidates.Add(new SearchCandidate(
                SearchEntityType.Epic,
                epic.Id,
                epic.ProjectId,
                epic.Title,
                epic.Description,
                epic.Status.ToString(),
                epic.Priority,
                epic.Tags,
                epic.UpdatedAt,
                []));
        }

        foreach (var ticket in ticketById.Values)
        {
            candidates.Add(new SearchCandidate(
                SearchEntityType.Ticket,
                ticket.Id,
                ticket.ProjectId,
                ticket.Title,
                ticket.Description,
                ticket.Status.ToString(),
                ticket.Priority,
                ticket.Tags,
                ticket.UpdatedAt,
                [ticket.Type, ticket.Assignee ?? string.Empty]));
        }

        foreach (var comment in comments)
        {
            var projectId = ResolveCommentProjectId(comment, epicById, ticketById);
            if (projectId is null)
            {
                continue;
            }

            candidates.Add(new SearchCandidate(
                SearchEntityType.Comment,
                comment.Id,
                projectId,
                $"Comment by {comment.Author}",
                comment.Content,
                null,
                null,
                [],
                comment.UpdatedAt,
                [comment.Author]));
        }

        foreach (var context in contexts)
        {
            if (!ticketById.TryGetValue(context.TicketId, out var ticket))
            {
                continue;
            }

            candidates.Add(new SearchCandidate(
                SearchEntityType.Context,
                context.Id,
                ticket.ProjectId,
                context.Title,
                context.Content,
                null,
                null,
                context.Tags,
                context.UpdatedAt,
                [context.Type, context.Source ?? string.Empty]));
        }

        foreach (var resource in resources)
        {
            if (!ticketById.TryGetValue(resource.TicketId, out var ticket))
            {
                continue;
            }

            candidates.Add(new SearchCandidate(
                SearchEntityType.Resource,
                resource.Id,
                ticket.ProjectId,
                resource.Name,
                $"{resource.Description} {resource.Uri}",
                null,
                null,
                [],
                resource.UpdatedAt ?? resource.CreatedAt,
                [resource.ResourceType, resource.Uri ?? string.Empty]));
        }

        var allowedTypes = request.EntityTypes is { Count: > 0 }
            ? request.EntityTypes.ToHashSet()
            : null;
        var statusFilter = string.IsNullOrWhiteSpace(request.Status) ? null : TokenText.Normalize(request.Status);
        var tagFilter = request.Tags is { Count: > 0 } ? Guard.NormalizeTags(request.Tags) : null;
        var terms = TokenText.SplitTerms(request.Query);
        var fullQuery = request.Query?.Trim();

        var results = new List<ProjectSearchResult>();
        foreach (var candidate in candidates)
        {
            if (scopeProjectId is not null && !string.Equals(candidate.ProjectId, scopeProjectId, StringComparison.Ordinal))
            {
                continue;
            }

            if (allowedTypes is not null && !allowedTypes.Contains(candidate.EntityType))
            {
                continue;
            }

            if (statusFilter is not null && (candidate.Status is null || !string.Equals(TokenText.Normalize(candidate.Status), statusFilter, StringComparison.Ordinal)))
            {
                continue;
            }

            if (request.Priority is not null && candidate.Priority != request.Priority.Value)
            {
                continue;
            }

            if (!Guard.TagsMatch(candidate.Tags, tagFilter))
            {
                continue;
            }

            var fields = BuildFields(candidate);
            if (terms.Length > 0 && !Guard.ContainsAllTerms(fields, terms))
            {
                continue;
            }

            var score = 1.0;
            if (terms.Length > 0)
            {
                foreach (var term in terms)
                {
                    if (candidate.Title.Contains(term, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 4;
                    }

                    if (candidate.Body.Contains(term, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 1;
                    }

                    if (candidate.Tags.Any(tag => tag.Contains(term, StringComparison.OrdinalIgnoreCase)))
                    {
                        score += 1;
                    }
                }

                if (!string.IsNullOrEmpty(fullQuery) && candidate.Title.Contains(fullQuery, StringComparison.OrdinalIgnoreCase))
                {
                    score += 3;
                }
            }

            var snippet = TokenText.Snippet(string.IsNullOrWhiteSpace(candidate.Body) ? candidate.Title : candidate.Body, request.Query);
            results.Add(new ProjectSearchResult
            {
                EntityType = candidate.EntityType,
                Id = candidate.Id,
                ProjectId = candidate.ProjectId,
                Title = candidate.Title,
                Snippet = string.IsNullOrWhiteSpace(snippet) ? null : snippet,
                Status = candidate.Status,
                Priority = candidate.Priority,
                Tags = candidate.Tags,
                Score = score,
                UpdatedAt = candidate.UpdatedAt
            });
        }

        var ordered = terms.Length > 0
            ? results
                .OrderByDescending(result => result.Score)
                .ThenByDescending(result => result.UpdatedAt)
                .ThenBy(result => result.Id, StringComparer.Ordinal)
            : results
                .OrderByDescending(result => result.UpdatedAt)
                .ThenBy(result => result.Id, StringComparer.Ordinal)
                .ThenBy(result => result.EntityType);

        return PagedResult<ProjectSearchResult>.From(ordered.ToList(), request);
    }

    private static string? ResolveCommentProjectId(
        Comment comment,
        IReadOnlyDictionary<string, Epic> epicById,
        IReadOnlyDictionary<string, Ticket> ticketById) =>
        comment.TargetType switch
        {
            ProjectItemType.Project => comment.TargetId,
            ProjectItemType.Epic => epicById.TryGetValue(comment.TargetId, out var epic) ? epic.ProjectId : null,
            ProjectItemType.Ticket => ticketById.TryGetValue(comment.TargetId, out var ticket) ? ticket.ProjectId : null,
            _ => null
        };

    private static List<string> BuildFields(SearchCandidate candidate)
    {
        var fields = new List<string> { candidate.Title, candidate.Body };
        if (candidate.Status is not null)
        {
            fields.Add(candidate.Status);
        }

        if (candidate.Priority is not null)
        {
            fields.Add(candidate.Priority.Value.ToString());
        }

        fields.AddRange(candidate.Tags);
        fields.AddRange(candidate.ExtraFields.Where(value => !string.IsNullOrWhiteSpace(value)));
        return fields;
    }

    private sealed record SearchCandidate(
        SearchEntityType EntityType,
        string Id,
        string? ProjectId,
        string Title,
        string Body,
        string? Status,
        Priority? Priority,
        IReadOnlyList<string> Tags,
        DateTimeOffset UpdatedAt,
        IReadOnlyList<string> ExtraFields);
}
