namespace ConcurrentApi.Configuration;

public class CacheOptions
{
    public const string SectionName = "Cache";

    public int DefaultTtlSeconds { get; set; } = 30;
    public int MaxCacheSize { get; set; } = 1024;
}
