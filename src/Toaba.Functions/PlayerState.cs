namespace Toaba.Functions;

/// <summary>The player's items and counters as the call started. What the function changes is kept when it returns.</summary>
public sealed class PlayerState
{
    readonly Dictionary<long, long> quantities;
    readonly Dictionary<long, long> deltas = [];
    readonly (PlayerCounter Counter, long Value, DateTimeOffset? UpdateTime, DateTimeOffset? ExpireTime)[] stored;
    readonly Dictionary<PlayerCounter, int> positions;
    readonly Dictionary<PlayerCounter, Counter> counters = [];
    readonly TimeSpan utcOffset;

    /// <summary>For tests: a player who owns nothing, at the current time. Fill it with <see cref="Add"/>.</summary>
    public PlayerState() : this(DateTimeOffset.UtcNow, 0, [], []) { }

    /// <summary>
    /// For tests: a player who owns nothing, in a call that starts at <paramref name="startTime"/> in an app whose
    /// local time, which counters reset by, is UTC plus <paramref name="utcOffsetMinutes"/>, from -720 to 840.
    /// </summary>
    public PlayerState(DateTimeOffset startTime, int utcOffsetMinutes = 0) : this(startTime, utcOffsetMinutes, [], []) { }

    internal PlayerState(DateTimeOffset startTime, int utcOffsetMinutes, (long Item, long Quantity)[] items,
        (PlayerCounter Counter, long Value, DateTimeOffset? UpdateTime, DateTimeOffset? ExpireTime)[] counters)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(utcOffsetMinutes, -720);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(utcOffsetMinutes, 840);
        StartTime = startTime;
        utcOffset = TimeSpan.FromMinutes(utcOffsetMinutes);
        quantities = items.ToDictionary(item => item.Item, item => item.Quantity);
        stored = counters;
        positions = new(counters.Length);
        for (var i = 0; i < counters.Length; i++)
            positions[counters[i].Counter] = i;
    }

    /// <summary>When the call started, the update time of the counters it sets. Use it as the current time, so a second run of the same call decides the same.</summary>
    public DateTimeOffset StartTime { get; }

    /// <summary>How many of the item the player has, 0 when none.</summary>
    public long Quantity(IOwnable item) => quantities.GetValueOrDefault(item.Number);

    /// <summary>Gives the player a quantity of the item, at least 1.</summary>
    public void Add(IOwnable item, long quantity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        Change(item.Number, quantity);
    }

    /// <summary>Takes a quantity of the item, at least 1; the call fails with 409 <c>insufficient_quantity</c> when the player has less.</summary>
    public void Remove(IOwnable item, long quantity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        var owned = Quantity(item);
        if (owned < quantity)
            throw new FunctionException("insufficient_quantity", $"Needed {quantity} of item {item.Number}; the player has {owned}.", 409);
        Change(item.Number, -quantity);
    }

    /// <summary>The player's counter, 0 and without an update time when never set.</summary>
    public Counter Counter(PlayerCounter counter)
    {
        if (counters.TryGetValue(counter, out var found))
            return found;
        var (_, value, updateTime, expireTime) = positions.TryGetValue(counter, out var at) ? stored[at] : default;
        return counters[counter] = new Counter(counter, value, updateTime, expireTime, StartTime, utcOffset);
    }

    /// <summary>For tests: the same player in a later call that starts at <paramref name="startTime"/>, with what this call changed kept.</summary>
    public PlayerState At(DateTimeOffset startTime)
    {
        var kept = new List<(PlayerCounter Counter, long Value, DateTimeOffset? UpdateTime, DateTimeOffset? ExpireTime)>(stored);
        foreach (var (key, counter) in counters)
            if (counter.Changed)
            {
                var entry = (key, counter.Value, counter.UpdateTime, counter.ExpireTime);
                if (positions.TryGetValue(key, out var at))
                    kept[at] = entry;
                else
                    kept.Add(entry);
            }
        return new(startTime, (int)utcOffset.TotalMinutes, [.. quantities.Select(item => (item.Key, item.Value))], [.. kept]);
    }

    internal IEnumerable<(long Item, long Delta)> ItemChanges =>
        deltas.Where(delta => delta.Value != 0).Select(delta => (delta.Key, delta.Value));

    internal IEnumerable<(PlayerCounter Counter, long Value)> CounterChanges =>
        counters.Where(counter => counter.Value.Changed).Select(counter => (counter.Key, counter.Value.Value));

    void Change(long item, long delta)
    {
        quantities[item] = checked(quantities.GetValueOrDefault(item) + delta);
        deltas[item] = checked(deltas.GetValueOrDefault(item) + delta);
    }
}
