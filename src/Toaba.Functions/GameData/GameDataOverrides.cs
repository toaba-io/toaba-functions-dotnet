using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Toaba;

// Where an instance's JSON is: a part's file, and its bytes there.
internal readonly record struct GameDataPlace(GameDataPartFile Part, Range Bytes);

// Reads a deploy's instances again with some parameters' values replaced, each once per set of values.
internal sealed class GameDataOverrides(
    string folder, GameDataDeploy deploy, IReadOnlyDictionary<GameDataTable, Dictionary<long, GameDataPlace>> places)
{
    readonly ConcurrentDictionary<string, Lazy<Task<object>>> instances = new(StringComparer.Ordinal);

    /// <summary>Values of instances the deploy or the generated code doesn't have are skipped.</summary>
    /// <exception cref="ToabaException"><c>game_data_not_loaded</c> when a file of the deploy isn't in the folder.</exception>
    public async Task<LiveGameData> ApplyAsync(
        string version, IEnumerable<(long Instance, string Parameter, JsonElement Value)> overrides, CancellationToken cancellation)
    {
        var changed = new Dictionary<GameDataTable, Dictionary<long, object>>();
        foreach (var instance in overrides.GroupBy(value => value.Instance))
        {
            if (deploy.TableWith(instance.Key) is not { } table)
                continue;
            var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var (_, parameter, value) in instance)
                values[parameter] = value.GetRawText();
            if (!changed.TryGetValue(table, out var inTable))
                changed[table] = inTable = [];
            inTable[instance.Key] = await InstanceAsync(table, instance.Key, values).WaitAsync(cancellation);
        }
        return new LiveGameData(version, changed);
    }

    async Task<object> InstanceAsync(GameDataTable table, long number, SortedDictionary<string, string> values)
    {
        var key = $"{number}:{string.Join(',', values.Select(value => $"{value.Key}={value.Value}"))}";
        var read = instances.GetOrAdd(key, _ => new(() => ReadAsync(table, number, values)));
        try
        {
            return await read.Value;
        }
        catch
        {
            instances.TryRemove(KeyValuePair.Create(key, read));
            throw;
        }
    }

    async Task<object> ReadAsync(GameDataTable table, long number, SortedDictionary<string, string> values)
    {
        var (part, range) = places[table][number];
        var instance = await GameDataReader.ReadFileAsync(folder, part.Sha256!, range, CancellationToken.None);
        return table.Read(new GameDataReader.PartReader(table.Type.Template, part, deploy, new()).ReadOne(With(instance, values)));
    }

    static byte[] With(byte[] instance, SortedDictionary<string, string> values)
    {
        var changed = JsonNode.Parse(instance)!;
        foreach (var (parameter, value) in values)
            changed[parameter] = JsonNode.Parse(value);
        return JsonSerializer.SerializeToUtf8Bytes(changed);
    }
}
