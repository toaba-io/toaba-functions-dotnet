namespace Toaba.Functions.Tests;

public class CollectiblesTests
{
    static readonly Collectible Gold = new(41);
    static readonly Collectible Sword = new(42);

    [Fact]
    public void Lists_each_collectible_with_its_quantity()
    {
        var collectibles = new Collectibles((Gold, 100), (Sword, 1));

        var (collectible, quantity) = collectibles[1];

        Assert.Equal((Sword, 1L), (collectible, quantity));
        Assert.Equal([(Gold, 41L, 100L), (Sword, 42L, 1L)], collectibles.Select(held => (held.Collectible, held.Number, held.Quantity)));
        Assert.Equal(2, collectibles.Count);
    }

    [Fact]
    public void Adds_up_a_collectible_given_twice() =>
        Assert.Equal([(41L, 150L), (42L, 1L)],
            new Collectibles((Gold, 100), (Sword, 1), (new Collectible(41), 50)).Select(held => (held.Number, held.Quantity)));

    [Fact]
    public void Is_empty_when_nothing_is_given()
    {
        Assert.Empty(new Collectibles());
        Assert.Empty(default(Collectibles));
        foreach (var _ in default(Collectibles))
            Assert.Fail("An unset value has nothing.");
    }

    [Fact]
    public void Equals_one_with_the_same_quantities_in_any_order()
    {
        var reward = new Collectibles((Gold, 100), (Sword, 1));
        var same = new Collectibles((Sword, 1), (new Collectible(41), 100));

        Assert.True(reward == same && reward.Equals((object)same));
        Assert.Equal(reward.GetHashCode(), same.GetHashCode());
        Assert.All(
            [new Collectibles((Gold, 100)), new Collectibles((Gold, 100), (Sword, 2)), new Collectibles((Gold, 100), (new Collectible(43), 1)), default],
            (Collectibles other) => Assert.True(reward != other && other != reward));
        Assert.True(default == new Collectibles());
        Assert.Equal(default(Collectibles).GetHashCode(), new Collectibles().GetHashCode());
    }

    [Fact]
    public void A_loop_allocates_nothing()
    {
        var collectibles = new Collectibles((Gold, 100), (Sword, 1));
        var total = 0L;

        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var (_, quantity) in collectibles)
            total += quantity;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal((101, 0), (total, allocated));
    }

    [Fact]
    public void Refuses_quantities_below_1()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Collectibles((Gold, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Collectibles((Gold, 5), (Gold, -1)));
    }
}
