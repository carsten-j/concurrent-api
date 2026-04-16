using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using ConcurrentApi.Models;

namespace ConcurrentApi.Services;

public class CpuWorkloadService : ICpuWorkloadService
{
    public async Task<WorkloadResult> ComputeHashAsync(int iterations, CancellationToken ct)
    {
        return await Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var data = Encoding.UTF8.GetBytes("concurrent-api-payload");

            for (int i = 0; i < iterations; i++)
            {
                if (i % 1000 == 0)
                    ct.ThrowIfCancellationRequested();

                data = SHA256.HashData(data);
            }

            sw.Stop();
            return new WorkloadResult
            {
                Algorithm = "SHA256",
                Iterations = iterations,
                ResultHash = Convert.ToHexString(data),
                ElapsedMs = sw.ElapsedMilliseconds,
                ThreadId = Environment.CurrentManagedThreadId
            };
        }, ct);
    }

    public async Task<PrimeResult> ComputePrimesAsync(int limit, CancellationToken ct)
    {
        return await Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();

            // Sieve of Eratosthenes
            var sieve = new bool[limit + 1];
            Array.Fill(sieve, true);
            sieve[0] = sieve[1] = false;

            for (int i = 2; (long)i * i <= limit; i++)
            {
                if (!sieve[i]) continue;

                if (i % 1000 == 0)
                    ct.ThrowIfCancellationRequested();

                for (int j = i * i; j <= limit; j += i)
                    sieve[j] = false;
            }

            ct.ThrowIfCancellationRequested();

            int count = 0;
            int largest = 0;
            for (int i = 2; i <= limit; i++)
            {
                if (sieve[i])
                {
                    count++;
                    largest = i;
                }
            }

            sw.Stop();
            return new PrimeResult
            {
                Limit = limit,
                PrimeCount = count,
                LargestPrime = largest,
                ElapsedMs = sw.ElapsedMilliseconds,
                ThreadId = Environment.CurrentManagedThreadId
            };
        }, ct);
    }
}
