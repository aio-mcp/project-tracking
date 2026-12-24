using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Validation;

namespace ProjectManagement.Sdk.Services;

/// <summary>Records and queries the append-only project activity history.</summary>
public sealed class ActivityService : IActivityService
{
    private readonly ProjectDataStore _store;
    private readonly TimeProvider _timeProvider;

    public ActivityService(IProjectStorageProvider storage, TimeProvider? timeProvider = null)
    {
        _store = new ProjectDataStore(storage);
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<ActivityEntry> RecordAsync(CreateActivityRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var projectId = Guard.RequireId(request.ProjectId, nameof(request.ProjectId));
        var targetId = Guard.RequireId(request.TargetId, nameof(request.TargetId));
        var activityType = Guard.RequireString(request.ActivityType, nameof(request.ActivityType), 100);
        var description = Guard.RequireString(request.Description, nameof(request.Description), 4000);
        var author = Guard.OptionalTrimmed(request.Author, nameof(request.Author), 200) ?? "system";

        await _store.RequireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);

        var entry = new ActivityEntry
        {
            Id = IdGenerator.New("act"),
            ProjectId = projectId,
            TargetId = targetId,
            TargetType = request.TargetType,
            ActivityType = activityType,
            Description = description,
            Author = author,
            CreatedAt = _timeProvider.GetUtcNow(),
            Metadata = Guard.NormalizeMetadata(request.Metadata)
        };

        await _store.WriteAsync(ProjectDataStore.ActivityKey(entry.Id), entry, cancellationToken).ConfigureAwait(false);
        return entry;
    }

    public async Task<ActivityEntry?> GetAsync(string activityId, CancellationToken cancellationToken = default) =>
        await _store.FindActivityAsync(activityId, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ActivityEntry>> GetByProjectAsync(string projectId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(projectId, nameof(projectId));
        await _store.RequireProjectAsync(id, cancellationToken).ConfigureAwait(false);
        var entries = await _store.ReadCollectionAsync<ActivityEntry>(ProjectDataStore.ActivityPrefix, cancellationToken).ConfigureAwait(false);
        return Sorted(entries.Where(entry => string.Equals(entry.ProjectId, id, StringComparison.Ordinal)));
    }

    public async Task<IReadOnlyList<ActivityEntry>> GetByTargetAsync(
        string targetId,
        ProjectItemType? targetType = null,
        CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(targetId, nameof(targetId));
        var entries = await _store.ReadCollectionAsync<ActivityEntry>(ProjectDataStore.ActivityPrefix, cancellationToken).ConfigureAwait(false);
        return Sorted(entries.Where(entry =>
            string.Equals(entry.TargetId, id, StringComparison.Ordinal)
            && (targetType is null || entry.TargetType == targetType.Value)));
    }

    public async Task<PagedResult<ActivityEntry>> QueryAsync(ActivityQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        Guard.ValidatePage(query);
        if (query.From is not null && query.To is not null && query.To < query.From)
        {
            throw new Exceptions.ValidationException(nameof(query.To), "'to' must be on or after 'from'.");
        }

        if (query.TargetId is not null)
        {
            Guard.ValidateId(query.TargetId, nameof(query.TargetId));
        }

        var projectId = string.IsNullOrWhiteSpace(query.ProjectId)
            ? null
            : Guard.RequireId(query.ProjectId, nameof(query.ProjectId));

        if (projectId is not null)
        {
            await _store.RequireProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        }

        var entries = await _store.ReadCollectionAsync<ActivityEntry>(ProjectDataStore.ActivityPrefix, cancellationToken).ConfigureAwait(false);
        IEnumerable<ActivityEntry> filtered = entries;

        if (projectId is not null)
        {
            filtered = filtered.Where(entry => string.Equals(entry.ProjectId, projectId, StringComparison.Ordinal));
        }

        if (query.TargetId is not null)
        {
            var targetId = query.TargetId.Trim();
            filtered = filtered.Where(entry => string.Equals(entry.TargetId, targetId, StringComparison.Ordinal));
        }

        if (query.TargetType is not null)
        {
            filtered = filtered.Where(entry => entry.TargetType == query.TargetType.Value);
        }

        if (query.ActivityTypes is { Count: > 0 })
        {
            var types = query.ActivityTypes.Select(TokenText.Normalize).Where(type => type.Length > 0).ToHashSet(StringComparer.Ordinal);
            filtered = filtered.Where(entry => types.Contains(TokenText.Normalize(entry.ActivityType)));
        }

        if (!string.IsNullOrWhiteSpace(query.Author))
        {
            filtered = filtered.Where(entry => string.Equals(entry.Author, query.Author.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (query.From is not null)
        {
            filtered = filtered.Where(entry => entry.CreatedAt >= query.From.Value);
        }

        if (query.To is not null)
        {
            filtered = filtered.Where(entry => entry.CreatedAt <= query.To.Value);
        }

        return PagedResult<ActivityEntry>.From(Sorted(filtered), query);
    }

    private static IReadOnlyList<ActivityEntry> Sorted(IEnumerable<ActivityEntry> entries) =>
        entries
            .OrderByDescending(entry => entry.CreatedAt)
            .ThenBy(entry => entry.Id, StringComparer.Ordinal)
            .ToList();
}
