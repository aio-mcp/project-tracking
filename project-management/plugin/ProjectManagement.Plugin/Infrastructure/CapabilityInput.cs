using System.Globalization;
using System.Text.Json;
using AIO.Sdk.Capabilities;
using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Plugin.Infrastructure;

/// <summary>Thrown for malformed or missing MCP capability arguments.</summary>
public sealed class CapabilityInputException : Exception
{
    public CapabilityInputException(string message) : base(message)
    {
    }
}

/// <summary>Typed, forgiving reader for capability invocation arguments.</summary>
public sealed class CapabilityInput
{
    private readonly JsonElement _arguments;

    public CapabilityInput(CapabilityInvocation invocation)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        _arguments = invocation.Arguments.ValueKind == JsonValueKind.Undefined ? default : invocation.Arguments;
    }

    public string RequireString(string name)
    {
        var value = GetString(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new CapabilityInputException($"Argument '{name}' is required and must be a non-empty string.");
        }

        return value;
    }

    public string? GetString(string name)
    {
        var element = GetElement(name);
        if (element is null)
        {
            return null;
        }

        if (element.Value.ValueKind != JsonValueKind.String)
        {
            throw new CapabilityInputException($"Argument '{name}' must be a string.");
        }

        return element.Value.GetString();
    }

    public int? GetInt(string name)
    {
        var element = GetElement(name);
        if (element is null)
        {
            return null;
        }

        if (element.Value.ValueKind != JsonValueKind.Number || !element.Value.TryGetInt32(out var value))
        {
            throw new CapabilityInputException($"Argument '{name}' must be an integer.");
        }

        return value;
    }

    public int GetInt(string name, int defaultValue) => GetInt(name) ?? defaultValue;

    public bool GetBool(string name, bool defaultValue = false)
    {
        var element = GetElement(name);
        if (element is null)
        {
            return defaultValue;
        }

        return element.Value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new CapabilityInputException($"Argument '{name}' must be a boolean.")
        };
    }

    public DateTimeOffset? GetDate(string name)
    {
        var raw = GetString(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (!DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var value))
        {
            throw new CapabilityInputException($"Argument '{name}' must be an ISO-8601 date/time string.");
        }

        return value;
    }

    public IReadOnlyList<string>? GetStringList(string name)
    {
        var element = GetElement(name);
        if (element is null)
        {
            return null;
        }

        if (element.Value.ValueKind == JsonValueKind.String)
        {
            return [element.Value.GetString() ?? string.Empty];
        }

        if (element.Value.ValueKind != JsonValueKind.Array)
        {
            throw new CapabilityInputException($"Argument '{name}' must be an array of strings.");
        }

        var values = new List<string>();
        foreach (var item in element.Value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw new CapabilityInputException($"Argument '{name}' must contain only strings.");
            }

            values.Add(item.GetString() ?? string.Empty);
        }

        return values;
    }

    public IReadOnlyDictionary<string, JsonElement>? GetMetadata(string name)
    {
        var element = GetElement(name);
        if (element is null)
        {
            return null;
        }

        if (element.Value.ValueKind != JsonValueKind.Object)
        {
            throw new CapabilityInputException($"Argument '{name}' must be a JSON object.");
        }

        var metadata = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.Value.EnumerateObject())
        {
            metadata[property.Name] = property.Value.Clone();
        }

        return metadata;
    }

    public TEnum? GetEnum<TEnum>(string name) where TEnum : struct, Enum
    {
        var raw = GetString(name);
        if (raw is null)
        {
            return null;
        }

        return ParseEnum<TEnum>(raw) ?? throw new CapabilityInputException(
            $"Argument '{name}' has invalid value '{raw}'. Valid values: {string.Join(", ", Enum.GetNames<TEnum>())}.");
    }

    public TEnum RequireEnum<TEnum>(string name) where TEnum : struct, Enum =>
        GetEnum<TEnum>(name) ?? throw new CapabilityInputException($"Argument '{name}' is required and must be one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");

    public IReadOnlyList<TEnum>? GetEnumList<TEnum>(string name) where TEnum : struct, Enum
    {
        var values = GetStringList(name);
        if (values is null)
        {
            return null;
        }

        var result = new List<TEnum>(values.Count);
        foreach (var value in values)
        {
            var parsed = ParseEnum<TEnum>(value) ?? throw new CapabilityInputException(
                $"Argument '{name}' has invalid value '{value}'. Valid values: {string.Join(", ", Enum.GetNames<TEnum>())}.");
            result.Add(parsed);
        }

        return result;
    }

    public string? GetQuery() => GetString("query") ?? GetString("text");

    private JsonElement? GetElement(string name)
    {
        if (_arguments.ValueKind != JsonValueKind.Object || !_arguments.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : value;
    }

    public static TEnum? ParseEnum<TEnum>(string raw) where TEnum : struct, Enum
    {
        var normalized = Normalize(raw);
        if (normalized.Length == 0)
        {
            return null;
        }

        if (typeof(TEnum) == typeof(SearchEntityType) && normalized is "ticketcontext" or "contexts")
        {
            return (TEnum)(object)SearchEntityType.Context;
        }

        foreach (var candidate in Enum.GetNames<TEnum>())
        {
            var candidateNormalized = Normalize(candidate);
            if (string.Equals(normalized, candidateNormalized, StringComparison.Ordinal)
                || string.Equals(normalized, candidateNormalized + "s", StringComparison.Ordinal))
            {
                return Enum.Parse<TEnum>(candidate);
            }
        }

        return Enum.TryParse<TEnum>(raw, ignoreCase: true, out var parsed) ? parsed : null;
    }

    private static string Normalize(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
        }

        return builder.ToString();
    }
}
