using System.Text.Json;

namespace ProjectManagement.Sdk.Services;

internal static class ActivityMetadata
{
    public static IReadOnlyDictionary<string, JsonElement> From(params (string Key, string? Value)[] values)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            if (value is not null)
            {
                result[key] = JsonSerializer.SerializeToElement(value);
            }
        }

        return result;
    }

    public static IReadOnlyDictionary<string, JsonElement> FromMany(params (string Key, IEnumerable<string> Values)[] values)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (key, items) in values)
        {
            result[key] = JsonSerializer.SerializeToElement(items.ToList());
        }

        return result;
    }
}
