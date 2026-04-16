using ConcurrentApi.Services;
using FluentAssertions;

namespace ConcurrentApi.Tests.Services;

public class CpuWorkloadServiceTests
{
    private readonly CpuWorkloadService _sut = new();

    [Fact]
    public async Task ComputeHashAsync_ReturnsCorrectResult()
    {
        var result = await _sut.ComputeHashAsync(1000, CancellationToken.None);

        result.Algorithm.Should().Be("SHA256");
        result.Iterations.Should().Be(1000);
        result.ResultHash.Should().NotBeNullOrEmpty();
        result.ElapsedMs.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task ComputeHashAsync_SameInput_ProducesSameOutput()
    {
        var result1 = await _sut.ComputeHashAsync(500, CancellationToken.None);
        var result2 = await _sut.ComputeHashAsync(500, CancellationToken.None);

        result1.ResultHash.Should().Be(result2.ResultHash);
    }

    [Fact]
    public async Task ComputeHashAsync_HonoursCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => _sut.ComputeHashAsync(10_000_000, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ComputePrimesAsync_ReturnsCorrectResult()
    {
        var result = await _sut.ComputePrimesAsync(100, CancellationToken.None);

        result.Limit.Should().Be(100);
        result.PrimeCount.Should().Be(25); // There are 25 primes below 100
        result.LargestPrime.Should().Be(97);
    }

    [Fact]
    public async Task ComputePrimesAsync_HonoursCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => _sut.ComputePrimesAsync(10_000_000, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
