using ConcurrentApi.Services;
using FluentAssertions;

namespace ConcurrentApi.Tests.Services;

public class SharedCounterServiceTests
{
    private readonly SharedCounterService _sut = new();

    [Fact]
    public void Increment_ReturnsIncrementedValue()
    {
        var value1 = _sut.Increment("test");
        var value2 = _sut.Increment("test");

        value1.Should().Be(1);
        value2.Should().Be(2);
    }

    [Fact]
    public void Get_ReturnsZeroForUnknownCounter()
    {
        var result = _sut.Get("nonexistent");

        result.Name.Should().Be("nonexistent");
        result.Value.Should().Be(0);
    }

    [Fact]
    public async Task ConcurrentIncrements_AreThreadSafe()
    {
        const int threadCount = 100;
        const int incrementsPerThread = 1000;
        var barrier = new Barrier(threadCount);

        var tasks = Enumerable.Range(0, threadCount).Select(_ => Task.Run(() =>
        {
            barrier.SignalAndWait();
            for (int i = 0; i < incrementsPerThread; i++)
                _sut.Increment("concurrent");
        }));

        await Task.WhenAll(tasks);

        var result = _sut.Get("concurrent");
        result.Value.Should().Be(threadCount * incrementsPerThread);
    }

    [Fact]
    public void GetAll_ReturnsAllCounters()
    {
        _sut.Increment("a");
        _sut.Increment("b");
        _sut.Increment("b");

        var all = _sut.GetAll();

        all.Should().ContainKey("a").WhoseValue.Should().Be(1);
        all.Should().ContainKey("b").WhoseValue.Should().Be(2);
    }
}
