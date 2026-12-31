using System.Diagnostics.CodeAnalysis;
using StoredRecord = (long Template, string Key, System.ReadOnlyMemory<byte> Data, System.DateTimeOffset CreateTime, System.DateTimeOffset UpdateTime);

namespace Toaba.Functions;

/// <summary>The player's collectibles, counters and records as the call started. What the function changes is kept when it returns.</summary>
public sealed class PlayerState
{
    readonly Dictionary<long, long> quantities;
    readonly Dictionary<long, long> deltas = [];
    readonly (PlayerCounter Counter, long Value, DateTimeOffset? UpdateTime, DateTimeOffset? ExpireTime)[] stored;
    readonly Dictionary<PlayerCounter, int> positions;
    readonly Dictionary<PlayerCounter, Counter> counters = [];
    readonly StoredRecord[] storedRecords;
    readonly TimeSpan utcOffset;
    PlayerRecords? records;

    /// <summary>For tests: a player who owns nothing, at the current time. Fill it with <see cref="Add(ICollectible, long)"/>.</summary>
    public PlayerState() : this(DateTimeOffset.UtcNow, 0, [], [], []) { }

    /// <summary>
    /// For tests: a player who owns nothing, in a call that starts at <paramref name="startTime"/> in an app whose
    /// local time, which counters reset by, is UTC plus <paramref name="utcOffsetMinutes"/>, from -720 to 840.
    /// </summary>
    public PlayerState(DateTimeOffset startTime, int utcOffsetMinutes = 0) : this(startTime, utcOffsetMinutes, [], [], []) { }

    internal PlayerState(DateTimeOffset startTime, int utcOffsetMinutes, (long Collectible, long Quantity)[] collectibles,
        (PlayerCounter Counter, long Value, DateTimeOffset? UpdateTime, DateTimeOffset? ExpireTime)[] counters, StoredRecord[] records)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(utcOffsetMinutes, -720);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(utcOffsetMinutes, 840);
        StartTime = startTime;
        utcOffset = TimeSpan.FromMinutes(utcOffsetMinutes);
        quantities = collectibles.ToDictionary(owned => owned.Collectible, owned => owned.Quantity);
        stored = counters;
        positions = new(counters.Length);
        for (var i = 0; i < counters.Length; i++)
            positions[counters[i].Counter] = i;
        storedRecords = records;
    }

    /// <summary>When the call started, the update time of the counters it sets. Use it as the current time, so a second run of the same call decides the same.</summary>
    public DateTimeOffset StartTime { get; }

    /// <summary>How many of the collectible the player has, 0 when none.</summary>
    public long Quantity(ICollectible collectible) => quantities.GetValueOrDefault(collectible.Number);

    /// <summary>Gives the player a quantity of the collectible, at least 1.</summary>
    public void Add(ICollectible collectible, long quantity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        Change(collectible.Number, quantity);
    }

    /// <summary>Gives the player all of the collectibles.</summary>
    public void Add(Collectibles collectibles)
    {
        foreach (var given in collectibles)
            Change(given.Number, given.Quantity);
    }

    /// <summary>Takes a quantity of the collectible, at least 1; the call fails with 409 <c>insufficient_quantity</c> when the player has less.</summary>
    public void Remove(ICollectible collectible, long quantity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        Remove(new Collectibles((collectible, quantity)));
    }

    /// <summary>Takes all of the collectibles, or none when the player has less of one: the call fails with 409 <c>insufficient_quantity</c>.</summary>
    public void Remove(Collectibles collectibles)
    {
        foreach (var taken in collectibles)
        {
            var owned = quantities.GetValueOrDefault(taken.Number);
            if (owned < taken.Quantity)
                throw new FunctionException("insufficient_quantity", $"Needed {taken.Quantity} of collectible {taken.Number}; the player has {owned}.", 409);
        }
        foreach (var taken in collectibles)
            Change(taken.Number, -taken.Quantity);
    }

    /// <summary>How many of the offer the player has ever bought.</summary>
    public long Bought(IOffer offer) => Counter(GameDataSchema.Bought(offer)).Value;

    /// <summary>The player's counter, 0 and without an update time when never set.</summary>
    public Counter Counter(PlayerCounter counter)
    {
        if (counters.TryGetValue(counter, out var found))
            return found;
        var (_, value, updateTime, expireTime) = positions.TryGetValue(counter, out var at) ? stored[at] : default;
        return counters[counter] = new Counter(counter, value, updateTime, expireTime, StartTime, utcOffset);
    }

    /// <summary>Gives the player a record under a new key, which <see cref="PlayerRecord.Key"/> then holds; returns the record.</summary>
    public T Add<T>(T record) where T : PlayerRecord => Records.Add(record, null);

    /// <summary>Gives the player a record under <paramref name="key"/>: 1 to 64 letters, digits, _ or -, not one the player has.</summary>
    public T Add<T>(T record, string key) where T : PlayerRecord => Records.Add(record, key ?? throw new ArgumentNullException(nameof(key)));

    /// <summary>The player's records of a template, in the order they were added unless keys were given.</summary>
    public IReadOnlyList<T> All<T>() where T : PlayerRecord => Records.All<T>();

    /// <summary>The player's record with a key, the one generated on <see cref="Add{T}(T)"/> or given; 404 <c>not_found</c> when there is none.</summary>
    public T Find<T>(string key) where T : PlayerRecord => Records.Find<T>(key)
        ?? throw new ToabaException(ErrorCodes.NotFound, $"The player has no {typeof(T).Name} record with key {key}.", 404);

    /// <summary>The player's record with a key, if there is one.</summary>
    public bool TryFind<T>(string key, [NotNullWhen(true)] out T? record) where T : PlayerRecord => (record = Records.Find<T>(key)) is not null;

    /// <summary>Takes the record from the player; false when it was not the player's.</summary>
    public bool Remove(PlayerRecord record) => Records.Remove(record);

    /// <summary>The player's one record of a template, with each value at its default when the player has none yet.</summary>
    public T Get<T>() where T : PlayerSingleton => Records.Get<T>();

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
        return new(startTime, (int)utcOffset.TotalMinutes, [.. quantities.Select(owned => (owned.Key, owned.Value))], [.. kept],
            Records.After(StartTime));
    }

    internal IEnumerable<(long Collectible, long Delta)> CollectibleChanges =>
        deltas.Where(delta => delta.Value != 0).Select(delta => (delta.Key, delta.Value));

    internal IEnumerable<(PlayerCounter Counter, long Value)> CounterChanges =>
        counters.Where(counter => counter.Value.Changed).Select(counter => (counter.Key, counter.Value.Value));

    internal IReadOnlyList<(long Template, string Key, byte[]? Data)> RecordChanges => records?.Changes() ?? [];

    PlayerRecords Records => records ??= new(storedRecords);

    void Change(long collectible, long delta)
    {
        quantities[collectible] = checked(quantities.GetValueOrDefault(collectible) + delta);
        deltas[collectible] = checked(deltas.GetValueOrDefault(collectible) + delta);
    }
}
