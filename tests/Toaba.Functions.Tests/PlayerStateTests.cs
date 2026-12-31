using GameDefinitions;
using Toaba.Functions.Hosting;

namespace Toaba.Functions.Tests;

public class PlayerStateTests
{
    static readonly Collectible Gold = new(41);
    static readonly Collectible Gems = new(42);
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
        Assert.Equal("Needed 3 of collectible 41; the player has 2.", error.Message);
        Assert.Equal(2, state.Quantity(Gold));
    }

    [Fact]
    public void Gives_and_takes_collectibles_all_at_once()
    {
        var state = HostedState.Create(Start, [(41, 10)], []);

        state.Add(new Collectibles((Gold, 5), (Gems, 7)));
        state.Remove(new Collectibles((Gold, 14), (Gems, 7)));
        state.Add(new Collectibles());

        Assert.Equal((1, 0), (state.Quantity(Gold), state.Quantity(Gems)));
        Assert.Equal([(41L, -9L)], HostedState.ItemChanges(state));
    }

    [Fact]
    public void Takes_none_of_the_collectibles_when_the_player_has_less_of_one()
    {
        var state = HostedState.Create(Start, [(41, 10), (42, 1)], []);

        var error = Assert.Throws<FunctionException>(() => state.Remove(new Collectibles((Gold, 10), (Gems, 2))));

        Assert.Equal(("insufficient_quantity", 409), (error.Code, error.Status));
        Assert.Equal("Needed 2 of collectible 42; the player has 1.", error.Message);
        Assert.Equal((10, 1), (state.Quantity(Gold), state.Quantity(Gems)));
        Assert.Empty(HostedState.ItemChanges(state));
    }

    [Fact]
    public async Task Gives_and_takes_collectibles_the_deploy_lacks()
    {
        using var folder = DeployFolder.Of("c1", (4, Deploys.Settings));
        using var run = TestGameData.Use(await folder.LoadAsync());
        var reward = GameData.Get<Settings>().Reward;
        var state = HostedState.Create(Start, [(20, 1)], []);

        state.Add(reward);
        state.Add(reward);
        state.Remove(reward);

        Assert.Equal([(21L, 3L), (20L, 100L)], HostedState.ItemChanges(state));
        Assert.Equal([21L, 20L], reward.Select(held => held.Number));
        Assert.Equal(ErrorCodes.NotFound, Assert.Throws<ToabaException>(() => reward[0].Collectible).Code);
    }

    [Fact]
    public async Task Bought_reads_the_offers_own_counter()
    {
        using var folder = Deploys.Deploy();
        using var run = TestGameData.Use(await folder.LoadAsync());
        IOffer gems = GameData.Find<GemPack>("gems");
        var state = HostedState.Create(Start, [], [(new PlayerCounter(19, 50), 4, Earlier), (new PlayerCounter(20, 50), 1, Earlier)]);

        Assert.Equal(4, state.Bought(gems));
        Assert.Equal(0, state.Bought(GameData.Find<GemPack>("gift")));
        Assert.Empty(HostedState.CounterChanges(state));
    }

    [Fact]
    public void Bought_needs_an_offer_generated_code_registered()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new PlayerState().Bought(new Unregistered()));

        Assert.Equal("Unregistered isn't registered. Generate the game data code again.", error.Message);
    }

    sealed class Unregistered : IOffer
    {
        public long Number => 1;
        public OfferPrice Price => throw new NotSupportedException();
        public Collectibles Gives => default;
        public OfferLimit? Limit => null;
    }

    [Fact]
    public void Refuses_quantities_below_1_and_counters_below_0()
    {
        var state = new PlayerState();

        Assert.Throws<ArgumentOutOfRangeException>("quantity", () => state.Add(Gold, 0));
        Assert.Throws<ArgumentOutOfRangeException>("quantity", () => state.Remove(Gold, -1));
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
