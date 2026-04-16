namespace ConcurrentApi.Models;

public class CounterResponse
{
    public required string Name { get; init; }
    public long Value { get; init; }
}
