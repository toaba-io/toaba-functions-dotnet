using System.Text.Json;
using GameDefinitions;
using Toaba.Functions.Hosting;

namespace Toaba.Functions.Tests;

public class LiveOpsTests
{
    const string Key = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";
    static readonly DateTimeOffset End = new(2026, 11, 5, 0, 0, 0, TimeSpan.Zero);

    // Instance 5, a hero, encrypted beforehand.
    const string GhostKey = "D65c187Lwxj31QrPhAMc4B8SCSjr93do9iMhPUiXeJw=";
    const string Ghost =
        "ndAwmWwab1mDzpPNy0Q1kgrfdkgMhG3h2XmUH7SN0zGKZXOMyE6W8EU+O9DXTkrf+RXQdZUeS1BlDfgxpHeoSX7JYVQOpT1dZrHBysmM55YV7jbrwNm1QomUVSAEpCXKe1fPCZTDPWZZSOrl0e9buQuj7vcRglDHq47unusqn3taivwswmU=";

    // Heroes 1, 3 and 7 are always there; 2, 5 and 9 are only in campaigns, and so is unit 41.
    static DeployFolder Deploy()
    {
        var folder = new DeployFolder();
        folder.Deploy("c1",
            [
                (2, [folder.Part(2, 0, Hero(1, "knight"), Hero(3, "rogue", 5), Hero(7, "monk"))]),
                (3, [folder.Part(3, 0, """{"id": 40}""")]),
            ],
            sealedParts:
            [
                folder.SealedPart((2, DeployFolder.Seal(Key, 2, Hero(2, "mage", 9))), (5, Ghost)),
                folder.SealedPart((9, DeployFolder.Seal(Key, 2, Hero(9, "witch")))),
                folder.SealedPart((41, DeployFolder.Seal(Key, 3, """{"id": 41}"""))),
                folder.SealedPart((60, DeployFolder.Seal(Key, 99, """{"id": 60}"""))),
            ]);
        return folder;
    }

    static string Hero(long number, string key, long rival = 0) =>
        $$"""{"id": {{number}}, "k3x9ab2f": "{{key}}", "w8e2r5ty": {{rival}}, "z9x8c7v6": {"b5n4m3q2": 1} }""";

    [Fact]
    public async Task A_live_instance_is_in_every_read_of_the_call()
    {
        using var folder = Deploy();
        var snapshot = await folder.LoadAsync();
        var live = await Apply(snapshot, [(2, Key, End), (5, GhostKey, null), (9, Key, End)], []);

        using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
        {
            var heroes = GameData.All<Hero>();
            Assert.Equal([1L, 2, 3, 5, 7, 9], heroes.Select(hero => hero.Number));
            Assert.Equal([1L, 2, 3, 5, 7, 9], Enumerable.Range(0, heroes.Count).Select(index => heroes[index].Number));
            var ghost = GameData.Find<Hero>("ghost");
            Assert.Equal((5L, "ghost", 7, 30, 2L), (ghost.Number, ghost.Key, ghost.Attack, ghost.Stats.Hp, ghost.Rival.Number));
            Assert.Same(ghost, GameData.Get<Hero>(5));
            Assert.Same(ghost, heroes[3]);
            Assert.Same(ghost, GameData.Get<Hero>(3).Rival.Value);
            Assert.Same(GameData.Get<Hero>(9), GameData.Get<Hero>(2).Rival.Value);
            Assert.Equal(
                [(2L, (DateTimeOffset?)End), (5L, null), (9L, End)], LiveOps.Live<Hero>().Select(hero => (hero.Item.Number, hero.EndTime)));
            Assert.Empty(LiveOps.Live<Unit>());
            Assert.Empty(LiveOps.Claimable<Hero>());
        }
    }

    [Fact]
    public async Task An_instance_that_isnt_live_cant_be_found()
    {
        using var folder = Deploy();
        var snapshot = await folder.LoadAsync();
        var live = await Apply(snapshot, [(41, Key, End)], []);

        foreach (var given in new[] { live, null })
            using (HostedGameData.Use(snapshot, folder.ManifestSha256, given))
            {
                Assert.Equal([1L, 3, 7], GameData.All<Hero>().Select(hero => hero.Number));
                Assert.False(GameData.TryFind<Hero>("ghost", out _) || GameData.TryGet<Hero>(5, out _));
                Assert.Equal(ErrorCodes.NotFound, Assert.Throws<ToabaException>(() => GameData.Get<Hero>(3).Rival.Value).Code);
                Assert.Empty(LiveOps.Live<Hero>());
            }
    }

    [Fact]
    public async Task An_instance_to_claim_is_found_but_not_listed()
    {
        using var folder = Deploy();
        var snapshot = await folder.LoadAsync();
        var live = await Apply(snapshot, [(9, Key, null)], [(5, GhostKey, End)]);

        using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
        {
            Assert.Equal([1L, 3, 7, 9], GameData.All<Hero>().Select(hero => hero.Number));
            Assert.Equal([9L], LiveOps.Live<Hero>().Select(hero => hero.Item.Number));
            Assert.Single(LiveOps.Claimable<Hero>());
            var ended = LiveOps.Live<Hero>().FirstOrDefault(hero => hero.Item.Key == "ghost")
                ?? LiveOps.Claimable<Hero>().First(hero => hero.Item.Key == "ghost");
            Assert.Equal(End, ended.EndTime);
            Assert.Same(ended.Item, GameData.Find<Hero>("ghost"));
            Assert.Same(ended.Item, GameData.Get<Hero>(5));
        }
    }

