using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ProjectManagement.Sdk.Abstractions;

namespace ProjectManagement.Sdk.Services;

/// <summary>
/// Process-wide async gates keyed by provider instance + logical lock key. Services sharing the same
/// storage provider instance coordinate read-modify-write operations on a project.
/// </summary>
internal sealed class AsyncKeyedLock
{
    private static readonly ConditionalWeakTable<IProjectStorageProvider, AsyncKeyedLock> Instances = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);

    public static AsyncKeyedLock For(IProjectStorageProvider provider) =>
        Instances.GetValue(provider, static _ => new AsyncKeyedLock());

    public async Task<IDisposable> AcquireAsync(string key, CancellationToken cancellationToken)
    {
        var gate = _gates.GetOrAdd(key, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Releaser(gate);
    }

    private sealed class Releaser : IDisposable
    {
        private SemaphoreSlim? _gate;

        public Releaser(SemaphoreSlim gate) => _gate = gate;

        public void Dispose()
        {
            Interlocked.Exchange(ref _gate, null)?.Release();
        }
    }
}

internal sealed class ProjectLocks
{
    private readonly AsyncKeyedLock _locks;

    public ProjectLocks(IProjectStorageProvider storage) => _locks = AsyncKeyedLock.For(storage);

    public Task<IDisposable> AcquireProjectAsync(string projectId, CancellationToken cancellationToken) =>
        _locks.AcquireAsync($"project:{projectId}", cancellationToken);

    public Task<IDisposable> AcquireProjectsAsync(CancellationToken cancellationToken) =>
        _locks.AcquireAsync("projects", cancellationToken);
}
