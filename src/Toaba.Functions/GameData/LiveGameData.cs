namespace Toaba;

/// <summary>The instances of one deploy that live campaigns change for a call.</summary>
public sealed class LiveGameData
{
    readonly Dictionary<GameDataTable, Dictionary<long, object>> changed;

    internal LiveGameData(string version, Dictionary<GameDataTable, Dictionary<long, object>> changed)
    {
        Version = version;
        this.changed = changed;
    }

    /// <summary>Names the campaigns live for the player.</summary>
    internal string Version { get; }

    /// <summary>The table's changed instances by number, or null for none.</summary>
    internal Dictionary<long, object>? Of(GameDataTable table) => changed.GetValueOrDefault(table);
}
