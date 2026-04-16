using System.Threading.RateLimiting;
using ConcurrentApi.Configuration;
using ConcurrentApi.HealthChecks;
using ConcurrentApi.Resilience;
using ConcurrentApi.Services;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;

namespace ConcurrentApi.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWorkloadServices(this IServiceCollection services)
    {
        services.AddTransient<ICpuWorkloadService, CpuWorkloadService>();
        services.AddSingleton<ISharedCounterService, SharedCounterService>();
        return services;
    }

    public static IServiceCollection AddResilienceServices(this IServiceCollection services)
    {
        services.AddTransient<IExternalCallSimulator, ExternalCallSimulator>();

        services.AddResiliencePipeline("external-call", builder =>
        {
            builder
                .AddRetry(new RetryStrategyOptions
                {
                    MaxRetryAttempts = 3,
                    Delay = TimeSpan.FromMilliseconds(200),
                    BackoffType = DelayBackoffType.Exponential,
                    ShouldHandle = new PredicateBuilder().Handle<HttpRequestException>()
                })
                .AddCircuitBreaker(new CircuitBreakerStrategyOptions
                {
                    FailureRatio = 0.5,
                    SamplingDuration = TimeSpan.FromSeconds(10),
                    MinimumThroughput = 5,
                    BreakDuration = TimeSpan.FromSeconds(30),
                    ShouldHandle = new PredicateBuilder().Handle<HttpRequestException>()
                })
                .AddTimeout(TimeSpan.FromSeconds(5));
        });

        return services;
    }

    public static IServiceCollection AddCachingServices(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddResponseCaching();
        return services;
    }

    public static IServiceCollection AddRateLimitingServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var options = configuration
            .GetSection(RateLimitingOptions.SectionName)
            .Get<RateLimitingOptions>() ?? new RateLimitingOptions();

        services.AddRateLimiter(limiterOptions =>
        {
            limiterOptions.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            limiterOptions.AddFixedWindowLimiter("fixed", opt =>
            {
                opt.PermitLimit = options.PermitLimit;
                opt.Window = TimeSpan.FromSeconds(options.WindowSeconds);
                opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
                opt.QueueLimit = options.QueueLimit;
            });

            limiterOptions.AddConcurrencyLimiter("concurrency", opt =>
            {
                opt.PermitLimit = options.ConcurrencyPermitLimit;
                opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
                opt.QueueLimit = options.ConcurrencyQueueLimit;
            });

            limiterOptions.OnRejected = async (context, ct) =>
            {
                context.HttpContext.Response.ContentType = "application/problem+json";
                await context.HttpContext.Response.WriteAsJsonAsync(new
                {
                    type = "https://tools.ietf.org/html/rfc6585#section-4",
                    title = "Too Many Requests",
                    status = 429,
                    detail = "Rate limit exceeded. Please retry after a short delay."
                }, ct);
            };
        });

        return services;
    }

    public static IServiceCollection AddHealthCheckServices(this IServiceCollection services)
    {
        var readinessCheck = new ReadinessHealthCheck();
        services.AddSingleton(readinessCheck);

        services.AddHealthChecks()
            .AddCheck<LivenessHealthCheck>("liveness", tags: ["live"])
            .AddCheck("readiness",readinessCheck, tags: ["ready"]);

        return services;
    }
}
