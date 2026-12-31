namespace Toaba.Functions.Tests;

// Instances of the templates in GameData.g.cs, as a deploy's parts hold them.
static class Deploys
{
    public static readonly string[] Heroes =
    [
        """{"id": 3, "k3x9ab2f": "rogue", "z9x8c7v6": {"b5n4m3q2": 70}, "g7h8j9k0": {"b5n4m3q2": 5}}""",
        """
        {"id": 1, "k3x9ab2f": "knight", "t7y6u5i4": "Sir", "q2w3e4r5": 12, "s1d2f3g4": 1.5, "y4u5i6o7": false,
         "p0q7m1zt": "r4r3r4r3", "w8e2r5ty": 2, "z9x8c7v6": {"b5n4m3q2": 100}, "h1j2k3l4": "2026-01-02T03:04:05Z",
         "m5n6b7v8": 60, "a1s2d3f4": [2, 3]}
        """,
        """{"id": 2, "k3x9ab2f": "mage", "z9x8c7v6": {"b5n4m3q2": 50}}""",
    ];

    public static readonly string[] Settings =
        ["""{"id": 10, "n1a2m3e4": "Heroes", "r1e2w3d4": [{"collectible": 21, "quantity": 3}, {"collectible": 20, "quantity": 100}], "l1v2l3s4": [1, 2, 3], "b5o6n7u8": [{"b5n4m3q2": 1}]}"""];

    public static readonly string[] Currencies = ["""{"id": 20, "i1c2o3n4": "gold.png"}"""];

    public static readonly string[] Shards = ["""{"id": 21}"""];

    public static readonly string[] Markers = ["""{"id": 30}"""];

    public static readonly string[] Units = ["""{"id": 40}""", """{"id": 41}"""];

    public static readonly string[] Packs =
    [
        """
        {"id": 50, "k1e2y3g4": "gems", "price": {"type": "collectibles", "collectibles": [{"collectible": 21, "quantity": 2}]},
         "gives": [{"collectible": 20, "quantity": 500}], "limit": {"count": 1, "per": "day"}}
        """,
        """{"id": 51, "k1e2y3g4": "gift", "price": {"type": "free"}, "gives": [{"collectible": 20, "quantity": 5}]}""",
    ];

    // A later deploy, where hero 2 is a wizard.
    public static DeployFolder Second() =>
        Deploy("c2", [Heroes[1], """{"id": 2, "k3x9ab2f": "wizard", "z9x8c7v6": {"b5n4m3q2": 50}}"""]);

    public static DeployFolder Deploy(string change = "c1", string[]? heroes = null) =>
        DeployFolder.Of(change, (2, heroes ?? Heroes), (3, Units), (4, Settings), (7, Markers), (8, Currencies), (9, Shards), (10, Packs));
}
