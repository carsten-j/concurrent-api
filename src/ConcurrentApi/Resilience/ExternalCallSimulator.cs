namespace ConcurrentApi.Resilience;

public class ExternalCallSimulator : IExternalCallSimulator
{
    private static readonly Random _random = Random.Shared;

    public async Task<string> CallAsync(CancellationToken ct)
    {
        // Simulate network latency (50-200ms)
        await Task.Delay(_random.Next(50, 200), ct);

        // ~30% failure rate
        if (_random.NextDouble() < 0.3)
            throw new HttpRequestException("Simulated external service failure");

        return "External call succeeded";
    }
}
