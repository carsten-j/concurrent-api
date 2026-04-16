namespace ConcurrentApi.Configuration;

public class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public int PermitLimit { get; set; } = 100;
    public int WindowSeconds { get; set; } = 60;
    public int QueueLimit { get; set; } = 10;
    public int ConcurrencyPermitLimit { get; set; } = 10;
    public int ConcurrencyQueueLimit { get; set; } = 5;
}
