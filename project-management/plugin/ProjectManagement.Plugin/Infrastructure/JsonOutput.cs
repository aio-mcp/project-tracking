using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Plugin.Infrastructure;

/// <summary>Serializes SDK results into concise camelCase JSON with flexible enum handling.</summary>
internal static class JsonOutput
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static JsonNode ToNode<T>(T value) => JsonSerializer.SerializeToNode(value, Options) ?? new JsonObject();

    public static JsonObject Paged<T>(string itemsKey, PagedResult<T> result)
    {
        var node = JsonSerializer.SerializeToNode(result, Options)?.AsObject() ?? new JsonObject();
        var items = node["items"]?.DeepClone() ?? new JsonArray();
        node.Remove("items");

        var output = new JsonObject { [itemsKey] = items };
        foreach (var pair in node.ToList())
        {
            node.Remove(pair.Key);
            output[pair.Key] = pair.Value?.DeepClone();
        }

        return output;
    }

    public static JsonObject Object(params (string Key, object? Value)[] properties)
    {
        var result = new JsonObject();
        foreach (var (key, value) in properties)
        {
            result[key] = value switch
            {
                null => null,
                JsonNode node => node.DeepClone(),
                _ => ToNode(value)
            };
        }

        return result;
    }
}

/// <summary>Resolves the default (primary) project for capabilities that allow projectId to be omitted.</summary>
internal static class ProjectDefaults
{
    private const string PrimaryProjectKey = "project.json";

    public static async Task<string> RequireProjectIdAsync(
        ProjectManagementSystem system,
        string? explicitProjectId,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(explicitProjectId))
        {
            return explicitProjectId.Trim();
        }

        var primary = await system.Storage.ReadAsync<Project>(PrimaryProjectKey, cancellationToken).ConfigureAwait(false);
        if (primary is not null)
        {
            return primary.Id;
        }

        var projects = await system.Projects.GetProjectsAsync(cancellationToken).ConfigureAwait(false);
        if (projects.Count == 1)
        {
            return projects[0].Id;
        }

        if (projects.Count == 0)
        {
            throw new ValidationException("No project exists yet. Create a project first or provide projectId.");
        }

        throw new ValidationException("Multiple projects exist and none is the primary project. Provide projectId explicitly.");
    }

    public static async Task<string?> TryGetDefaultProjectIdAsync(ProjectManagementSystem system, CancellationToken cancellationToken)
    {
        var primary = await system.Storage.ReadAsync<Project>(PrimaryProjectKey, cancellationToken).ConfigureAwait(false);
        if (primary is not null)
        {
            return primary.Id;
        }

        var projects = await system.Projects.GetProjectsAsync(cancellationToken).ConfigureAwait(false);
        return projects.Count == 1 ? projects[0].Id : null;
    }
}
