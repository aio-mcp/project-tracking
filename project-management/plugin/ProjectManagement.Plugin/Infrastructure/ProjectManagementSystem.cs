using ProjectManagement.Plugin.Storage;
using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Services;

namespace ProjectManagement.Plugin.Infrastructure;

/// <summary>
/// Creates and exposes the SDK services for a workspace's project-tracking storage.
/// All services share the same storage provider instance so project-scoped locks coordinate mutations.
/// </summary>
public sealed class ProjectManagementSystem
{
    public ProjectManagementSystem(
        string storageRoot,
        TimeProvider? timeProvider = null,
        ITicketWorkflow? workflow = null,
        IEpicProgressCalculator? progressCalculator = null)
        : this(new FileSystemProjectStorageProvider(storageRoot), timeProvider, workflow, progressCalculator)
    {
    }

    public ProjectManagementSystem(
        IProjectStorageProvider storage,
        TimeProvider? timeProvider = null,
        ITicketWorkflow? workflow = null,
        IEpicProgressCalculator? progressCalculator = null)
    {
        ArgumentNullException.ThrowIfNull(storage);
        Storage = storage;

        var time = timeProvider ?? TimeProvider.System;
        Activity = new ActivityService(storage, time);
        Projects = new ProjectManagementService(storage, Activity, time);
        Epics = new EpicService(storage, Activity, time, progressCalculator ?? new DefaultEpicProgressCalculator());
        Tickets = new TicketService(storage, Activity, time, workflow ?? new DefaultTicketWorkflow());
        Context = new TicketContextService(storage, Activity, time);
        Comments = new CommentService(storage, Activity, time);
        StatusMessages = new StatusMessageService(storage, Activity, time);
        Resources = new ResourceService(storage, Activity, time);
        Search = new ProjectSearchService(storage);
    }

    public IProjectStorageProvider Storage { get; }
    public IActivityService Activity { get; }
    public IProjectManagementService Projects { get; }
    public IEpicService Epics { get; }
    public ITicketService Tickets { get; }
    public ITicketContextService Context { get; }
    public ICommentService Comments { get; }
    public IStatusMessageService StatusMessages { get; }
    public IResourceService Resources { get; }
    public IProjectSearchService Search { get; }

    /// <summary>Returns the .aio/project-tracking storage directory for a workspace root.</summary>
    public static string GetStorageRoot(string projectRoot) =>
        Path.Combine(Path.GetFullPath(projectRoot), ".aio", "project-tracking");

    /// <summary>Creates a system whose storage root is &lt;projectRoot&gt;/.aio/project-tracking.</summary>
    public static ProjectManagementSystem ForProjectRoot(
        string projectRoot,
        TimeProvider? timeProvider = null,
        ITicketWorkflow? workflow = null,
        IEpicProgressCalculator? progressCalculator = null) =>
        new(GetStorageRoot(projectRoot), timeProvider, workflow, progressCalculator);
}
