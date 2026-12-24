using System.Buffers.Text;
using System.Security.Cryptography;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Sdk.Validation;

internal static class IdGenerator
{
    public static string New(string prefix) => $"{prefix}_{Guid.NewGuid():N}";
}

internal static class TokenText
{
    /// <summary>Normalises enum-like tokens so "in_progress", "InProgress" and "in-progress" compare equal.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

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

    public static bool ContainsToken(string? haystack, string token)
        => !string.IsNullOrEmpty(haystack) && haystack.Contains(token, StringComparison.OrdinalIgnoreCase);

    public static string[] SplitTerms(string? query) =>
        string.IsNullOrWhiteSpace(query)
            ? []
            : query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static string Snippet(string? text, string? query, int maxLength = 180)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var normalized = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (normalized.Length <= maxLength)
        {
            return normalized;
        }

        var start = 0;
        if (!string.IsNullOrWhiteSpace(query))
        {
            var firstTerm = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (!string.IsNullOrEmpty(firstTerm))
            {
                var index = normalized.IndexOf(firstTerm, StringComparison.OrdinalIgnoreCase);
                if (index > 0)
                {
                    start = Math.Max(0, index - (maxLength / 3));
                }
            }
        }

        if (start + maxLength >= normalized.Length)
        {
            start = Math.Max(0, normalized.Length - maxLength);
            return "…" + normalized[start..];
        }

        var snippet = normalized.Substring(start, maxLength);
        return (start > 0 ? "…" : string.Empty) + snippet + "…";
    }
}

internal static class Guard
{
    private const int MaxIdLength = 128;

    public static string RequireString(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ValidationException(field, $"{field} is required.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ValidationException(field, $"{field} must be {maxLength} characters or fewer.");
        }

        return trimmed;
    }

    public static string OptionalRequiredString(string? value, string field, int maxLength)
        => value is null ? string.Empty : RequireString(value, field, maxLength);

    public static string? OptionalTrimmed(string? value, string field, int maxLength)
    {
        if (value is null)
        {
            return null;
        }

        return RequireString(value, field, maxLength);
    }

    public static string? OptionalText(string? value, string field, int maxLength)
    {
        if (value is null)
        {
            return null;
        }

        if (value.Length > maxLength)
        {
            throw new ValidationException(field, $"{field} must be {maxLength} characters or fewer.");
        }

        return value;
    }

    public static void ValidateId(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ValidationException(field, $"{field} is required.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > MaxIdLength)
        {
            throw new ValidationException(field, $"{field} is too long.");
        }

        foreach (var ch in trimmed)
        {
            if (!(char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-'))
            {
                throw new ValidationException(field, $"{field} contains invalid characters.");
            }
        }
    }

    public static string RequireId(string? value, string field)
    {
        ValidateId(value, field);
        return value!.Trim();
    }

    public static IReadOnlyList<string> NormalizeTags(IReadOnlyList<string>? tags, string field = "tags")
    {
        if (tags is null || tags.Count == 0)
        {
            return [];
        }

        if (tags.Count > 100)
        {
            throw new ValidationException(field, $"{field} may contain at most 100 values.");
        }

        var result = new List<string>(tags.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in tags)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                throw new ValidationException(field, $"{field} cannot contain empty values.");
            }

            var trimmed = tag.Trim();
            if (trimmed.Length > 100)
            {
                throw new ValidationException(field, $"Each tag in {field} must be 100 characters or fewer.");
            }

            if (seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }

        return result;
    }

    public static IReadOnlyList<string> NormalizeRelatedIds(IReadOnlyList<string>? ids, string field)
    {
        if (ids is null || ids.Count == 0)
        {
            return [];
        }

        var result = new List<string>(ids.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            var valid = RequireId(id, field);
            if (seen.Add(valid))
            {
                result.Add(valid);
            }
        }

        return result;
    }

    public static IReadOnlyDictionary<string, System.Text.Json.JsonElement> NormalizeMetadata(
        IReadOnlyDictionary<string, System.Text.Json.JsonElement>? metadata)
    {
        if (metadata is null || metadata.Count == 0)
        {
            return new Dictionary<string, System.Text.Json.JsonElement>();
        }

        if (metadata.Count > 200)
        {
            throw new ValidationException("metadata", "metadata may contain at most 200 entries.");
        }

        var result = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal);
        foreach (var pair in metadata)
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
            {
                throw new ValidationException("metadata", "metadata keys cannot be empty.");
            }

            if (pair.Key.Length > 200)
            {
                throw new ValidationException("metadata", "metadata keys must be 200 characters or fewer.");
            }

            if (!result.TryAdd(pair.Key, pair.Value.ValueKind == System.Text.Json.JsonValueKind.Undefined ? default : pair.Value.Clone()))
            {
                throw new ValidationException("metadata", $"metadata contains duplicate key '{pair.Key}'.");
            }
        }

        return result;
    }

    public static void ValidateDateRange(DateTimeOffset? start, DateTimeOffset? due, string field = "dueDate")
    {
        if (start is not null && due is not null && due < start)
        {
            throw new ValidationException(field, "due date must be on or after the start date.");
        }
    }

    public static void ValidatePage(PageRequest? request)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        if (request.Page < 1)
        {
            throw new ValidationException(nameof(request.Page), "Page must be greater than or equal to 1.");
        }

        if (request.PageSize < 1 || request.PageSize > PageRequest.MaxPageSize)
        {
            throw new ValidationException(nameof(request.PageSize), $"PageSize must be between 1 and {PageRequest.MaxPageSize}.");
        }
    }

    public static void ValidateLimit(int? limit, string field = "limit")
    {
        if (limit is not null && (limit < 1 || limit > 500))
        {
            throw new ValidationException(field, "limit must be between 1 and 500.");
        }
    }

    public static bool TagsMatch(IReadOnlyList<string> actualTags, IReadOnlyList<string>? filterTags)
    {
        if (filterTags is null || filterTags.Count == 0)
        {
            return true;
        }

        foreach (var required in filterTags)
        {
            var normalized = required.Trim();
            if (!actualTags.Any(tag => string.Equals(tag, normalized, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        return true;
    }

    public static bool ContainsAllTerms(IEnumerable<string> fields, IReadOnlyList<string> terms)
    {
        if (terms.Count == 0)
        {
            return true;
        }

        foreach (var term in terms)
        {
            if (!fields.Any(field => field.Contains(term, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        return true;
    }

    public static string[] SplitTerms(string? query) =>
        string.IsNullOrWhiteSpace(query)
            ? []
            : query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
