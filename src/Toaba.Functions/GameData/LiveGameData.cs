namespace Toaba;

/// <summary>What live campaigns change in one deploy for a call.</summary>
public sealed class LiveGameData
{
    readonly Dictionary<GameDataTable, LiveTable> tables;

    internal LiveGameData(string version, Dictionary<GameDataTable, LiveTable> tables)
    {
        Version = version;
        this.tables = tables;
    }

    /// <summary>Names the campaigns live for the player.</summary>
    internal string Version { get; }

    /// <summary>What campaigns change in the table, or null for nothing.</summary>
    internal LiveTable? Of(GameDataTable table) => tables.GetValueOrDefault(table);
}

// What live campaigns change in one template for a call.
internal sealed class LiveTable
{
    /// <summary>The instances with values campaigns change, and those only campaigns give, by number.</summary>
    public Dictionary<long, object> Instances { get; } = [];

    /// <summary>Those campaigns made live, in number order.</summary>
    public List<(OpenedInstance Instance, DateTimeOffset? EndTime)> Live { get; } = [];

    /// <summary>Those players can still claim from, in number order.</summary>
    public List<(OpenedInstance Instance, DateTimeOffset? EndTime)> Claimable { get; } = [];

    public bool IsLive(long number) => Live.Exists(live => live.Instance.Document.Number == number);

    /// <summary>The live or claimable document with a key, or null.</summary>
    public GameDataDocument? Find(string key) =>
        Live.Concat(Claimable).FirstOrDefault(live => live.Instance.Key == key).Instance?.Document;
}

// An instance that is only in campaigns, opened with its key: its table, and what its key parameter holds.
internal sealed record OpenedInstance(GameDataTable Table, GameDataDocument Document, string? Key);
