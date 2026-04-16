namespace ConcurrentApi.Models;

public class PrimeResult
{
    public int Limit { get; init; }
    public int PrimeCount { get; init; }
    public int LargestPrime { get; init; }
    public long ElapsedMs { get; init; }
    public int ThreadId { get; init; }
}
