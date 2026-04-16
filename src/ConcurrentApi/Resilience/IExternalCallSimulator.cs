namespace ConcurrentApi.Resilience;

public interface IExternalCallSimulator
{
    Task<string> CallAsync(CancellationToken ct);
}
