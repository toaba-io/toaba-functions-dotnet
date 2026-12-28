using System.Collections.Concurrent;

namespace Toaba;

// Keeps what was read by name, each read once however many calls want it. A failed read isn't kept.
internal sealed class ReadOnce<T>
{
    readonly ConcurrentDictionary<string, Lazy<Task<T>>> reads = new(StringComparer.Ordinal);

    public async Task<T> Get(string name, Func<Task<T>> read)
    {
        var kept = reads.GetOrAdd(name, _ => new(read));
        try
        {
            return await kept.Value;
        }
        catch
        {
            reads.TryRemove(KeyValuePair.Create(name, kept));
            throw;
        }
    }
}
