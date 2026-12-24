using System.Text.Json;
using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using AIO.Sdk.Eventing;
using AIO.Sdk.Execution;
using ProjectManagement.Plugin.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Abstractions;

namespace ProjectManagement.Plugin.Tests;

internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    public ManualTimeProvider(DateTimeOffset? start = null) =>
        _now = start ?? new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan delta) => _now = _now.Add(delta);
}

internal sealed class TestProject : IProjectContext
{
    public TestProject(string rootPath)
    {
        RootPath = Path.GetFullPath(rootPath);
        Name = Path.GetFileName(RootPath);
    }

    public string RootPath { get; }
    public string Name { get; }
    public string? ConfigPath => null;

    public string ResolvePath(string path)
    {
        var full = Path.GetFullPath(Path.Combine(RootPath, path));
        if (!full.StartsWith(RootPath, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException($"Path '{path}' resolves outside the project root.");
        }

        return full;
    }

    public bool IsPathWithinProject(string path) =>
        Path.GetFullPath(path).StartsWith(RootPath, StringComparison.Ordinal);
}

internal sealed class TestPluginContext : IPluginContext
{
    public TestPluginContext(string rootPath)
    {
        Project = new TestProject(rootPath);
    }

    public string PluginId => "aio.project-management";
    public IPluginStorage Storage => null!;
    public IPluginLogger Logger => NullLogger.Instance;
    public IProjectContext Project { get; }
    public JsonElement Configuration => default;
    public IEventBus Events => null!;
    public bool HasPermission(AioPermission permission) => true;

    private sealed class NullLogger : IPluginLogger
    {
        public static readonly NullLogger Instance = new();
        public void Debug(string message) { }
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }
}

internal sealed class PluginTestHost : IDisposable
{
    private readonly bool _ownsRoot;

    public PluginTestHost(ITicketWorkflow? workflow = null, IEpicProgressCalculator? progressCalculator = null, string? existingRoot = null)
    {
        if (existingRoot is null)
        {
            ProjectRoot = Path.Combine(Path.GetTempPath(), "aio-project-management-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(ProjectRoot);
            _ownsRoot = true;
        }
        else
        {
            ProjectRoot = existingRoot;
        }

        Time = new ManualTimeProvider();
        System = ProjectManagementSystem.ForProjectRoot(ProjectRoot, Time, workflow, progressCalculator);
        Context = new TestPluginContext(ProjectRoot);
    }

    public string ProjectRoot { get; }
    public string StorageRoot => ProjectManagementSystem.GetStorageRoot(ProjectRoot);
    public ManualTimeProvider Time { get; }
    public ProjectManagementSystem System { get; }
    public TestPluginContext Context { get; }

    public T CreateCapability<T>() where T : ProjectManagementCapabilityBase =>
        (T)Activator.CreateInstance(typeof(T), (Func<IPluginContext, ProjectManagementSystem>)(_ => System))!;

    public Task<CapabilityResult> InvokeAsync<T>(object? arguments) where T : ProjectManagementCapabilityBase =>
        InvokeWithHostAsync(CreateCapability<T>(), JsonSerializer.Serialize(arguments ?? new { }));

    public Task<CapabilityResult> InvokeAsync<T>(string json) where T : ProjectManagementCapabilityBase =>
        InvokeWithHostAsync(CreateCapability<T>(), json);

    public async Task<CapabilityResult> InvokeWithHostAsync(ICapability capability, string json)
    {
        using var document = JsonDocument.Parse(json);
        var invocation = new CapabilityInvocation
        {
            ExecutionId = "exec_test",
            CapabilityId = capability.Describe().Id,
            Arguments = document.RootElement.Clone(),
            Services = Context,
            Execution = null!
        };
        return await capability.ExecuteAsync(invocation, CancellationToken.None).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_ownsRoot && Directory.Exists(ProjectRoot))
        {
            try
            {
                Directory.Delete(ProjectRoot, recursive: true);
            }
            catch (IOException)
            {
                // Best-effort cleanup of the temp workspace.
            }
        }
    }
}

internal static class ResultAssertions
{
    public static JsonObject Ok(this CapabilityResult result)
    {
        Assert.True(result.Success, $"Expected success but got '{result.Error}' ({result.ErrorCode}).");
        return Assert.IsType<JsonObject>(result.Output);
    }

    public static void Failed(this CapabilityResult result, string errorCode)
    {
        Assert.False(result.Success, "Expected capability failure but it succeeded.");
        Assert.Equal(errorCode, result.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    public static string? Text(this JsonNode? node, string property) => node?[property]?.GetValue<string>();
    public static int? Number(this JsonNode? node, string property) => node?[property]?.GetValue<int>();
    public static bool? Flag(this JsonNode? node, string property) => node?[property]?.GetValue<bool>();
    public static JsonArray? Items(this JsonNode? node, string property) => node?[property] as JsonArray;
    public static JsonObject? Obj(this JsonNode? node, string property) => node?[property] as JsonObject;
}
