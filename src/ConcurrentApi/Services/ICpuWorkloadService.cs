using ConcurrentApi.Models;

namespace ConcurrentApi.Services;

public interface ICpuWorkloadService
{
    Task<WorkloadResult> ComputeHashAsync(int iterations, CancellationToken ct);
    Task<PrimeResult> ComputePrimesAsync(int limit, CancellationToken ct);
}
