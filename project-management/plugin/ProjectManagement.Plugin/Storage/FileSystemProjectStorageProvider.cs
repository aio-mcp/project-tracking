using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Plugin.Storage;

/// <summary>
/// JSON filesystem implementation of <see cref="IProjectStorageProvider"/>. Keys are '/'-separated
/// relative paths confined to <see cref="RootPath"/>. Writes use a temp file in the destination
/// directory followed by an atomic move; per-file gates prevent concurrent writers from interleaving.
/// </summary>
public sealed class FileSystemProjectStorageProvider : IProjectStorageProvider
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> FileGates = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public FileSystemProjectStorageProvider(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            throw new ArgumentException("Storage root path is required.", nameof(rootPath));
        }

        RootPath = Path.GetFullPath(rootPath);
    }

    /// <summary>Absolute path to the storage root directory.</summary>
    public string RootPath { get; }

    public async Task<T?> ReadAsync<T>(string key, CancellationToken cancellationToken = default) where T : class
    {
        var path = ResolveKeyPath(key);
        try
        {
            byte[] bytes;
            await using (var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
                bytes = buffer.ToArray();
            }

            if (bytes.Length == 0)
            {
                throw new StorageProviderException($"Stored value at '{key}' is empty or corrupt.");
            }

            return JsonSerializer.Deserialize<T>(bytes, SerializerOptions);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (JsonException exception)
        {
            throw new StorageProviderException($"Stored value at '{key}' is not valid JSON for {typeof(T).Name}.", exception);
        }
        catch (NotSupportedException exception)
        {
            throw new StorageProviderException($"Stored value at '{key}' could not be deserialized as {typeof(T).Name}.", exception);
        }
        catch (IOException exception)
        {
            throw new StorageProviderException($"Could not read storage key '{key}'.", exception);
        }
    }

    public async Task WriteAsync<T>(string key, T value, CancellationToken cancellationToken = default) where T : class
    {
        ArgumentNullException.ThrowIfNull(value);

        var path = ResolveKeyPath(key);
        var gate = FileGates.GetOrAdd(path, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        string? tempPath = null;
        try
        {
            byte[] json;
            try
            {
                json = JsonSerializer.SerializeToUtf8Bytes(value, value.GetType(), SerializerOptions);
            }
            catch (JsonException exception)
            {
                throw new StorageProviderException($"Could not serialize value for storage key '{key}'.", exception);
            }
            catch (NotSupportedException exception)
            {
                throw new StorageProviderException($"Value for storage key '{key}' cannot be serialized.", exception);
            }

            var directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);

            var fileName = Path.GetFileName(path);
            tempPath = Path.Combine(directory, $".{fileName}.{Guid.NewGuid():N}.tmp");

            await using (var stream = new FileStream(
                tempPath,
                new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    Share = FileShare.None,
                    Options = FileOptions.Asynchronous | FileOptions.WriteThrough,
                    PreallocationSize = json.Length
                }))
            {
                await stream.WriteAsync(json, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, path, overwrite: true);
            tempPath = null;
        }
        catch (IOException exception)
        {
            throw new StorageProviderException($"Could not write storage key '{key}'.", exception);
        }
        finally
        {
            if (tempPath is not null)
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch (IOException)
                {
                    // Best-effort cleanup of an incomplete temp file; the destination remains untouched.
                }
            }

            gate.Release();
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = ResolveKeyPath(key);
        var gate = FileGates.GetOrAdd(path, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException exception)
        {
            throw new StorageProviderException($"Could not delete storage key '{key}'.", exception);
        }
        finally
        {
            gate.Release();
        }
    }

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(File.Exists(ResolveKeyPath(key)));
    }

    public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalizedPrefix = prefix ?? string.Empty;
        var directory = ResolvePrefixDirectory(normalizedPrefix);
        if (!Directory.Exists(directory))
        {
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        try
        {
            var keys = new List<string>();
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var relative = Path.GetRelativePath(RootPath, file).Replace(Path.DirectorySeparatorChar, '/');
                if (relative.StartsWith(normalizedPrefix, StringComparison.Ordinal))
                {
                    keys.Add(relative);
                }
            }

            keys.Sort(StringComparer.Ordinal);
            return Task.FromResult<IReadOnlyList<string>>(keys);
        }
        catch (DirectoryNotFoundException)
        {
            return Task.FromResult<IReadOnlyList<string>>([]);
        }
        catch (IOException exception)
        {
            throw new StorageProviderException($"Could not list storage keys under prefix '{normalizedPrefix}'.", exception);
        }
    }

    private string ResolveKeyPath(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Storage key must not be empty.", nameof(key));
        }

        if (key.Contains('\\') || key.Contains('\0') || key.StartsWith('/') || Path.IsPathRooted(key))
        {
            throw new ArgumentException($"Storage key '{key}' is invalid.", nameof(key));
        }

        var segments = key.Split('/');
        foreach (var segment in segments)
        {
            ValidateSegment(segment, key);
        }

        var candidate = Path.GetFullPath(Path.Combine([RootPath, .. segments]));
        EnsureWithinRoot(candidate, key);
        return candidate;
    }

    private string ResolvePrefixDirectory(string prefix)
    {
        if (prefix.Length == 0)
        {
            return RootPath;
        }

        if (prefix.Contains('\\') || prefix.Contains('\0') || prefix.StartsWith('/') || Path.IsPathRooted(prefix))
        {
            throw new ArgumentException($"Storage key prefix '{prefix}' is invalid.", nameof(prefix));
        }

        var trimmed = prefix.TrimEnd('/');
        if (trimmed.Length == 0)
        {
            return RootPath;
        }

        var segments = trimmed.Split('/');
        foreach (var segment in segments)
        {
            ValidateSegment(segment, prefix);
        }

        var directory = Path.GetFullPath(Path.Combine([RootPath, .. segments]));
        EnsureWithinRoot(directory, prefix);
        return directory;
    }

    private static void ValidateSegment(string segment, string key)
    {
        if (segment.Length == 0
            || segment is "." or ".."
            || segment.Contains(':')
            || segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException($"Storage key '{key}' is invalid.", nameof(key));
        }
    }

    private void EnsureWithinRoot(string candidate, string key)
    {
        var rootWithSeparator = RootPath.EndsWith(Path.DirectorySeparatorChar)
            ? RootPath
            : RootPath + Path.DirectorySeparatorChar;
        var compare = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!candidate.StartsWith(rootWithSeparator, compare) && !string.Equals(candidate, RootPath, compare))
        {
            throw new ArgumentException($"Storage key '{key}' escapes the storage root.", nameof(key));
        }
    }
}
