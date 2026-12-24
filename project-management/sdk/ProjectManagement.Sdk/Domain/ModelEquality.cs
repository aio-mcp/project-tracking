using System.Text.Json;

namespace ProjectManagement.Sdk.Domain;

internal static class ModelEquality
{
    public static bool SequenceEqual<T>(IReadOnlyList<T>? left, IReadOnlyList<T>? right) =>
        ReferenceEquals(left, right)
        || (left is not null && right is not null && left.Count == right.Count && left.SequenceEqual(right));

    public static bool MetadataEqual(IReadOnlyDictionary<string, JsonElement>? left, IReadOnlyDictionary<string, JsonElement>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        foreach (var pair in left)
        {
            if (!right.TryGetValue(pair.Key, out var other) || pair.Value.ValueKind != other.ValueKind)
            {
                return false;
            }

            if (pair.Value.ValueKind != JsonValueKind.Undefined
                && !string.Equals(pair.Value.GetRawText(), other.GetRawText(), StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
