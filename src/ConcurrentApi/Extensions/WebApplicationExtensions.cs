using ConcurrentApi.HealthChecks;
using ConcurrentApi.Middleware;
using Serilog;

namespace ConcurrentApi.Extensions;

public static class WebApplicationExtensions
{
    public static WebApplication ConfigurePipeline(this WebApplication app)
    {
        // 1. Correlation ID — first, so all downstream logs include it
        app.UseCorrelationId();

        // 2. Serilog request logging — structured request/response logs
        app.UseSerilogRequestLogging();

        // 3. Global exception handler — catches unhandled exceptions
        app.UseGlobalExceptionHandler();

        // 4. Rate limiting — protect against overload
        app.UseRateLimiter();

        // 5. Response caching
        app.UseResponseCaching();

        // 6. Swagger (development only)
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        // 7. Controllers
        app.MapControllers();

        // 8. Health check endpoints
        app.MapHealthChecks("/health/live", new()
        {
            Predicate = registration => registration.Tags.Contains("live")
        });
        app.MapHealthChecks("/health/ready", new()
        {
            Predicate = registration => registration.Tags.Contains("ready")
        });

        return app;
    }

    public static WebApplication ConfigureLifetimeEvents(this WebApplication app)
    {
        var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
        var readinessCheck = app.Services.GetRequiredService<ReadinessHealthCheck>();
        var logger = app.Services.GetRequiredService<ILogger<ReadinessHealthCheck>>();

        lifetime.ApplicationStarted.Register(() =>
        {
            readinessCheck.MarkReady();
            logger.LogInformation("Application started — readiness check is now healthy");
        });

        lifetime.ApplicationStopping.Register(() =>
        {
            readinessCheck.MarkShuttingDown();
            logger.LogInformation("Application is stopping — readiness check is now unhealthy");
        });

        lifetime.ApplicationStopped.Register(() =>
        {
            logger.LogInformation("Application has stopped");
        });

        return app;
    }
}
