using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;
using ProjectManagement.Sdk.Validation;

namespace ProjectManagement.Sdk.Services;

/// <summary>
/// Internal repository helper that owns the logical key layout and common reference lookups.
/// Services use it so storage remains a simple key/value abstraction.
/// </summary>
internal sealed class ProjectDataStore
{
    public const string PrimaryProjectKey = "project.json";
    public const string ProjectsPrefix = "projects/";
    public const string EpicsPrefix = "epics/";
    public const string TicketsPrefix = "tickets/";
    public const string CommentsPrefix = "comments/";
    public const string StatusMessagesPrefix = "status-messages/";
    public const string ContextPrefix = "context/";
    public const string ResourcesPrefix = "resources/";
    public const string ActivityPrefix = "activity/";

    private readonly IProjectStorageProvider _storage;

    public ProjectDataStore(IProjectStorageProvider storage)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
    }

    public static string ProjectKey(string projectId) => $"{ProjectsPrefix}{projectId}.json";
    public static string EpicKey(string epicId) => $"{EpicsPrefix}{epicId}.json";
    public static string TicketKey(string ticketId) => $"{TicketsPrefix}{ticketId}.json";
    public static string CommentKey(string commentId) => $"{CommentsPrefix}{commentId}.json";
    public static string StatusMessageKey(string messageId) => $"{StatusMessagesPrefix}{messageId}.json";
    public static string ContextKey(string contextId) => $"{ContextPrefix}{contextId}.json";
    public static string ResourceKey(string resourceId) => $"{ResourcesPrefix}{resourceId}.json";
    public static string ActivityKey(string activityId) => $"{ActivityPrefix}{activityId}.json";

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken) =>
        _storage.ExistsAsync(key, cancellationToken);

    public Task<T?> ReadAsync<T>(string key, CancellationToken cancellationToken) where T : class =>
        _storage.ReadAsync<T>(key, cancellationToken);

    public Task WriteAsync<T>(string key, T value, CancellationToken cancellationToken) where T : class =>
        _storage.WriteAsync(key, value, cancellationToken);

    public Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        _storage.DeleteAsync(key, cancellationToken);

    public async Task<IReadOnlyList<T>> ReadCollectionAsync<T>(string prefix, CancellationToken cancellationToken) where T : class
    {
        var keys = await _storage.ListKeysAsync(prefix, cancellationToken).ConfigureAwait(false);
        var items = new List<T>(keys.Count);
        foreach (var key in keys)
        {
            var item = await _storage.ReadAsync<T>(key, cancellationToken).ConfigureAwait(false);
            if (item is not null)
            {
                items.Add(item);
            }
        }

        return items;
    }

    public async Task<(Project Project, string Key)> RequireProjectAsync(string projectId, CancellationToken cancellationToken)
    {
        Guard.ValidateId(projectId, nameof(projectId));
        var id = projectId.Trim();

        var primary = await _storage.ReadAsync<Project>(PrimaryProjectKey, cancellationToken).ConfigureAwait(false);
        if (primary is not null && string.Equals(primary.Id, id, StringComparison.Ordinal))
        {
            return (primary, PrimaryProjectKey);
        }

        var secondaryKey = ProjectKey(id);
        var secondary = await _storage.ReadAsync<Project>(secondaryKey, cancellationToken).ConfigureAwait(false);
        if (secondary is not null && string.Equals(secondary.Id, id, StringComparison.Ordinal))
        {
            return (secondary, secondaryKey);
        }

        throw new EntityNotFoundException("Project", id);
    }

    public async Task<Project?> FindProjectAsync(string projectId, CancellationToken cancellationToken)
    {
        try
        {
            return (await RequireProjectAsync(projectId, cancellationToken).ConfigureAwait(false)).Project;
        }
        catch (EntityNotFoundException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<Project>> ReadAllProjectsAsync(CancellationToken cancellationToken)
    {
        var projects = new List<Project>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        var primary = await _storage.ReadAsync<Project>(PrimaryProjectKey, cancellationToken).ConfigureAwait(false);
        if (primary is not null && seen.Add(primary.Id))
        {
            projects.Add(primary);
        }

        foreach (var secondary in await ReadCollectionAsync<Project>(ProjectsPrefix, cancellationToken).ConfigureAwait(false))
        {
            if (seen.Add(secondary.Id))
            {
                projects.Add(secondary);
            }
        }

        return projects
            .OrderBy(project => project.CreatedAt)
            .ThenBy(project => project.Id, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<string> GetNewProjectKeyAsync(string projectId, CancellationToken cancellationToken)
    {
        var primary = await _storage.ReadAsync<Project>(PrimaryProjectKey, cancellationToken).ConfigureAwait(false);
        return primary is null ? PrimaryProjectKey : ProjectKey(projectId);
    }

    public async Task<Epic?> FindEpicAsync(string epicId, CancellationToken cancellationToken)
    {
        Guard.ValidateId(epicId, nameof(epicId));
        var id = epicId.Trim();
        var epic = await _storage.ReadAsync<Epic>(EpicKey(id), cancellationToken).ConfigureAwait(false);
        return epic is not null && string.Equals(epic.Id, id, StringComparison.Ordinal) ? epic : null;
    }

    public async Task<Epic> RequireEpicAsync(string epicId, CancellationToken cancellationToken) =>
        await FindEpicAsync(epicId, cancellationToken).ConfigureAwait(false) ?? throw new EntityNotFoundException("Epic", epicId);

    public async Task<Ticket?> FindTicketAsync(string ticketId, CancellationToken cancellationToken)
    {
        Guard.ValidateId(ticketId, nameof(ticketId));
        var id = ticketId.Trim();
        var ticket = await _storage.ReadAsync<Ticket>(TicketKey(id), cancellationToken).ConfigureAwait(false);
        return ticket is not null && string.Equals(ticket.Id, id, StringComparison.Ordinal) ? ticket : null;
    }

    public async Task<Ticket> RequireTicketAsync(string ticketId, CancellationToken cancellationToken) =>
        await FindTicketAsync(ticketId, cancellationToken).ConfigureAwait(false) ?? throw new EntityNotFoundException("Ticket", ticketId);

    public async Task<TicketContextEntry?> FindContextAsync(string contextId, CancellationToken cancellationToken)
    {
        Guard.ValidateId(contextId, nameof(contextId));
        var id = contextId.Trim();
        var entry = await _storage.ReadAsync<TicketContextEntry>(ContextKey(id), cancellationToken).ConfigureAwait(false);
        return entry is not null && string.Equals(entry.Id, id, StringComparison.Ordinal) ? entry : null;
    }

    public async Task<TicketContextEntry> RequireContextAsync(string contextId, CancellationToken cancellationToken) =>
        await FindContextAsync(contextId, cancellationToken).ConfigureAwait(false) ?? throw new EntityNotFoundException("TicketContextEntry", contextId);

    public async Task<Comment?> FindCommentAsync(string commentId, CancellationToken cancellationToken)
    {
        Guard.ValidateId(commentId, nameof(commentId));
        var id = commentId.Trim();
        var comment = await _storage.ReadAsync<Comment>(CommentKey(id), cancellationToken).ConfigureAwait(false);
        return comment is not null && string.Equals(comment.Id, id, StringComparison.Ordinal) ? comment : null;
    }

    public async Task<Comment> RequireCommentAsync(string commentId, CancellationToken cancellationToken) =>
        await FindCommentAsync(commentId, cancellationToken).ConfigureAwait(false) ?? throw new EntityNotFoundException("Comment", commentId);

    public async Task<StatusMessage?> FindStatusMessageAsync(string messageId, CancellationToken cancellationToken)
    {
        Guard.ValidateId(messageId, nameof(messageId));
        var id = messageId.Trim();
        var message = await _storage.ReadAsync<StatusMessage>(StatusMessageKey(id), cancellationToken).ConfigureAwait(false);
        return message is not null && string.Equals(message.Id, id, StringComparison.Ordinal) ? message : null;
    }

    public async Task<StatusMessage> RequireStatusMessageAsync(string messageId, CancellationToken cancellationToken) =>
        await FindStatusMessageAsync(messageId, cancellationToken).ConfigureAwait(false) ?? throw new EntityNotFoundException("StatusMessage", messageId);

    public async Task<ResourceAssociation?> FindResourceAsync(string resourceId, CancellationToken cancellationToken)
    {
        Guard.ValidateId(resourceId, nameof(resourceId));
        var id = resourceId.Trim();
        var resource = await _storage.ReadAsync<ResourceAssociation>(ResourceKey(id), cancellationToken).ConfigureAwait(false);
        return resource is not null && string.Equals(resource.Id, id, StringComparison.Ordinal) ? resource : null;
    }

    public async Task<ResourceAssociation> RequireResourceAsync(string resourceId, CancellationToken cancellationToken) =>
        await FindResourceAsync(resourceId, cancellationToken).ConfigureAwait(false) ?? throw new EntityNotFoundException("ResourceAssociation", resourceId);

    public async Task<ActivityEntry?> FindActivityAsync(string activityId, CancellationToken cancellationToken)
    {
        Guard.ValidateId(activityId, nameof(activityId));
        var id = activityId.Trim();
        var entry = await _storage.ReadAsync<ActivityEntry>(ActivityKey(id), cancellationToken).ConfigureAwait(false);
        return entry is not null && string.Equals(entry.Id, id, StringComparison.Ordinal) ? entry : null;
    }
}
