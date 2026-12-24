using System.Collections.Concurrent;
using AIO.Sdk;

namespace ProjectManagement.Plugin.Infrastructure;

/// <summary>
/// Resolves one shared <see cref="ProjectManagementSystem"/> per workspace root so concurrent
/// MCP calls use the same service instances and storage provider instance.
/// </summary>
internal static class ProjectManagementSystemHost
{
    private static readonly ConcurrentDictionary<string, Lazy<ProjectManagementSystem>> Systems = new(
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    public static ProjectManagementSystem Get(IPluginContext services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var root = Path.GetFullPath(services.Project.RootPath);
        var lazy = Systems.GetOrAdd(
            root,
            static workspaceRoot => new Lazy<ProjectManagementSystem>(
                () => ProjectManagementSystem.ForProjectRoot(workspaceRoot),
                LazyThreadSafetyMode.ExecutionAndPublication));
        return lazy.Value;
    }
}
