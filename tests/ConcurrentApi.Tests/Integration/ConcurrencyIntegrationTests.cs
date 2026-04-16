using System.Net;
using System.Net.Http.Json;
using ConcurrentApi.Models;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ConcurrentApi.Tests.Integration;

public class ConcurrencyIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public ConcurrencyIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task ParallelHashRequests_AllSucceed()
    {
        const int parallelRequests = 10;

        var tasks = Enumerable.Range(0, parallelRequests).Select(_ =>
            _client.PostAsJsonAsync("/api/workload/hash", new { Iterations = 1000 }));

        var responses = await Task.WhenAll(tasks);

        responses.Should().AllSatisfy(r => r.StatusCode.Should().Be(HttpStatusCode.OK));

        var results = await Task.WhenAll(
            responses.Select(r => r.Content.ReadFromJsonAsync<WorkloadResult>()));

        results.Should().AllSatisfy(r =>
        {
            r.Should().NotBeNull();
            r!.Algorithm.Should().Be("SHA256");
            r.Iterations.Should().Be(1000);
        });
    }

    [Fact]
    public async Task ParallelCounterIncrements_AreAtomic()
    {
        const int parallelRequests = 100;
        var counterName = $"integration-{Guid.NewGuid():N}";

        var tasks = Enumerable.Range(0, parallelRequests).Select(_ =>
            _client.PostAsync($"/api/workload/counter/{counterName}", null));

        var responses = await Task.WhenAll(tasks);
        responses.Should().AllSatisfy(r => r.StatusCode.Should().Be(HttpStatusCode.OK));

        var getResponse = await _client.GetFromJsonAsync<CounterResponse>(
            $"/api/workload/counter/{counterName}");

        getResponse.Should().NotBeNull();
        getResponse!.Value.Should().Be(parallelRequests);
    }

    [Fact]
    public async Task PrimeEndpoint_ReturnsCorrectResult()
    {
        var response = await _client.PostAsJsonAsync("/api/workload/primes", new { Limit = 100 });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<PrimeResult>();

        result.Should().NotBeNull();
        result!.PrimeCount.Should().Be(25);
        result.LargestPrime.Should().Be(97);
    }
}
