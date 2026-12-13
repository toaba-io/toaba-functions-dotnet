using Toaba.Functions.Hosting;

namespace Toaba.Functions;

/// <summary>Game data for unit tests of functions, read as a function's run reads it.</summary>
public static class TestGameData
{
    /// <summary>
    /// Loads the deploy whose manifest has the SHA-256 <paramref name="manifestSha256"/> from a
    /// folder holding its files as <c>files/&lt;sha256&gt;</c>, through the generated code in the
    /// loaded assemblies and those they reference. Warnings go to <paramref name="warn"/>, standard
    /// error by default.
    /// </summary>
    public static Task<GameDataSnapshot> LoadAsync(
        string folder, string manifestSha256, Action<string>? warn = null, CancellationToken cancellation = default) =>
        HostedGameData.LoadAsync(folder, manifestSha256, warn ?? Console.Error.WriteLine, cancellation);

    /// <summary>Makes <paramref name="snapshot"/> what <see cref="GameData"/> reads until disposed, awaits included.</summary>
    public static IDisposable Use(GameDataSnapshot snapshot) => GameData.Use(snapshot);
}
