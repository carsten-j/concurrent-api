using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ConcurrentApi.Tests.Integration;

public class RateLimitingTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public RateLimitingTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task ConcurrencyLimiter_RejectsBeyondLimit()
    {
        // The concurrency limiter allows 10 simultaneous + 5 queued = 15 total.
        // Send 25 long-running requests to exceed the limit.
        const int requestCount = 25;

        var tasks = Enumerable.Range(0, requestCount).Select(_ =>
            _client.PostAsJsonAsync("/api/workload/hash", new { Iterations = 5_000_000 }));

        var responses = await Task.WhenAll(tasks);

        var statusCodes = responses.Select(r => (int)r.StatusCode).ToList();
        statusCodes.Should().Contain(200);
        statusCodes.Should().Contain(429, "some requests should be rate-limited");
    }
}
