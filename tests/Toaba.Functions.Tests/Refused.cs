using GameDefinitions;
using Toaba.Functions;

namespace Studio;

// Functions whose types a game can't send or receive.
public static class Refused
{
    [Function("boost")]
    public static Stats Boost(Stats stats) => stats;

    [Function("unit")]
    public static OwnedUnit Unit(string key) => new();

    [Function("loadout")]
    public static void Save(Loadout loadout)
    {
    }
}

public sealed class Loadout
{
    public List<Preferences> Saved { get; set; } = [];
}
