using GameDefinitions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Toaba.Functions.Tests;

public class TestHelpersTests
{
    [Fact]
    public async Task Loads_the_deploy_the_download_names()
    {
        using var folder = Deploys.Deploy();
        var downloaded = folder.ManifestSha256;
        folder.Deploy("c2", [(2, [folder.Part(2, 0, """{"id": 2, "k3x9ab2f": "wizard", "z9x8c7v6": {"b5n4m3q2": 50}}""")])]);
        File.WriteAllText(Path.Combine(folder.Path, "game-data.json"),
            $$"""{"bookmark": "live", "manifest_sha256": "{{downloaded}}"}""");
        var warnings = new List<string>();

        var snapshot = await TestGameData.LoadAsync(folder.Path, warnings.Add, TestContext.Current.CancellationToken);

        Assert.Empty(warnings);
        Assert.Equal((downloaded, "c1"), (snapshot.ManifestSha256, snapshot.Change));
        using (TestGameData.Use(snapshot))
            Assert.Equal("mage", GameData.Get<Hero>(2).Key);
    }

    [Fact]
    public async Task A_folder_without_a_download_says_how_to_make_one()
    {
        using var folder = Deploys.Deploy();

        var error = await Assert.ThrowsAsync<ToabaException>(
            () => TestGameData.LoadAsync(folder.Path, cancellation: TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCodes.GameDataNotLoaded, error.Code);
        Assert.Equal(
            $"{folder.Path} has no game-data.json. Download game data into the test project with " +
            "`toaba game-data download --out <project>/TestData` and copy it to the test's output.",
            error.Message);
    }

    [Fact]
    public async Task Refuses_a_download_that_names_no_manifest()
    {
        using var folder = Deploys.Deploy();
        File.WriteAllText(Path.Combine(folder.Path, "game-data.json"), """{"manifest_sha256": "../manifest"}""");

        var error = await Assert.ThrowsAsync<ToabaException>(
            () => TestGameData.LoadAsync(folder.Path, cancellation: TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCodes.GameDataUnreadable, error.Code);
    }

    [Fact]
    public void A_test_context_holds_what_it_is_given_and_fixed_values()
    {
        var vip = new PlayerAttributes(new Dictionary<string, object> { ["vip"] = true });
        using var factory = new LoggerFactory();
        var logger = factory.CreateLogger("test");

        var context = FunctionContext.ForTest(playerId: "player_1", function: "summon", attributes: vip, logger: logger);

        Assert.Equal(
            ("app_test", "org_test", "player_1", "summon", "request_test", (string?)null),
            (context.AppId, context.OrgId, context.PlayerId, context.Function, context.RequestId, context.GameDataSha256));
        Assert.Same(vip, context.PlayerAttributes);
        Assert.Same(logger, context.Logger);
        var plain = FunctionContext.ForTest();
        Assert.Same(PlayerAttributes.None, plain.PlayerAttributes);
        Assert.Same(NullLogger.Instance, plain.Logger);
    }
}
