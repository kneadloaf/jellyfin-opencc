using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OpenCC.Services;

/// <summary>
/// Thread-safe in-memory and optional disk cache for converted subtitle payloads.
/// </summary>
public class ConvertedSubtitleCache
{
    private const int MaxMemoryEntries = 64;

    private readonly string _diskCacheDirectory;
    private readonly ILogger<ConvertedSubtitleCache> _logger;
    private readonly ConcurrentDictionary<string, CacheEntry> _memoryCache = new(StringComparer.Ordinal);
    private long _accessCounter;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConvertedSubtitleCache"/> class.
    /// </summary>
    public ConvertedSubtitleCache(string cacheRootPath, ILogger<ConvertedSubtitleCache> logger)
    {
        _diskCacheDirectory = Path.Combine(cacheRootPath, "opencc-subtitles");
        _logger = logger;
    }

    /// <summary>
    /// Computes a stable SHA-256 hex cache key from the supplied components.
    /// </summary>
    public static string BuildKey(
        Guid itemId,
        string mediaSourceId,
        int sourceIndex,
        string format,
        long startPositionTicks,
        long endPositionTicks,
        bool copyTimestamps,
        string profileName,
        bool convertPunctuation,
        string sourceStamp)
    {
        var raw = $"{itemId:N}|{mediaSourceId}|{sourceIndex}|{format.ToLowerInvariant()}|{startPositionTicks}|{endPositionTicks}|{copyTimestamps}|{profileName}|{convertPunctuation}|{sourceStamp}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// Attempts to retrieve a cached converted subtitle payload.
    /// </summary>
    public async Task<byte[]?> TryGetAsync(string key, bool allowDiskCache, CancellationToken cancellationToken)
    {
        if (_memoryCache.TryGetValue(key, out var entry))
        {
            entry.LastAccess = Interlocked.Increment(ref _accessCounter);
            return entry.Data;
        }

        if (!allowDiskCache)
        {
            return null;
        }

        var path = GetDiskPath(key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var data = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            PutMemory(key, data);
            return data;
        }
        catch (IOException ex)
        {
            _logger.LogDebug(ex, "Failed to read OpenCC subtitle cache file {Path}", path);
            return null;
        }
    }

    /// <summary>
    /// Stores a converted subtitle payload in memory and optionally on disk.
    /// </summary>
    public async Task SetAsync(string key, byte[] data, bool allowDiskCache, CancellationToken cancellationToken)
    {
        PutMemory(key, data);

        if (!allowDiskCache)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(_diskCacheDirectory);
            var path = GetDiskPath(key);
            var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            await File.WriteAllBytesAsync(tempPath, data, cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, path, overwrite: true);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Failed to write OpenCC subtitle disk cache for key {Key}", key);
        }
    }

    /// <summary>
    /// Clears all in-memory and on-disk cached converted subtitles.
    /// </summary>
    /// <returns>The number of cleared entries (memory + disk files).</returns>
    public int Clear()
    {
        var cleared = _memoryCache.Count;
        _memoryCache.Clear();

        if (!Directory.Exists(_diskCacheDirectory))
        {
            return cleared;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(_diskCacheDirectory, "*.sub"))
            {
                File.Delete(file);
                cleared++;
            }
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Failed to clear some OpenCC disk cache files in {Directory}", _diskCacheDirectory);
        }

        return cleared;
    }

    /// <summary>
    /// Returns current memory and disk cache counts.
    /// </summary>
    public (int MemoryCount, int DiskCount) GetStats()
    {
        var diskCount = 0;
        if (Directory.Exists(_diskCacheDirectory))
        {
            try
            {
                diskCount = Directory.EnumerateFiles(_diskCacheDirectory, "*.sub").Count();
            }
            catch (IOException)
            {
                diskCount = 0;
            }
        }

        return (_memoryCache.Count, diskCount);
    }

    private void PutMemory(string key, byte[] data)
    {
        if (_memoryCache.Count >= MaxMemoryEntries && !_memoryCache.ContainsKey(key))
        {
            string? oldestKey = null;
            var oldestAccess = long.MaxValue;
            foreach (var kv in _memoryCache)
            {
                if (kv.Value.LastAccess < oldestAccess)
                {
                    oldestAccess = kv.Value.LastAccess;
                    oldestKey = kv.Key;
                }
            }

            if (oldestKey is not null)
            {
                _memoryCache.TryRemove(oldestKey, out _);
            }
        }

        _memoryCache[key] = new CacheEntry(data, Interlocked.Increment(ref _accessCounter));
    }

    private string GetDiskPath(string key) => Path.Combine(_diskCacheDirectory, key + ".sub");

    private sealed class CacheEntry(byte[] data, long lastAccess)
    {
        public byte[] Data { get; } = data;

        public long LastAccess { get; set; } = lastAccess;
    }
}
