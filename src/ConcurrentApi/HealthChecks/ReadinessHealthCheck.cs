using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ConcurrentApi.HealthChecks;

public class ReadinessHealthCheck : IHealthCheck
{
    private volatile bool _isReady = false;
    private volatile bool _isShuttingDown = false;

    public void MarkReady() => _isReady = true;
    public void MarkShuttingDown() => _isShuttingDown = true;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (_isShuttingDown)
            return Task.FromResult(HealthCheckResult.Unhealthy("Application is shutting down"));

        if (!_isReady)
            return Task.FromResult(HealthCheckResult.Unhealthy("Application is starting up"));

        return Task.FromResult(HealthCheckResult.Healthy("Application is ready"));
    }
}
