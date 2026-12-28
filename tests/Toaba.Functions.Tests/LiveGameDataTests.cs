using System.Text.Json;
using GameDefinitions;
using Toaba.Functions.Hosting;

namespace Toaba.Functions.Tests;

public class LiveGameDataTests
{
    const string Attack = "q2w3e4r5";
    const string Stats = "z9x8c7v6";

    [Fact]
    public async Task Every_read_returns_the_changed_instance()
    {
        using var folder = Deploys.Deploy();
        var snapshot = await folder.LoadAsync();
        var live = await Apply(snapshot, (2, Attack, "99"), (10, "n1a2m3e4", "\"Event\""));

        using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
        {
            var mage = GameData.Get<Hero>(2);
            Assert.Equal((2L, "mage", 99, 50), (mage.Number, mage.Key, mage.Attack, mage.Stats.Hp));
            Assert.Same(mage, GameData.Find<Hero>("mage"));
            Assert.True(GameData.TryGet<Hero>(2, out var got) && ReferenceEquals(mage, got));
            Assert.True(GameData.TryFind<Hero>("mage", out var found) && ReferenceEquals(mage, found));
            Assert.Same(mage, GameData.All<Hero>()[1]);
            Assert.Equal([12, 99, 10], GameData.All<Hero>().Select(hero => hero.Attack));
            Assert.Same(mage, GameData.Get<Hero>(1).Rival.Value);
            Assert.Equal([99, 10], GameData.Get<Hero>(1).Friends.Select(friend => friend.Value.Attack));
            Assert.Equal(("Event", 1), (GameData.Get<Settings>().GameName, GameData.Get<Settings>().Boosts.Single().Hp));
        }
        Assert.Equal((10, "Heroes"), Reads.In(snapshot, () => (GameData.Get<Hero>(2).Attack, GameData.Get<Settings>().GameName)));
    }

    [Fact]
    public async Task A_changed_instances_references_are_changed_too()
    {
        using var folder = Deploys.Deploy();
        var snapshot = await folder.LoadAsync();
        var live = await Apply(snapshot, (1, Attack, "1"), (2, Attack, "99"));

        using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
            Assert.Equal((1, 99), (GameData.Get<Hero>(1).Attack, GameData.Get<Hero>(1).Rival.Value.Attack));
    }

    [Fact]
    public async Task Values_of_one_instance_add_up_and_components_are_replaced_whole()
    {
        using var folder = Deploys.Deploy();
        var snapshot = await folder.LoadAsync();
        var live = await Apply(snapshot, (1, Attack, "20"), (1, Stats, """{"b5n4m3q2": 7}"""), (1, "a1s2d3f4", "[3]"));

        using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
        {
            var knight = GameData.Get<Hero>(1);
            Assert.Equal(("Sir", 20, 7, 3L), (knight.Title, knight.Attack, knight.Stats.Hp, knight.Friends.Single().Number));
        }
    }

    [Fact]
    public async Task Calls_at_once_each_read_their_own_values()
    {
        using var folder = Deploys.Deploy();
        var snapshot = await folder.LoadAsync();

        await Task.WhenAll(Enumerable.Range(0, 100).Select(call => Task.Run(async () =>
        {
            var attack = call % 4;
            var live = await Apply(snapshot, (2, Attack, $"{attack}"));
            using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
            {
                await Task.Yield();
                Assert.Equal(attack, GameData.Get<Hero>(1).Rival.Value.Attack);
            }
        })));
    }

    [Fact]
    public async Task An_instance_is_read_once_for_the_same_values()
    {
        using var folder = Deploys.Deploy();
        var snapshot = await folder.LoadAsync();
        var first = await Apply(snapshot, (2, Attack, "99"));
        Directory.Delete(Path.Combine(folder.Path, "files"), true);
        var second = await Apply(snapshot, (2, Attack, "99"));

        Assert.Same(Mage(first), Mage(second));
        var error = await Assert.ThrowsAsync<ToabaException>(() => Apply(snapshot, (2, Attack, "98")));
        Assert.Equal(ErrorCodes.GameDataNotLoaded, error.Code);

        Hero Mage(LiveGameData live)
        {
            using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
                return GameData.Get<Hero>(2);
        }
    }

    [Fact]
    public async Task Values_the_deploy_or_the_code_lacks_are_skipped()
    {
        using var folder = Deploys.Deploy();
        var warnings = new List<string>();
        var snapshot = await folder.LoadAsync(warnings);
        var live = await Apply(snapshot, (999, Attack, "1"), (2, "zzzzzzzz", "1"));

        using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
        {
            Assert.Equal(("mage", 10), (GameData.Get<Hero>(2).Key, GameData.Get<Hero>(2).Attack));
            Assert.False(GameData.TryGet<Hero>(999, out _));
        }
        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("v1", false)]
    [InlineData("v0", true)]
    public async Task A_game_with_other_live_values_has_other_game_data(string? version, bool refused)
    {
        using var folder = Deploys.Deploy();
        var snapshot = await folder.LoadAsync();
        var live = await Apply(snapshot);
        var context = new FunctionContext
        {
            AppId = "app_test", OrgId = "org_test", PlayerId = "player_1", Function = "buy", RequestId = "request_1",
            GameDataSha256 = folder.ManifestSha256, LiveOpsVersion = version,
        };

        using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
        {
            var error = Record.Exception(context.RequireSameGameData);
            Assert.Equal(refused ? "game_data_changed" : null, (error as FunctionException)?.Code);
        }
        using (HostedGameData.Use(snapshot, folder.ManifestSha256))
            context.RequireSameGameData();
    }

    static Task<LiveGameData> Apply(GameDataSnapshot snapshot, params (long Instance, string Parameter, string Json)[] values) =>
        HostedGameData.ApplyAsync(
            snapshot, "v1", [], [], values.Select(value => (value.Instance, value.Parameter, JsonElement.Parse(value.Json))),
            TestContext.Current.CancellationToken);
}
