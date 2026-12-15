using GameDefinitions;

namespace Toaba.Functions.Tests;

public class GameDataTests
{
    [Fact]
    public void Reads_outside_a_run_throw()
    {
        Assert.All(
            [
                () => GameData.Get<Hero>(1),
                () => GameData.Find<Hero>("knight"),
                () => GameData.All<Hero>(),
                () => GameData.Get<Settings>(),
                () => GameData.TryGet<Hero>(1, out _),
                () => GameData.TryFind<Hero>("knight", out _),
            ],
            (Func<object> read) =>
            {
                var error = Assert.Throws<ToabaException>(read);
                Assert.Equal(ErrorCodes.GameDataNotLoaded, error.Code);
                Assert.Contains("while a function runs", error.Message);
            });
    }

    [Fact]
    public void A_run_without_game_data_throws_on_use_and_finds_nothing()
    {
        using (GameData.Use(null))
        {
            var error = Assert.Throws<ToabaException>(() => GameData.Get<Hero>(1));
            Assert.Equal((ErrorCodes.GameDataNotLoaded, "The app has no published game data."), (error.Code, error.Message));
            Assert.False(GameData.TryGet<Hero>(1, out _));
            Assert.False(GameData.TryFind<Hero>("knight", out _));
        }
    }

    [Fact]
    public async Task Each_run_reads_its_own_snapshot_across_awaits()
    {
        using var first = Deploys.Deploy();
        using var second = Deploys.Second();
        var (one, two) = (await first.LoadAsync(), await second.LoadAsync());
        var release = new TaskCompletionSource();

        async Task<string> Read()
        {
            await release.Task;
            return GameData.Get<Hero>(2).Key;
        }

        var reads = new[] { Reads.In(one, Read), Reads.In(two, Read) };
        release.SetResult();

        Assert.Equal(["mage", "wizard"], await Task.WhenAll(reads));
        Assert.Throws<ToabaException>(() => GameData.Get<Hero>(2));
    }

    [Fact]
    public async Task A_run_inside_another_gives_it_back_when_disposed()
    {
        using var first = Deploys.Deploy();
        using var second = Deploys.Second();
        var (one, two) = (await first.LoadAsync(), await second.LoadAsync());

        using (TestGameData.Use(one))
        {
            using (TestGameData.Use(two))
                Assert.Equal("wizard", GameData.Get<Hero>(2).Key);
            Assert.Equal("mage", GameData.Get<Hero>(2).Key);
        }
    }

    [Fact]
    public async Task RequireSameGameData_refuses_a_call_from_a_game_with_other_game_data()
    {
        using var folder = Deploys.Deploy();
        using var run = TestGameData.Use(await folder.LoadAsync());

        foreach (var game in new[] { folder.ManifestSha256, folder.ManifestSha256.ToUpperInvariant(), null, "" })
            Context(game).RequireSameGameData();
        var error = Assert.Throws<FunctionException>(() => Context(new string('a', 64)).RequireSameGameData());
        Assert.Equal(("game_data_changed", 409), (error.Code, error.Status));
    }

    static FunctionContext Context(string? gameDataSha256) => new()
    {
        AppId = "app",
        OrgId = "org",
        PlayerId = "player",
        Function = "buy",
        RequestId = "request",
        GameDataSha256 = gameDataSha256,
    };
}
