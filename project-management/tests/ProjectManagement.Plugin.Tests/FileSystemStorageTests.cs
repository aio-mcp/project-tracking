using ProjectManagement.Plugin.Storage;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Plugin.Tests;

public class FileSystemStorageTests : IDisposable
{
    private readonly string _root;

    public FileSystemStorageTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "aio-pm-storage-tests", Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadMissing_WriteReadExistsDelete_WorkAsSpecified()
    {
        var provider = new FileSystemProjectStorageProvider(_root);
        Assert.Equal(Path.GetFullPath(_root), provider.RootPath);
        Assert.Null(await provider.ReadAsync<SampleRecord>("tickets/missing.json"));
        Assert.False(await provider.ExistsAsync("tickets/missing.json"));
        Assert.Empty(await provider.ListKeysAsync("tickets/"));

        var record = new SampleRecord { Id = "tkt_1", Name = "First", Count = 3, UpdatedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) };
        await provider.WriteAsync("tickets/tkt_1.json", record);

        Assert.True(await provider.ExistsAsync("tickets/tkt_1.json"));
        Assert.True(File.Exists(Path.Combine(_root, "tickets", "tkt_1.json")));
        var loaded = await provider.ReadAsync<SampleRecord>("tickets/tkt_1.json");
        Assert.NotNull(loaded);
        Assert.Equal(record.Id, loaded!.Id);
        Assert.Equal(record.Name, loaded.Name);
        Assert.Equal(record.Count, loaded.Count);
        Assert.Equal(record.UpdatedAt, loaded.UpdatedAt);

        var json = await File.ReadAllTextAsync(Path.Combine(_root, "tickets", "tkt_1.json"));
        Assert.Contains("\"name\": \"First\"", json);
        Assert.Contains("\"count\": 3", json);

