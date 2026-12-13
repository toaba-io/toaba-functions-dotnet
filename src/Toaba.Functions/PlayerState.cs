namespace Toaba.Functions;

/// <summary>The player's items and counters as the call started. What the function changes is kept when it returns.</summary>
public sealed class PlayerState
{
    readonly Dictionary<long, long> quantities;
    readonly Dictionary<long, long> deltas = [];
    readonly Dictionary<PlayerCounter, (long Value, DateTimeOffset? UpdateTime)> stored;
    readonly Dictionary<PlayerCounter, Counter> counters = [];

    /// <summary>For tests: a player who owns nothing, at the current time. Fill it with <see cref="Add"/>.</summary>
    public PlayerState() : this(DateTimeOffset.UtcNow, [], []) { }

    internal PlayerState(DateTimeOffset startTime, (long Item, long Quantity)[] items,
        (PlayerCounter Counter, long Value, DateTimeOffset? UpdateTime)[] counters)
    {
        StartTime = startTime;
        quantities = items.ToDictionary(item => item.Item, item => item.Quantity);
        stored = counters.ToDictionary(counter => counter.Counter, counter => (counter.Value, counter.UpdateTime));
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
    public Counter Counter(PlayerCounter counter) =>
        counters.TryGetValue(counter, out var found) ? found : counters[counter] = new Counter(stored.GetValueOrDefault(counter), StartTime);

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
