using Toaba.Functions.Hosting;

namespace Toaba.Functions.Tests;

public class PlayerStateTests
{
    sealed record Item(long Number) : IOwnable;

    static readonly Item Gold = new(41);
    static readonly Item Gems = new(42);
    static readonly PlayerCounter Pity = new(14, 7);
    static readonly DateTimeOffset Start = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset Earlier = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Counts_what_is_added_and_removed()
    {
        var state = new PlayerState();
        state.Add(Gold, 5);
        state.Add(Gold, 2);
        state.Remove(Gold, 3);

        Assert.Equal(4, state.Quantity(Gold));
        Assert.Equal(0, state.Quantity(Gems));
    }

    [Fact]
    public void Fails_the_call_when_removing_more_than_the_player_has()
    {
        var state = new PlayerState();
        state.Add(Gold, 2);

        var error = Assert.Throws<FunctionException>(() => state.Remove(Gold, 3));

        Assert.Equal(("insufficient_quantity", 409), (error.Code, error.Status));
        Assert.Equal("Needed 3 of item 41; the player has 2.", error.Message);
        Assert.Equal(2, state.Quantity(Gold));
    }

    [Fact]
    public void Refuses_quantities_below_1_and_counters_below_0()
    {
        var state = new PlayerState();

        Assert.Throws<ArgumentOutOfRangeException>(() => state.Add(Gold, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Remove(Gold, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Counter(Pity).Set(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Counter(Pity).Increment(-1));
    }

    [Fact]
    public void Fails_on_a_quantity_that_overflows()
    {
        var state = new PlayerState();
        state.Add(Gold, long.MaxValue);

        Assert.Throws<OverflowException>(() => state.Add(Gold, 1));
    }

    [Fact]
    public void Starts_counters_at_0_and_sets_them_at_the_start_time()
    {
        var state = HostedState.Create(Start, [], []);
        var pity = state.Counter(Pity);

        Assert.Equal((0, null), (pity.Value, pity.UpdateTime));
        pity.Increment();
        pity.Increment(2);
        Assert.Same(pity, state.Counter(Pity));
        Assert.Equal((3, Start), (state.Counter(Pity).Value, state.Counter(Pity).UpdateTime));
    }

    [Fact]
    public void Reads_the_players_state_as_given()
    {
        var state = HostedState.Create(Start, [(41, 100)], [(Pity, 3, Earlier)]);

        Assert.Equal(Start, state.StartTime);
        Assert.Equal(100, state.Quantity(Gold));
        Assert.Equal((3, Earlier), (state.Counter(Pity).Value, state.Counter(Pity).UpdateTime));
    }

    [Fact]
    public void Changes_are_net_deltas_and_the_counters_set()
    {
        var state = HostedState.Create(Start, [(41, 100), (42, 5)], [(Pity, 3, Earlier), (new PlayerCounter(15, 0), 9, Earlier)]);
        state.Remove(Gold, 30);
        state.Add(Gold, 10);
        state.Add(Gems, 1);
        state.Remove(Gems, 1);
        state.Counter(Pity).Set(3);
        state.Counter(new PlayerCounter(16, 0));

        Assert.Equal([(41L, -20L)], HostedState.ItemChanges(state));
        Assert.Equal([(Pity, 3L)], HostedState.CounterChanges(state));
    }

    [Fact]
    public void A_new_state_starts_now()
    {
        var before = DateTimeOffset.UtcNow;

        Assert.InRange(new PlayerState().StartTime, before, DateTimeOffset.UtcNow);
    }
}
