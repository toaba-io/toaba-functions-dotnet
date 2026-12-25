using System.Collections.Concurrent;
using System.Text.Json;

namespace Toaba;

// A part of a table's template, and the lowest and highest numbers of its instances.
internal sealed record GameDataPartRange(GameDataPartFile File, long First, long Last);

// Reads a deploy's instances again with some parameters' values replaced, each once per set of values.
internal sealed class GameDataOverrides(
    string folder, GameDataDeploy deploy, IReadOnlyDictionary<GameDataTable, GameDataPartRange[]> parts)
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
        foreach (var part in parts[table].Where(part => part.First <= number && number <= part.Last))
        {
            using var file = JsonDocument.Parse(await GameDataReader.ReadFileAsync(folder, part.File.Sha256!, CancellationToken.None));
            foreach (var instance in file.RootElement.GetProperty("instances").EnumerateArray())
                if (instance.GetProperty("id").GetInt64() == number)
                    return table.Read(new GameDataReader.PartReader(table.Type.Template, part.File, deploy, new()).ReadOne(With(instance, values)));
        }
        throw new InvalidOperationException($"No part of template {table.Type.Label} has instance {number}.");
    }

    static ReadOnlySpan<byte> With(JsonElement instance, SortedDictionary<string, string> values)
    {
        using var json = new MemoryStream();
        using (var writer = new Utf8JsonWriter(json))
        {
            writer.WriteStartObject();
            foreach (var property in instance.EnumerateObject().Where(property => !values.ContainsKey(property.Name)))
                property.WriteTo(writer);
            foreach (var (parameter, value) in values)
            {
                writer.WritePropertyName(parameter);
                writer.WriteRawValue(value);
            }
            writer.WriteEndObject();
        }
        return json.ToArray();
    }
}
