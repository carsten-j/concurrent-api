namespace ConcurrentApi.Models;

public class WorkloadResult
{
    public required string Algorithm { get; init; }
    public int Iterations { get; init; }
    public required string ResultHash { get; init; }
    public long ElapsedMs { get; init; }
    public int ThreadId { get; init; }
}
