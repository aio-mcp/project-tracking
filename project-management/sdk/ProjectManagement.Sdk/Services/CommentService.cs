using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;
using ProjectManagement.Sdk.Validation;

namespace ProjectManagement.Sdk.Services;

/// <summary>Default implementation of <see cref="ICommentService"/> over an <see cref="IProjectStorageProvider"/>.</summary>
public sealed class CommentService : ICommentService
{
    private readonly ProjectDataStore _store;
    private readonly ProjectLocks _locks;
    private readonly IActivityService _activity;
    private readonly TimeProvider _timeProvider;

    public CommentService(
        IProjectStorageProvider storage,
        IActivityService activityService,
        TimeProvider? timeProvider = null)
    {
        _store = new ProjectDataStore(storage);
        _locks = new ProjectLocks(storage);
        _activity = activityService ?? throw new ArgumentNullException(nameof(activityService));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<Comment> CreateAsync(CreateCommentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var targetId = Guard.RequireId(request.TargetId, nameof(request.TargetId));
        if (!Enum.IsDefined(request.TargetType))
        {
            throw new ValidationException(nameof(request.TargetType), "targetType is not a valid target type.");
        }

        var author = Guard.RequireString(request.Author, nameof(request.Author), 200);
        var content = Guard.RequireString(request.Content, nameof(request.Content), 20000);
        var metadata = Guard.NormalizeMetadata(request.Metadata);

        var initialTarget = await ResolveTargetAsync(targetId, request.TargetType, cancellationToken).ConfigureAwait(false);
        using var lease = await _locks.AcquireProjectAsync(initialTarget.ProjectId, cancellationToken).ConfigureAwait(false);
        var target = await ResolveTargetAsync(targetId, request.TargetType, cancellationToken).ConfigureAwait(false);

        var now = _timeProvider.GetUtcNow();
        var comment = new Comment
        {
            Id = IdGenerator.New("cmt"),
            TargetId = targetId,
            TargetType = request.TargetType,
            Author = author,
            Content = content,
            CreatedAt = now,
            UpdatedAt = now,
            Metadata = metadata
        };

        await _store.WriteAsync(ProjectDataStore.CommentKey(comment.Id), comment, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = target.ProjectId,
            TargetId = targetId,
            TargetType = request.TargetType,
            ActivityType = ActivityTypes.CommentAdded,
            Description = $"Comment added by {author} to {target.Label} '{target.Title}'.",
            Author = author,
            Metadata = ActivityMetadata.From(("commentId", comment.Id))
        }, cancellationToken).ConfigureAwait(false);

        return comment;
    }

    public async Task<Comment> UpdateAsync(UpdateCommentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var commentId = Guard.RequireId(request.CommentId, nameof(request.CommentId));
        var existing = await _store.RequireCommentAsync(commentId, cancellationToken).ConfigureAwait(false);
        var initialTarget = await ResolveTargetAsync(existing.TargetId, existing.TargetType, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(initialTarget.ProjectId, cancellationToken).ConfigureAwait(false);
        var current = await _store.RequireCommentAsync(commentId, cancellationToken).ConfigureAwait(false);
        var target = await ResolveTargetAsync(current.TargetId, current.TargetType, cancellationToken).ConfigureAwait(false);

        var content = Guard.RequireString(request.Content, nameof(request.Content), 20000);
        var metadata = request.Metadata is null ? current.Metadata : Guard.NormalizeMetadata(request.Metadata);
        if (string.Equals(content, current.Content, StringComparison.Ordinal) && request.Metadata is null)
        {
            return current;
        }

        var updated = current with
        {
            Content = content,
            Metadata = metadata,
            UpdatedAt = _timeProvider.GetUtcNow()
        };

        await _store.WriteAsync(ProjectDataStore.CommentKey(updated.Id), updated, cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = target.ProjectId,
            TargetId = updated.TargetId,
            TargetType = updated.TargetType,
            ActivityType = ActivityTypes.CommentUpdated,
            Description = $"Comment by {updated.Author} updated on {target.Label} '{target.Title}'.",
            Author = updated.Author,
            Metadata = ActivityMetadata.From(("commentId", updated.Id))
        }, cancellationToken).ConfigureAwait(false);

        return updated;
    }

    public async Task DeleteAsync(string commentId, CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(commentId, nameof(commentId));
        var existing = await _store.RequireCommentAsync(id, cancellationToken).ConfigureAwait(false);
        var initialTarget = await ResolveTargetAsync(existing.TargetId, existing.TargetType, cancellationToken).ConfigureAwait(false);

        using var lease = await _locks.AcquireProjectAsync(initialTarget.ProjectId, cancellationToken).ConfigureAwait(false);
        var current = await _store.RequireCommentAsync(id, cancellationToken).ConfigureAwait(false);
        var target = await ResolveTargetAsync(current.TargetId, current.TargetType, cancellationToken).ConfigureAwait(false);

        await _store.DeleteAsync(ProjectDataStore.CommentKey(id), cancellationToken).ConfigureAwait(false);

        await _activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = target.ProjectId,
            TargetId = current.TargetId,
            TargetType = current.TargetType,
            ActivityType = ActivityTypes.CommentRemoved,
            Description = $"Comment by {current.Author} removed from {target.Label} '{target.Title}'.",
            Author = current.Author,
            Metadata = ActivityMetadata.From(("commentId", current.Id))
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Comment>> GetByTargetAsync(
        string targetId,
        ProjectItemType targetType,
        CancellationToken cancellationToken = default)
    {
        var id = Guard.RequireId(targetId, nameof(targetId));
        if (!Enum.IsDefined(targetType))
        {
            throw new ValidationException(nameof(targetType), "targetType is not a valid target type.");
        }

        await ResolveTargetAsync(id, targetType, cancellationToken).ConfigureAwait(false);
        var comments = await _store.ReadCollectionAsync<Comment>(ProjectDataStore.CommentsPrefix, cancellationToken).ConfigureAwait(false);
        return comments
            .Where(comment => comment.TargetType == targetType && string.Equals(comment.TargetId, id, StringComparison.Ordinal))
            .OrderBy(comment => comment.CreatedAt)
            .ThenBy(comment => comment.Id, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<CommentTarget> ResolveTargetAsync(string targetId, ProjectItemType targetType, CancellationToken cancellationToken)
    {
        switch (targetType)
        {
            case ProjectItemType.Project:
            {
                var project = await _store.RequireProjectAsync(targetId, cancellationToken).ConfigureAwait(false);
                return new CommentTarget(project.Project.Id, "project", project.Project.Name);
            }
            case ProjectItemType.Epic:
            {
                var epic = await _store.RequireEpicAsync(targetId, cancellationToken).ConfigureAwait(false);
                return new CommentTarget(epic.ProjectId, "epic", epic.Title);
            }
            case ProjectItemType.Ticket:
            {
                var ticket = await _store.RequireTicketAsync(targetId, cancellationToken).ConfigureAwait(false);
                return new CommentTarget(ticket.ProjectId, "ticket", ticket.Title);
            }
            default:
                throw new ValidationException(nameof(targetType), "targetType is not a valid target type.");
        }
    }

    private sealed record CommentTarget(string ProjectId, string Label, string Title);
}
