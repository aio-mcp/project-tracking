namespace ProjectManagement.Sdk.Abstractions;

/// <summary>
/// Storage abstraction used by the default SDK services. Keys are logical, '/'-separated paths
/// (for example <c>tickets/&lt;id&gt;.json</c>). Providers own serialization and durability.
/// </summary>
public interface IProjectStorageProvider
{
    /// <summary>Reads a value by key. Returns <see langword="null"/> when the key does not exist.</summary>
    Task<T?> ReadAsync<T>(string key, CancellationToken cancellationToken = default) where T : class;

    /// <summary>Atomically writes a value at the given key, creating the value or replacing any existing value.</summary>
    Task WriteAsync<T>(string key, T value, CancellationToken cancellationToken = default) where T : class;

    /// <summary>Deletes the value at the given key. Deleting a missing key is a no-op.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Returns whether a value exists at the given key.</summary>
    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Lists keys starting with the supplied prefix, in deterministic order.</summary>
    Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default);
}