    [Fact]
    public async Task RequireLive_refuses_an_instance_only_in_campaigns_that_none_makes_live()
    {
        using var folder = Deploy();
        var snapshot = await folder.LoadAsync();
        var live = await Apply(snapshot, [(2, Key, End)], [(5, GhostKey, End)]);

        using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
        {
            LiveOps.RequireLive(GameData.Get<Hero>(1));
            LiveOps.RequireLive((IGameDataDocument)GameData.Get<Hero>(2));
            var error = Assert.Throws<ToabaException>(() => LiveOps.RequireLive(GameData.Get<Hero>(5)));
            Assert.Equal(("not_live", 409), (error.Code, error.Status));
        }
    }

    [Fact]
    public async Task A_live_instance_has_the_values_campaigns_change()
    {
        using var folder = Deploy();
        var snapshot = await folder.LoadAsync();
        var live = await Apply(snapshot, [(5, GhostKey, End)], [], (5, "q2w3e4r5", "99"), (9, "q2w3e4r5", "99"));
        var plain = await Apply(snapshot, [(5, GhostKey, End)], []);

        Assert.Equal(99, Attack(live));
        Assert.Equal(7, Attack(plain));

        int Attack(LiveGameData given)
        {
            using (HostedGameData.Use(snapshot, folder.ManifestSha256, given))
            {
                Assert.Same(GameData.Get<Hero>(5), LiveOps.Live<Hero>().Single().Item);
                return GameData.Get<Hero>(5).Attack;
            }
        }
    }

    [Fact]
    public async Task Calls_at_once_each_have_their_own_live_instances()
    {
        using var folder = Deploy();
        var snapshot = await folder.LoadAsync();

        await Task.WhenAll(Enumerable.Range(0, 100).Select(call => Task.Run(async () =>
        {
            var (number, key) = (call % 3) switch { 0 => (2L, Key), 1 => (5L, GhostKey), _ => (9L, Key) };
            var live = await Apply(snapshot, [(number, key, End)], []);
            using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
            {
                await Task.Yield();
                Assert.Equal(new[] { 1L, 3, 7, number }.Order(), GameData.All<Hero>().Select(hero => hero.Number));
                Assert.Equal([number], new[] { 2L, 5, 9 }.Where(hidden => GameData.TryGet<Hero>(hidden, out _)));
            }
        })));
    }

    [Fact]
    public async Task Instances_the_deploy_or_the_code_lacks_are_skipped()
    {
        using var folder = Deploy();
        var snapshot = await folder.LoadAsync();
        var live = await Apply(snapshot, [(1, Key, End), (60, Key, End), (999, Key, End)], []);

        using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
        {
            Assert.Equal([1L, 3, 7], GameData.All<Hero>().Select(hero => hero.Number));
            Assert.Empty(LiveOps.Live<Hero>());
        }
    }

    [Fact]
    public async Task Sealed_files_are_read_when_a_campaign_needs_them_and_again_after_a_failure()
    {
        using var folder = Deploy();
        var ghosts = Path.Combine(folder.Path, "files", folder.SealedPart((2, DeployFolder.Seal(Key, 2, Hero(2, "mage", 9))), (5, Ghost)));
        var content = await File.ReadAllBytesAsync(ghosts, TestContext.Current.CancellationToken);
        File.Delete(ghosts);
        var snapshot = await folder.LoadAsync();

        var error = await Assert.ThrowsAsync<ToabaException>(() => Apply(snapshot, [(5, GhostKey, End)], []));
        await File.WriteAllBytesAsync(ghosts, content, TestContext.Current.CancellationToken);
        var live = await Apply(snapshot, [(5, GhostKey, End)], []);

        Assert.Equal(ErrorCodes.GameDataNotLoaded, error.Code);
        using (HostedGameData.Use(snapshot, folder.ManifestSha256, live))
            Assert.Equal("ghost", GameData.Get<Hero>(5).Key);
    }

    static Task<LiveGameData> Apply(
        GameDataSnapshot snapshot, (long, string, DateTimeOffset?)[] live, (long, string, DateTimeOffset?)[] claimable,
        params (long Instance, string Parameter, string Json)[] values) =>
        HostedGameData.ApplyAsync(
            snapshot, "v1", Given(live), Given(claimable),
            values.Select(value => (value.Instance, value.Parameter, JsonElement.Parse(value.Json))), TestContext.Current.CancellationToken);

    static IEnumerable<GivenInstance> Given((long Instance, string Key, DateTimeOffset? EndTime)[] instances) =>
        instances.Select(given => new GivenInstance(given.Instance, given.Key, given.EndTime));
}
