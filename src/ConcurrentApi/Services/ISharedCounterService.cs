using ConcurrentApi.Models;

namespace ConcurrentApi.Services;

public interface ISharedCounterService
{
    long Increment(string name);
    CounterResponse Get(string name);
    IReadOnlyDictionary<string, long> GetAll();
}