        await provider.DeleteAsync("tickets/tkt_1.json");
        Assert.False(await provider.ExistsAsync("tickets/tkt_1.json"));
        Assert.Null(await provider.ReadAsync<SampleRecord>("tickets/tkt_1.json"));
        await provider.DeleteAsync("tickets/tkt_1.json");
    }

    [Fact]
    public async Task ListKeys_ReturnsSortedKeysMatchingPrefix_AndIgnoresTempFiles()
    {
        var provider = new FileSystemProjectStorageProvider(_root);
        await provider.WriteAsync("tickets/tkt_b.json", new SampleRecord { Id = "tkt_b", Name = "B" });
        await provider.WriteAsync("tickets/tkt_a.json", new SampleRecord { Id = "tkt_a", Name = "A" });
        await provider.WriteAsync("comments/cmt_1.json", new SampleRecord { Id = "cmt_1", Name = "C" });
        await writerTempAsync(Path.Combine(_root, "tickets"));
        await provider.WriteAsync("projects/prj_1.json", new SampleRecord { Id = "prj_1", Name = "P" });

        Assert.Equal(["tickets/tkt_a.json", "tickets/tkt_b.json"], await provider.ListKeysAsync("tickets/"));
        Assert.Equal(["comments/cmt_1.json"], await provider.ListKeysAsync("comments/"));
        Assert.Empty(await provider.ListKeysAsync("status-messages/"));
        Assert.Equal(4, (await provider.ListKeysAsync("")).Count);
        Assert.Empty(await provider.ListKeysAsync("missing/"));

        async Task writerTempAsync(string directory)
        {
            await File.WriteAllTextAsync(Path.Combine(directory, ".tkt_a.json.123.tmp"), "{not valid json");
        }
    }

    [Fact]
    public async Task InvalidKeysAndPrefixes_AreRejected()
    {
        var provider = new FileSystemProjectStorageProvider(_root);
        var badKeys = new[]
        {
            "",
            "   ",
            "../escape.json",
            "tickets/../../escape.json",
            "tickets/../escape.json",
            "/absolute.json",
            "tickets\\escape.json",
            "tickets//double.json",
            "./tickets/a.json",
            "tickets/./a.json",
            "tickets/a:b.json",
            "tickets\\..\\escape.json"
        };

        foreach (var key in badKeys)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => provider.ReadAsync<SampleRecord>(key));
            await Assert.ThrowsAsync<ArgumentException>(() => provider.WriteAsync(key, new SampleRecord { Id = "x", Name = "x" }));
            await Assert.ThrowsAsync<ArgumentException>(() => provider.DeleteAsync(key));
            await Assert.ThrowsAsync<ArgumentException>(() => provider.ExistsAsync(key));
        }

        foreach (var prefix in new[] { "../", "tickets/../", "/root/", "tickets\\" })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => provider.ListKeysAsync(prefix));
        }

        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(_root)!, "escape.json")));
    }

    [Fact]
    public async Task CorruptOrEmptyJson_ThrowsStorageProviderException()
    {
        Directory.CreateDirectory(Path.Combine(_root, "tickets"));
        await File.WriteAllTextAsync(Path.Combine(_root, "tickets", "corrupt.json"), "{ not valid json");
        await File.WriteAllTextAsync(Path.Combine(_root, "tickets", "empty.json"), "");
        await File.WriteAllTextAsync(Path.Combine(_root, "tickets", "wrong-shape.json"), "[1,2,3]");
        var provider = new FileSystemProjectStorageProvider(_root);

        var corrupt = await Assert.ThrowsAsync<StorageProviderException>(() => provider.ReadAsync<SampleRecord>("tickets/corrupt.json"));
        Assert.Equal("storage_error", corrupt.ErrorCode);
        Assert.Contains("not valid JSON", corrupt.Message);

        var empty = await Assert.ThrowsAsync<StorageProviderException>(() => provider.ReadAsync<SampleRecord>("tickets/empty.json"));
        Assert.Equal("storage_error", empty.ErrorCode);

        var wrongShape = await Assert.ThrowsAsync<StorageProviderException>(() => provider.ReadAsync<SampleRecord>("tickets/wrong-shape.json"));
        Assert.Equal("storage_error", wrongShape.ErrorCode);
    }

    [Fact]
    public async Task SequentialWrites_OverwriteAtomically_AndLeaveNoTempFiles()
    {
        var provider = new FileSystemProjectStorageProvider(_root);
        for (var i = 0; i < 10; i++)
        {
            await provider.WriteAsync("tickets/tkt_same.json", new SampleRecord { Id = "tkt_same", Name = $"Version {i}", Count = i });
        }

        var final = await provider.ReadAsync<SampleRecord>("tickets/tkt_same.json");
        Assert.NotNull(final);
        Assert.Equal(9, final!.Count);
        Assert.Equal("Version 9", final.Name);
        AssertNoTempFiles();

        using var document = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(_root, "tickets", "tkt_same.json")));
        Assert.Equal("tkt_same", document.RootElement.GetProperty("id").GetString());
    }

    [Fact]
    public async Task ConcurrentWritesToSameKey_ProduceValidJsonAndNoCorruption()
    {
        var provider = new FileSystemProjectStorageProvider(_root);
        var tasks = Enumerable.Range(0, 24).Select(index => Task.Run(async () =>
        {
            await provider.WriteAsync("tickets/tkt_race.json", new SampleRecord
            {
                Id = "tkt_race",
                Name = $"Writer {index}",
                Count = index,
                Tags = [$"writer-{index}", "shared"]
            });
        })).ToArray();

        await Task.WhenAll(tasks);

        var loaded = await provider.ReadAsync<SampleRecord>("tickets/tkt_race.json");
        Assert.NotNull(loaded);
        Assert.Equal("tkt_race", loaded!.Id);
        Assert.Contains(loaded.Count, Enumerable.Range(0, 24));
        Assert.Equal("Writer " + loaded.Count, loaded.Name);
        Assert.Equal([$"writer-{loaded.Count}", "shared"], loaded.Tags);
        AssertNoTempFiles();

        using var document = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(_root, "tickets", "tkt_race.json")));
        Assert.Equal("tkt_race", document.RootElement.GetProperty("id").GetString());
    }

    [Fact]
    public async Task ConcurrentWritesToDifferentKeys_AllPersist()
    {
        var provider = new FileSystemProjectStorageProvider(_root);
        await Task.WhenAll(Enumerable.Range(0, 20).Select(index => Task.Run(() =>
            provider.WriteAsync($"tickets/tkt_{index:D2}.json", new SampleRecord { Id = $"tkt_{index:D2}", Name = $"Ticket {index}", Count = index }))));

        var keys = await provider.ListKeysAsync("tickets/");
        Assert.Equal(20, keys.Count);
        for (var index = 0; index < 20; index++)
        {
            var loaded = await provider.ReadAsync<SampleRecord>($"tickets/tkt_{index:D2}.json");
            Assert.NotNull(loaded);
            Assert.Equal(index, loaded!.Count);
        }

        AssertNoTempFiles();
    }

    [Fact]
    public async Task MissingDirectories_AndDeletes_DoNotThrow()
    {
        var provider = new FileSystemProjectStorageProvider(_root);
        await provider.DeleteAsync("tickets/does-not-exist.json");
        Assert.False(await provider.ExistsAsync("tickets/does-not-exist.json"));
        Assert.Empty(await provider.ListKeysAsync("tickets/"));
        Assert.False(Directory.Exists(_root));
    }

    private void AssertNoTempFiles()
    {
        Assert.False(Directory.Exists(_root) && Directory.EnumerateFiles(_root, "*.tmp", SearchOption.AllDirectories).Any(), "Temporary files were left behind.");
    }

    private sealed record SampleRecord
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public int Count { get; init; }
        public DateTimeOffset? UpdatedAt { get; init; }
        public IReadOnlyList<string> Tags { get; init; } = [];
    }
}
