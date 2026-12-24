using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Services;

namespace ProjectManagement.Sdk.Tests;

internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    public ManualTimeProvider(DateTimeOffset? start = null) =>
        _now = start ?? new DateTimeOffset(2026, 1, 15, 9, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan delta) => _now = _now.Add(delta);
}

/// <summary>JSON-backed in-memory provider that exercises serialization round-trips in SDK tests.</summary>
internal sealed class InMemoryStorageProvider : IProjectStorageProvider
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly ConcurrentDictionary<string, string> _items = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, string> Raw => _items;

    public Task<T?> ReadAsync<T>(string key, CancellationToken cancellationToken = default) where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_items.TryGetValue(key, out var json))
        {
            return Task.FromResult<T?>(null);
        }

        return Task.FromResult(JsonSerializer.Deserialize<T>(json, Options));
    }

    public Task WriteAsync<T>(string key, T value, CancellationToken cancellationToken = default) where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        _items[key] = JsonSerializer.Serialize(value, Options);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _items.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_items.ContainsKey(key));
    }

    public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<string> keys = _items.Keys
            .Where(key => key.StartsWith(prefix, StringComparison.Ordinal))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult(keys);
    }
}

internal sealed class SdkTestHost
{
    public InMemoryStorageProvider Storage { get; } = new();
    public ManualTimeProvider Time { get; } = new();
    public ActivityService Activity { get; }
    public ProjectManagementService Projects { get; }
    public EpicService Epics { get; }
    public TicketService Tickets { get; }
    public TicketContextService Context { get; }
    public CommentService Comments { get; }
    public StatusMessageService StatusMessages { get; }
    public ResourceService Resources { get; }
    public ProjectSearchService Search { get; }

    public SdkTestHost(ITicketWorkflow? workflow = null, IEpicProgressCalculator? progressCalculator = null)
    {
        Activity = new ActivityService(Storage, Time);
        Projects = new ProjectManagementService(Storage, Activity, Time);
        Epics = new EpicService(Storage, Activity, Time, progressCalculator ?? new DefaultEpicProgressCalculator());
        Tickets = new TicketService(Storage, Activity, Time, workflow ?? new DefaultTicketWorkflow());
        Context = new TicketContextService(Storage, Activity, Time);
        Comments = new CommentService(Storage, Activity, Time);
        StatusMessages = new StatusMessageService(Storage, Activity, Time);
        Resources = new ResourceService(Storage, Activity, Time);
        Search = new ProjectSearchService(Storage);
    }

    public Task<Project> CreateProjectAsync(string name = "Test Project") =>
        Projects.CreateProjectAsync(new CreateProjectRequest { Name = name });

    public Task<Epic> CreateEpicAsync(string projectId, string title = "Test Epic", TicketStatus status = TicketStatus.Backlog, Priority priority = Priority.Normal) =>
        Epics.CreateAsync(new CreateEpicRequest { ProjectId = projectId, Title = title, Status = status, Priority = priority });

    public Task<Ticket> CreateTicketAsync(
        string projectId,
        string title = "Test Ticket",
        string? epicId = null,
        TicketStatus status = TicketStatus.Backlog,
        Priority priority = Priority.Normal,
        string? type = null,
        string? assignee = null,
        IReadOnlyList<string>? tags = null,
        string? parentTicketId = null,
        string? author = null) =>
        Tickets.CreateAsync(new CreateTicketRequest
        {
            ProjectId = projectId,
            EpicId = epicId,
            ParentTicketId = parentTicketId,
            Title = title,
            Status = status,
            Priority = priority,
            Type = type,
            Assignee = assignee,
            Tags = tags,
            Author = author
        });

    public Task<TicketContextEntry> AddContextAsync(
        string ticketId,
        string title = "Finding",
        string content = "Detailed content",
        string? type = null,
        ContextImportance importance = ContextImportance.Normal,
        string? source = null,
        string? createdBy = null,
        IReadOnlyList<string>? tags = null,
        IReadOnlyList<string>? relatedResourceIds = null,
        IReadOnlyDictionary<string, JsonElement>? metadata = null) =>
        Context.AddAsync(new AddTicketContextRequest
        {
            TicketId = ticketId,
            Title = title,
            Content = content,
            Type = type,
            Importance = importance,
            Source = source,
            CreatedBy = createdBy,
            Tags = tags,
            RelatedResourceIds = relatedResourceIds,
            Metadata = metadata
        });

    public Task<ResourceAssociation> AssociateResourceAsync(
        string ticketId,
        string name = "Document",
        string resourceType = "document",
        string? uri = null,
        string? description = null) =>
        Resources.AssociateAsync(new AssociateResourceRequest
        {
            TicketId = ticketId,
            Name = name,
            ResourceType = resourceType,
            Uri = uri,
            Description = description
        });

    public Task<Comment> AddCommentAsync(string targetId, ProjectItemType targetType, string content, string author = "tester") =>
        Comments.CreateAsync(new CreateCommentRequest
        {
            TargetId = targetId,
            TargetType = targetType,
            Author = author,
            Content = content
        });

    public Task<StatusMessage> AddStatusAsync(string author, string message, string? projectId = null, string? ticketId = null, string? status = null) =>
        StatusMessages.CreateAsync(new CreateStatusMessageRequest
        {
            ProjectId = projectId,
            TicketId = ticketId,
            Author = author,
            Message = message,
            Status = status
        });
}
