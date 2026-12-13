namespace Toaba.Functions;

/// <summary>A whole number kept for the player, at least 0.</summary>
public sealed class Counter
{
    readonly DateTimeOffset startTime;

    internal Counter((long Value, DateTimeOffset? UpdateTime) stored, DateTimeOffset startTime)
    {
        (Value, UpdateTime) = stored;
        this.startTime = startTime;
    }

    /// <summary>The counter's number now.</summary>
    public long Value { get; private set; }

    /// <summary>When the counter was last set, null when never.</summary>
    public DateTimeOffset? UpdateTime { get; private set; }

    internal bool Changed { get; private set; }

    /// <summary>Sets the value, at least 0; the update time becomes the call's start time.</summary>
    public void Set(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        Value = value;
        UpdateTime = startTime;
        Changed = true;
    }

    /// <summary>Adds <paramref name="by"/>, which can be negative; the result must stay at least 0.</summary>
    public void Increment(long by = 1) => Set(Value + by);
}
