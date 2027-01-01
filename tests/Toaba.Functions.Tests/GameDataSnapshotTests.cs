using GameDefinitions;

namespace Toaba.Functions.Tests;

public class GameDataSnapshotTests
{
    [Fact]
    public async Task Reads_a_deploy_into_the_generated_types()
    {
        using var folder = Deploys.Deploy();
        var warnings = new List<string>();
        var snapshot = await folder.LoadAsync(warnings);

        Assert.Empty(warnings);
        Assert.Equal(
            (folder.ManifestSha256, "c1", folder.DefinitionsSha256),
            (snapshot.ManifestSha256, snapshot.Change, snapshot.DefinitionsSha256));
        using (TestGameData.Use(snapshot))
        {
            Assert.Equal([1L, 2L, 3L], GameData.All<Hero>().Select(hero => hero.Number));

            var knight = GameData.Find<Hero>("knight");
            Assert.Equal(1, knight.Number);
            Assert.Equal(
                ("knight", "Sir", 12, (double?)1.5, false, Rarity.Rare, Rarity.Common, 100, (Stats?)null, TimeSpan.FromSeconds(60)),
                (knight.Key, knight.Title, knight.Attack, knight.Speed, knight.Playable, knight.Rarity, knight.Tier, knight.Stats.Hp, knight.Bonus, knight.Cooldown));
            Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), knight.Born);
            Assert.Equal(DateTimeKind.Utc, knight.Born!.Value.Kind);
            Assert.Same(GameData.Get<Hero>(2), knight.Rival.Value);
            Assert.Equal(["mage", "rogue"], knight.Friends.Select(friend => friend.Value.Key));

            var mage = GameData.Get<Hero>(2);
            Assert.Equal(
                ((string?)null, 10, (double?)null, true, (Rarity)0, TimeSpan.FromSeconds(30), 0L, 0),
                (mage.Title, mage.Attack, mage.Speed, mage.Playable, mage.Rarity, mage.Cooldown, mage.Rival.Number, mage.Friends.Count));
            Assert.Equal(5, GameData.Find<Hero>("rogue").Bonus.Hp);

