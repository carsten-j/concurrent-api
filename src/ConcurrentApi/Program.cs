using ConcurrentApi.Configuration;
using ConcurrentApi.Extensions;
using Serilog;
using Serilog.Formatting.Compact;

var builder = WebApplication.CreateBuilder(args);

// Serilog
builder.Host.UseSerilog(
    (context, services, configuration) =>
        configuration
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Application", "ConcurrentApi")
            .WriteTo.Console(new RenderedCompactJsonFormatter())
);

// Configuration — Options pattern
builder.Services.Configure<WorkloadOptions>(
    builder.Configuration.GetSection(WorkloadOptions.SectionName)
);
builder.Services.Configure<RateLimitingOptions>(
    builder.Configuration.GetSection(RateLimitingOptions.SectionName)
);
builder.Services.Configure<CacheOptions>(
    builder.Configuration.GetSection(CacheOptions.SectionName)
);

// Framework services
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Application services (grouped by concern)
builder.Services.AddWorkloadServices();
builder.Services.AddResilienceServices();
builder.Services.AddCachingServices();
builder.Services.AddRateLimitingServices(builder.Configuration);
builder.Services.AddHealthCheckServices();

// Graceful shutdown timeout
builder.Services.Configure<HostOptions>(opts =>
{
    opts.ShutdownTimeout = TimeSpan.FromSeconds(
        builder.Configuration.GetValue("ShutdownTimeoutSeconds", 10)
    );
});

var app = builder.Build();

// Middleware pipeline + lifetime events
app.ConfigurePipeline();
app.ConfigureLifetimeEvents();

app.Run();

// Make the implicit Program class accessible to WebApplicationFactory
public partial class Program { }
