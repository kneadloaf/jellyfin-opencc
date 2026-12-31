using System.Text;
using Jellyfin.Plugin.OpenCC.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.OpenCC.Tests;

public class ConvertedSubtitleCacheTests
{
    [Fact]
    public async Task Cache_StoresReadsFromMemoryAndDiskAndClears()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "opencc-cache-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var cache = new ConvertedSubtitleCache(tempDir, NullLogger<ConvertedSubtitleCache>.Instance);
            var key = ConvertedSubtitleCache.BuildKey(
                Guid.NewGuid(),
                "source-1",
                2,
                "srt",
                0,
                0,
                false,
                "S2Hk",
                false,
                "stamp-1");

            var payload = Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:00:02,000\n測試\n");
            await cache.SetAsync(key, payload, allowDiskCache: true, CancellationToken.None);

            // Hit from memory
            var memHit = await cache.TryGetAsync(key, allowDiskCache: false, CancellationToken.None);
            Assert.Equal(payload, memHit);

            // Hit from disk on a fresh instance
            var coldCache = new ConvertedSubtitleCache(tempDir, NullLogger<ConvertedSubtitleCache>.Instance);
            var diskHit = await coldCache.TryGetAsync(key, allowDiskCache: true, CancellationToken.None);
            Assert.Equal(payload, diskHit);

            var (memCount, diskCount) = coldCache.GetStats();
            Assert.Equal(1, memCount);
            Assert.Equal(1, diskCount);

            var cleared = coldCache.Clear();
            Assert.True(cleared >= 2);
            Assert.Null(await coldCache.TryGetAsync(key, allowDiskCache: true, CancellationToken.None));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
