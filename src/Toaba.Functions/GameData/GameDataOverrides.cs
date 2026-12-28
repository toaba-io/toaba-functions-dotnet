using System.Text.Json;
using System.Text.Json.Nodes;
using Toaba.Functions.Hosting;

namespace Toaba;

// Where an instance's JSON is: a part's file, and its bytes there.
internal readonly record struct GameDataPlace(GameDataPartFile Part, Range Bytes);

// Reads what campaigns change in a deploy: its instances with some parameters' values replaced, and those that are
// only in campaigns, each once per set of values.
internal sealed class GameDataOverrides(
    string folder, GameDataDeploy deploy, IReadOnlyDictionary<GameDataTable, Dictionary<long, GameDataPlace>> places,
    SealedInstances sealedInstances)
{
    static readonly SortedDictionary<string, string> Unchanged = [];

    readonly ReadOnce<object> changed = new();
    readonly ReadOnce<OpenedInstance?> opened = new();

    /// <summary>Instances the deploy or the generated code doesn't have are skipped.</summary>
    /// <param name="live">The instances campaigns made live, in number order.</param>
    /// <param name="claimable">Those that ended and players can still claim from, in number order.</param>
    /// <exception cref="ToabaException"><c>game_data_not_loaded</c> when a file of the deploy isn't in the folder.</exception>
    public async Task<LiveGameData> ApplyAsync(
        string version, IEnumerable<GivenInstance> live, IEnumerable<GivenInstance> claimable,
        IEnumerable<(long Instance, string Parameter, JsonElement Value)> overrides, CancellationToken cancellation)
    {
        var values = new Dictionary<long, SortedDictionary<string, string>>();
        foreach (var (instance, parameter, value) in overrides)
        {
            if (!values.TryGetValue(instance, out var ofInstance))
                values[instance] = ofInstance = new(StringComparer.Ordinal);
            ofInstance[parameter] = value.GetRawText();
        }
        var tables = new Dictionary<GameDataTable, LiveTable>();
        foreach (var (number, ofInstance) in values)
            if (deploy.TableWith(number) is { } table)
                In(table).Instances[number] = await ChangedAsync(table, number, ofInstance).WaitAsync(cancellation);
        await OpenAsync(live, table => table.Live);
        await OpenAsync(claimable, table => table.Claimable);
        return new LiveGameData(version, tables);

        LiveTable In(GameDataTable table) => tables.TryGetValue(table, out var found) ? found : tables[table] = new();

        async Task OpenAsync(IEnumerable<GivenInstance> instances, Func<LiveTable, List<(OpenedInstance, DateTimeOffset?)>> list)
        {
            foreach (var given in instances)
                if (await OpenedAsync(given, values.GetValueOrDefault(given.Instance, Unchanged)).WaitAsync(cancellation) is { } instance)
                {
                    In(instance.Table).Instances[given.Instance] = instance.Document;
                    list(In(instance.Table)).Add((instance, given.EndTime));
                }
        }
    }

    Task<object> ChangedAsync(GameDataTable table, long number, SortedDictionary<string, string> values) =>
        changed.Get(Name(number, values), async () =>
        {
            var (part, range) = places[table][number];
            var instance = JsonNode.Parse(await GameDataReader.ReadFileAsync(folder, part.Sha256!, range, CancellationToken.None))!;
            return table.Read(Row(table, part, instance, values));
        });

    // Null when the deploy or the generated code doesn't have it.
    Task<OpenedInstance?> OpenedAsync(GivenInstance given, SortedDictionary<string, string> values) =>
        opened.Get(Name(given.Instance, values), async () =>
        {
            if (await sealedInstances.OpenAsync(given.Instance, given.Key) is not var (part, template, instance)
                || deploy.Table(template) is not { } table)
                return null;
            var row = Row(table, part, instance, values);
            return new(table, (GameDataDocument)table.Read(row), table.Key(row));
        });

    GameDataRow Row(GameDataTable table, GameDataPartFile part, JsonNode instance, SortedDictionary<string, string> values)
    {
        foreach (var (parameter, value) in values)
            instance[parameter] = JsonNode.Parse(value);
        return new GameDataReader.PartReader(table.Type.Template, part, deploy, new()).ReadOne(JsonSerializer.SerializeToUtf8Bytes(instance));
    }

    static string Name(long number, SortedDictionary<string, string> values) =>
        $"{number}:{string.Join(',', values.Select(value => $"{value.Key}={value.Value}"))}";
}
