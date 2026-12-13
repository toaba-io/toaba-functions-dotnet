using System.ComponentModel;

namespace Toaba.Functions.Hosting;

/// <summary>For the server that runs functions. Not for functions or their tests; may change in any release.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class HostedState
{
    /// <summary>The player's items and counters as the call started at <paramref name="startTime"/>.</summary>
    public static PlayerState Create(DateTimeOffset startTime, (long Item, long Quantity)[] items,
        (PlayerCounter Counter, long Value, DateTimeOffset? UpdateTime)[] counters) => new(startTime, items, counters);

    /// <summary>How much of each item the call added or took, when not 0.</summary>
    public static IEnumerable<(long Item, long Delta)> ItemChanges(PlayerState state) => state.ItemChanges;

    /// <summary>The counters the call set, with their values.</summary>
    public static IEnumerable<(PlayerCounter Counter, long Value)> CounterChanges(PlayerState state) => state.CounterChanges;
}
