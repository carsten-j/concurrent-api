using System.Collections.Concurrent;
using ConcurrentApi.Models;

namespace ConcurrentApi.Services;

public class SharedCounterService : ISharedCounterService
{
    private readonly ConcurrentDictionary<string, long> _counters = new();

    public long Increment(string name)
    {
        return _counters.AddOrUpdate(name, 1, (_, current) => current + 1);
    }

    public CounterResponse Get(string name)
    {
        var value = _counters.GetValueOrDefault(name, 0);
        return new CounterResponse { Name = name, Value = value };
    }

    public IReadOnlyDictionary<string, long> GetAll()
    {
        return _counters.ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
    }
}
