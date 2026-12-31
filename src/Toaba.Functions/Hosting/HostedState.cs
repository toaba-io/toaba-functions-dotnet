using System.ComponentModel;

namespace Toaba.Functions.Hosting;

/// <summary>For the server that runs functions. Not for functions or their tests; may change in any release.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class HostedState
{
    /// <summary>The player's collectibles and counters as the call started at <paramref name="startTime"/>.</summary>
    public static PlayerState Create(DateTimeOffset startTime, (long Item, long Quantity)[] items,
        (PlayerCounter Counter, long Value, DateTimeOffset? UpdateTime)[] counters) =>
        new(startTime, 0, items, [.. counters.Select(counter => (counter.Counter, counter.Value, counter.UpdateTime, (DateTimeOffset?)null))], []);

    /// <summary>
    /// The player's collectibles and counters as the call started at <paramref name="startTime"/>, in an app whose local time
    /// is UTC plus <paramref name="utcOffsetMinutes"/>, from -720 to 840; a counter reads 0 from its expire time on.
    /// </summary>
    public static PlayerState Create(DateTimeOffset startTime, int utcOffsetMinutes, (long Item, long Quantity)[] items,
        (PlayerCounter Counter, long Value, DateTimeOffset? UpdateTime, DateTimeOffset? ExpireTime)[] counters) =>
        new(startTime, utcOffsetMinutes, items, counters, []);

    /// <summary>The same with the player's records, each data a JSON object of parameter ID to value; a one-per-player record's key is empty.</summary>
    public static PlayerState Create(DateTimeOffset startTime, int utcOffsetMinutes, (long Item, long Quantity)[] items,
        (PlayerCounter Counter, long Value, DateTimeOffset? UpdateTime, DateTimeOffset? ExpireTime)[] counters,
        (long Template, string Key, ReadOnlyMemory<byte> Data, DateTimeOffset CreateTime, DateTimeOffset UpdateTime)[] records) =>
        new(startTime, utcOffsetMinutes, items, counters, records);

    /// <summary>How much of each collectible the call added or took, when not 0.</summary>
    public static IEnumerable<(long Item, long Delta)> ItemChanges(PlayerState state) => state.CollectibleChanges;

    /// <summary>The counters the call set, with their values.</summary>
    public static IEnumerable<(PlayerCounter Counter, long Value)> CounterChanges(PlayerState state) => state.CounterChanges;

    /// <summary>The records the call added, changed or removed, as the JSON to store or null to delete; throws 409 <c>record_limit_exceeded</c>.</summary>
    public static IReadOnlyList<(long Template, string Key, byte[]? Data)> RecordChanges(PlayerState state) => state.RecordChanges;
}
