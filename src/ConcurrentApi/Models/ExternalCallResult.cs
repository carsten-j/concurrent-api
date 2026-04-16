namespace ConcurrentApi.Models;

public class ExternalCallResult
{
    public bool Success { get; init; }
    public required string Message { get; init; }
    public int Attempts { get; init; }
    public long ElapsedMs { get; init; }
}
