namespace Toaba.Functions;

/// <summary>A whole number kept for the player, at least 0, that can reset by a rule in the game data.</summary>
public sealed class Counter
{
    readonly PlayerCounter counter;
    readonly DateTimeOffset startTime;
    readonly TimeSpan utcOffset;

    internal Counter(PlayerCounter counter, long value, DateTimeOffset? updateTime, DateTimeOffset? expireTime,
        DateTimeOffset startTime, TimeSpan utcOffset)
    {
        (Value, UpdateTime, ExpireTime) = expireTime <= startTime ? (0, updateTime, null) : (value, updateTime, expireTime);
        this.counter = counter;
        this.startTime = startTime;
        this.utcOffset = utcOffset;
    }

    /// <summary>The counter's number now: 0 once its value has lapsed at the call's start time.</summary>
    public long Value { get; private set; }

    /// <summary>When the counter was last set, null when never.</summary>
    public DateTimeOffset? UpdateTime { get; private set; }

    /// <summary>When <see cref="Value"/> lapses back to 0; null when it never does or has lapsed.</summary>
    public DateTimeOffset? ExpireTime { get; private set; }

    internal bool Changed { get; private set; }

    /// <summary>
    /// Sets the value, at least 0; the update time becomes the call's start time. Fails with 503 <c>game_data_unavailable</c>
    /// or 500 <c>counter_reset_unsupported</c>, changing nothing.
    /// </summary>
    public void Set(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        var expireTime = GameData.Reset(counter.Number)?.ExpireTime(startTime, utcOffset);
        Value = value;
        UpdateTime = startTime;
        ExpireTime = expireTime;
        Changed = true;
    }

    /// <summary>Adds <paramref name="by"/>, which can be negative; the result must stay at least 0.</summary>
    public void Increment(long by = 1) => Set(Value + by);
}