            var settings = GameData.Get<Settings>();
            Assert.Equal(("Heroes", 1), (settings.GameName, settings.Boosts.Single().Hp));
            Assert.Equal([1, 2, 3], settings.Levels);
        }
    }

    [Fact]
    public async Task Collectibles_resolve_among_every_collectible_template()
    {
        using var folder = Deploys.Deploy();
        using var run = TestGameData.Use(await folder.LoadAsync());

        var reward = GameData.Get<Settings>().Reward;

        Assert.Equal(new Collectibles((GameData.Get<Shard>(21), 3), (GameData.Get<Currency>(20), 100)), reward);
        Assert.Same(GameData.Get<Shard>(21), reward[0].Collectible);
        var gold = Assert.IsType<Currency>(reward[1].Collectible);
        Assert.Equal(new PlayerCounter(11, 20), gold.BoughtToday);
        Assert.NotEqual(new PlayerCounter(11, 0), gold.BoughtToday);
    }

    [Fact]
    public async Task Collectibles_resolve_in_the_snapshot_they_were_read_from()
    {
        using var first = Deploys.Deploy();
        using var second = DeployFolder.Of("c2", (8, ["""{"id": 20, "i1c2o3n4": "silver.png"}"""]));
        var (one, two) = (await first.LoadAsync(), await second.LoadAsync());
        var gives = Reads.In(one, () => GameData.Find<GemPack>("gems").Gives);

        using (TestGameData.Use(two))
        {
            Assert.Equal("gold.png", ((Currency)gives[0].Collectible).Icon);
            Assert.Equal("silver.png", GameData.Get<Currency>(20).Icon);
        }
    }

    [Fact]
    public async Task An_offer_has_its_price_contents_and_limit()
    {
        using var folder = Deploys.Deploy();
        var warnings = new List<string>();
        using var run = TestGameData.Use(await folder.LoadAsync(warnings));

        IOffer gems = GameData.Find<GemPack>("gems"), gift = GameData.Find<GemPack>("gift");

        Assert.Equal((false, 1, OfferPeriod.Day), (gems.Price.IsFree, gems.Limit!.Count, gems.Limit.Per));
        Assert.Equal(new Collectibles((GameData.Get<Shard>(21), 2)), gems.Price.Collectibles);
        Assert.Equal(new Collectibles((GameData.Get<Currency>(20), 500)), gems.Gives);
        Assert.Equal((true, 0, null), (gift.Price.IsFree, gift.Price.Collectibles.Count, gift.Limit));
        Assert.Empty(warnings);
    }

    [Fact]
    public async Task An_offer_for_real_money_has_dollars_and_refuses_to_cost_collectibles()
    {
        using var folder = DeployFolder.Of("c1", (10, ["""{"id": 50, "price": {"type": "money", "usd_cents": 499}, "gives": []}"""]));
        using var run = TestGameData.Use(await folder.LoadAsync());

        var price = GameData.Get<GemPack>(50).Price;

        var error = Assert.Throws<ToabaException>(() => price.Collectibles);

        Assert.Equal((false, 4.99m), (price.IsFree, price.Usd));
        Assert.Equal(ErrorCodes.PriceUnsupported, error.Code);
        Assert.Contains("real money", error.Message);
    }

    [Theory]
    [InlineData("""{"id": 50, "price": {"type": "money"}, "gives": []}""")]
    [InlineData("""{"id": 50, "price": {"type": "bundle", "collectibles": [{"collectible": 20, "quantity": 1}]}, "gives": []}""")]
    [InlineData("""{"id": 50, "price": {"type": "collectibles"}, "gives": []}""")]
    [InlineData("""{"id": 50, "gives": []}""")]
    public async Task A_price_this_version_cant_read_throws(string pack)
    {
        using var folder = DeployFolder.Of("c1", (10, [pack]));
        using var run = TestGameData.Use(await folder.LoadAsync());
        var price = GameData.Get<GemPack>(50).Price;

        var error = Assert.Throws<ToabaException>(() => price.Collectibles);

        Assert.False(price.IsFree);
        Assert.Equal((ErrorCodes.PriceUnsupported, 500), (error.Code, error.Status));
        Assert.Contains("Update the package", error.Message);
    }

    [Fact]
    public async Task A_missing_count_period_or_quantity_reads_as_0_and_warns()
    {
        using var folder = DeployFolder.Of("c1", (10, ["""{"id": 50, "k1e2y3g4": "gems", "price": {"type": "free"}, "gives": [{"collectible": 20}], "limit": {}}"""]));
        var warnings = new List<string>();
        using var run = TestGameData.Use(await folder.LoadAsync(warnings));
        var gems = GameData.Find<GemPack>("gems");

        Assert.Equal((0, default(OfferPeriod)), (gems.Limit.Count, gems.Limit.Per));
        Assert.Equal((20L, 0L), (gems.Gives[0].Number, gems.Gives[0].Quantity));
        Assert.Equal(3, warnings.Count);
    }

    [Theory]
    [InlineData("ever", OfferPeriod.Ever)]
    [InlineData("day", OfferPeriod.Day)]
    [InlineData("week", OfferPeriod.Week)]
    [InlineData("month", OfferPeriod.Month)]
    [InlineData("campaign", OfferPeriod.Campaign)]
    [InlineData("season", default(OfferPeriod))]
    public async Task A_limit_counts_per_period(string per, OfferPeriod period)
    {
        using var folder = DeployFolder.Of("c1", (10, [$$$"""{"id": 50, "price": {"type": "free"}, "gives": [], "limit": {"count": 3, "per": "{{{per}}}"}}"""]));

        Assert.Equal(period, Reads.In(await folder.LoadAsync(), () => GameData.Get<GemPack>(50).Limit.Per));
    }

    [Fact]
    public async Task A_reference_resolves_in_the_snapshot_it_was_read_from()
    {
        using var first = Deploys.Deploy();
        using var second = Deploys.Second();
        var rival = Reads.In(await first.LoadAsync(), () => GameData.Get<Hero>(1).Rival);

        using (TestGameData.Use(await second.LoadAsync()))
        {
            Assert.Equal("mage", rival.Value.Key);
            Assert.Equal("wizard", GameData.Get<Hero>(1).Rival.Value.Key);
        }
    }

    [Fact]
    public async Task Missing_instances_and_empty_references_are_not_found()
    {
        using var folder = Deploys.Deploy(heroes: ["""{"id": 1, "k3x9ab2f": "knight", "w8e2r5ty": 9, "z9x8c7v6": {"b5n4m3q2": 1}}"""]);
        using var empty = DeployFolder.Of("c1");
        var snapshot = await folder.LoadAsync();
        var noSingleton = await empty.LoadAsync();

        Assert.All(
            [
                () => Reads.In(snapshot, () => GameData.Get<Hero>(1).Rival.Value),
                () => Reads.In(snapshot, () => GameData.Get<Hero>(5)),
                () => Reads.In(snapshot, () => GameData.Find<Hero>("nobody")),
                () => Reads.In(noSingleton, () => GameData.Get<Settings>()),
                () => (object)default(Ref<Hero>).Value,
            ],
            (Func<object> read) => Assert.Equal(ErrorCodes.NotFound, Assert.Throws<ToabaException>(read).Code));
        using (TestGameData.Use(snapshot))
        {
            Assert.False(GameData.TryGet<Hero>(5, out _));
            Assert.False(GameData.TryFind<Hero>("nobody", out _));
            Assert.True(GameData.TryFind<Hero>("knight", out var knight) && knight.Number == 1);
            Assert.Throws<InvalidOperationException>(() => GameData.Find<Marker>("any"));
        }
    }

    [Fact]
    public async Task Data_that_differs_from_the_code_reads_empty_values_and_warns_once_per_parameter()
    {
        using var folder = Deploys.Deploy(heroes:
        [
            """{"id": 1, "q2w3e4r5": "strong", "p0q7m1zt": "unknown", "z9x8c7v6": {}, "zzzzzzzz": 1}""",
            """{"id": 2, "q2w3e4r5": "weak", "z9x8c7v6": {}}""",
            """{"id": 3, "k3x9ab2f": "rogue"}""",
        ]);
        var warnings = new List<string>();
        var snapshot = await folder.LoadAsync(warnings);

        using (TestGameData.Use(snapshot))
        {
            var hero = GameData.Get<Hero>(1);
            Assert.Equal(("", 10, (Rarity)0, 0), (hero.Key, hero.Attack, hero.Rarity, hero.Stats.Hp));
            Assert.Equal(0, GameData.Get<Hero>(3).Stats.Hp);
        }
        Assert.Equal(
            [
                "Game data of template Hero (2), instance 1: parameter k3x9ab2f is required and has no value.",
                "Game data of template Hero (2), instance 1: parameter q2w3e4r5 holds a text where a 32-bit integer was expected.",
                "Game data of template Hero (2), instance 1: parameter z9x8c7v6.b5n4m3q2 is required and has no value.",
                "Game data of template Hero (2), instance 3: parameter z9x8c7v6 is required and has no value.",
            ],
            warnings.Order());
    }

    [Fact]
    public async Task Warns_when_the_code_was_generated_from_other_definitions()
    {
        using var folder = new DeployFolder();
        folder.Deploy("c1", []);
        var same = folder.ManifestSha256;
        folder.Deploy("c2", [], definitions: """{"format": 1, "templates": [{}], "value_sets": []}""");
        var (sameWarnings, otherWarnings) = (new List<string>(), new List<string>());

        await folder.LoadAsync(sameWarnings, same);
        await folder.LoadAsync(otherWarnings);

        Assert.Empty(sameWarnings);
        Assert.Equal(
            [$"The game data deploy {folder.ManifestSha256} has definitions different from the ones its code was generated from, " +
                "of bookmark production. Generate the game data code again."],
            otherWarnings);
    }

    [Fact]
    public async Task Templates_the_code_doesnt_read_are_skipped()
    {
        using var folder = new DeployFolder();
        folder.Deploy("c1", [(2, [folder.Part(2, 0, Deploys.Heroes[2])]), (99, [new string('0', 64)])]);

        Assert.Equal("mage", Reads.In(await folder.LoadAsync(), () => GameData.Get<Hero>(2).Key));
    }

    [Fact]
    public async Task Refuses_files_it_cant_read()
    {
        using var otherFormat = new DeployFolder();
        otherFormat.Deploy("c1", [], format: 2);
        using var otherTemplate = new DeployFolder();
        otherTemplate.Deploy("c1", [(2, [otherTemplate.Part(4, 0, Deploys.Settings)])]);
        using var broken = new DeployFolder();
        var brokenPart = broken.File("""{"format": 1, "template": 2, "part": 0, "instances": [{"id": """);
        broken.Deploy("c1", [(2, [brokenPart])]);
        using var noInstanceId = new DeployFolder();
        noInstanceId.Deploy("c1", [(2, [noInstanceId.Part(2, 0, """{"k3x9ab2f": "knight"}""")])]);

        var error = await Assert.ThrowsAsync<ToabaException>(() => otherFormat.LoadAsync());
        Assert.Equal(
            (ErrorCodes.GameDataUnreadable, "The game data is format 2, and this version of Toaba.Functions reads format 1. Update Toaba.Functions."),
            (error.Code, error.Message));
        Assert.Equal(
            $"Couldn't read the game data's part 0 of template 2 ({brokenPart}).",
            (await Assert.ThrowsAsync<ToabaException>(() => broken.LoadAsync())).Message);
        foreach (var folder in new[] { otherTemplate, noInstanceId })
            Assert.Equal(ErrorCodes.GameDataUnreadable, (await Assert.ThrowsAsync<ToabaException>(() => folder.LoadAsync())).Code);
    }

    [Fact]
    public async Task A_deploy_not_in_the_folder_isnt_loaded()
    {
        using var folder = Deploys.Deploy();

        foreach (var manifest in new[] { new string('0', 64), "../files/" + folder.ManifestSha256 })
            Assert.Equal(
                ErrorCodes.GameDataNotLoaded,
                (await Assert.ThrowsAsync<ToabaException>(() => folder.LoadAsync(manifestSha256: manifest))).Code);
    }

    [Fact]
    public async Task Refuses_a_manifest_naming_a_file_by_a_path()
    {
        using var folder = new DeployFolder();
        folder.Deploy("c1", [(2, [".."])]);

        Assert.Equal(ErrorCodes.GameDataUnreadable, (await Assert.ThrowsAsync<ToabaException>(() => folder.LoadAsync())).Code);
    }
}
