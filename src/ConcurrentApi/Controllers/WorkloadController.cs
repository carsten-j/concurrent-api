using System.Diagnostics;
using ConcurrentApi.Configuration;
using ConcurrentApi.Models;
using ConcurrentApi.Resilience;
using ConcurrentApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Registry;

namespace ConcurrentApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting("fixed")]
public class WorkloadController : ControllerBase
{
    private readonly ICpuWorkloadService _workloadService;
    private readonly ISharedCounterService _counterService;
    private readonly IExternalCallSimulator _externalCallSimulator;
    private readonly ResiliencePipelineProvider<string> _resilienceProvider;
    private readonly IMemoryCache _cache;
    private readonly IOptions<WorkloadOptions> _workloadOptions;
    private readonly IOptions<CacheOptions> _cacheOptions;
    private readonly ILogger<WorkloadController> _logger;

    public WorkloadController(
        ICpuWorkloadService workloadService,
        ISharedCounterService counterService,
        IExternalCallSimulator externalCallSimulator,
        ResiliencePipelineProvider<string> resilienceProvider,
        IMemoryCache cache,
        IOptions<WorkloadOptions> workloadOptions,
        IOptions<CacheOptions> cacheOptions,
        ILogger<WorkloadController> logger)
    {
        _workloadService = workloadService;
        _counterService = counterService;
        _externalCallSimulator = externalCallSimulator;
        _resilienceProvider = resilienceProvider;
        _cache = cache;
        _workloadOptions = workloadOptions;
        _cacheOptions = cacheOptions;
        _logger = logger;
    }

    /// <summary>
    /// Simulate CPU-bound work by computing N iterations of SHA-256 hashing.
    /// </summary>
    [HttpPost("hash")]
    [EnableRateLimiting("concurrency")]
    public async Task<ActionResult<WorkloadResult>> ComputeHash(
        [FromBody] HashRequest request,
        CancellationToken ct)
    {
        var opts = _workloadOptions.Value;
        var iterations = Math.Clamp(
            request.Iterations ?? opts.DefaultHashIterations,
            1,
            opts.MaxHashIterations);

        var cacheKey = $"hash:{iterations}";
        if (_cache.TryGetValue(cacheKey, out WorkloadResult? cached))
        {
            _logger.LogInformation("Cache hit for hash with {Iterations} iterations", iterations);
            return Ok(cached);
        }

        _logger.LogInformation("Starting hash computation with {Iterations} iterations", iterations);
        var result = await _workloadService.ComputeHashAsync(iterations, ct);

        var ttl = TimeSpan.FromSeconds(_cacheOptions.Value.DefaultTtlSeconds);
        _cache.Set(cacheKey, result, ttl);

        return Ok(result);
    }

    /// <summary>
    /// Simulate CPU-bound work by finding primes up to N using a sieve.
    /// </summary>
    [HttpPost("primes")]
    [EnableRateLimiting("concurrency")]
    public async Task<ActionResult<PrimeResult>> ComputePrimes(
        [FromBody] PrimeRequest request,
        CancellationToken ct)
    {
        var opts = _workloadOptions.Value;
        var limit = Math.Clamp(
            request.Limit ?? opts.DefaultPrimeLimit,
            2,
            opts.MaxPrimeLimit);

        var cacheKey = $"primes:{limit}";
        if (_cache.TryGetValue(cacheKey, out PrimeResult? cached))
        {
            _logger.LogInformation("Cache hit for primes with limit {Limit}", limit);
            return Ok(cached);
        }

        _logger.LogInformation("Starting prime computation with limit {Limit}", limit);
        var result = await _workloadService.ComputePrimesAsync(limit, ct);

        var ttl = TimeSpan.FromSeconds(_cacheOptions.Value.DefaultTtlSeconds);
        _cache.Set(cacheKey, result, ttl);

        return Ok(result);
    }

    /// <summary>
    /// Read the current value of a named shared counter.
    /// </summary>
    [HttpGet("counter/{name?}")]
    [ResponseCache(Duration = 0, NoStore = true)]
    public ActionResult<CounterResponse> GetCounter(string name = "default")
    {
        return Ok(_counterService.Get(name));
    }

    /// <summary>
    /// Atomically increment a named shared counter. Demonstrates thread-safe shared state.
    /// </summary>
    [HttpPost("counter/{name?}")]
    public ActionResult<CounterResponse> IncrementCounter(string name = "default")
    {
        var newValue = _counterService.Increment(name);
        _logger.LogDebug("Counter '{Name}' incremented to {Value}", name, newValue);
        return Ok(new CounterResponse { Name = name, Value = newValue });
    }

    /// <summary>
    /// Simulate calling a flaky external service, demonstrating retry and circuit breaker patterns.
    /// </summary>
    [HttpPost("external")]
    public async Task<ActionResult<ExternalCallResult>> CallExternal(CancellationToken ct)
    {
        var pipeline = _resilienceProvider.GetPipeline("external-call");
        var sw = Stopwatch.StartNew();
        int attempts = 0;

        try
        {
            var message = await pipeline.ExecuteAsync(async token =>
            {
                Interlocked.Increment(ref attempts);
                return await _externalCallSimulator.CallAsync(token);
            }, ct);

            sw.Stop();
            return Ok(new ExternalCallResult
            {
                Success = true,
                Message = message,
                Attempts = attempts,
                ElapsedMs = sw.ElapsedMilliseconds
            });
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogWarning(ex, "External call failed after {Attempts} attempts", attempts);
            return StatusCode(503, new ExternalCallResult
            {
                Success = false,
                Message = ex.Message,
                Attempts = attempts,
                ElapsedMs = sw.ElapsedMilliseconds
            });
        }
    }
}
