namespace ConcurrentApi.Configuration;

public class WorkloadOptions
{
    public const string SectionName = "Workload";

    public int DefaultHashIterations { get; set; } = 100_000;
    public int MaxHashIterations { get; set; } = 10_000_000;
    public int DefaultPrimeLimit { get; set; } = 100_000;
    public int MaxPrimeLimit { get; set; } = 10_000_000;
}
