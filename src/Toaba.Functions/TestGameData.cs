using System.Text.Json;
using Toaba.Functions.Hosting;

namespace Toaba.Functions;

/// <summary>Game data for unit tests of functions, read as a function's run reads it.</summary>
public static class TestGameData
{
    /// <summary>
    /// Loads the deploy that <c>toaba game-data download</c> wrote into <paramref name="folder"/>, the one its
    /// <c>game-data.json</c> names. Warnings go to <paramref name="warn"/>, standard error by default.
    /// </summary>
    /// <exception cref="ToabaException"><c>game_data_not_loaded</c> when the folder has no <c>game-data.json</c>.</exception>
    public static async Task<GameDataSnapshot> LoadAsync(
        string folder, Action<string>? warn = null, CancellationToken cancellation = default) =>
        await LoadAsync(folder, await DownloadedAsync(folder, cancellation), warn, cancellation);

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

    const string Index = "game-data.json";

    static async Task<string> DownloadedAsync(string folder, CancellationToken cancellation)
    {
        var index = Path.Combine(folder, Index);
        byte[] json;
        try
        {
            json = await File.ReadAllBytesAsync(index, cancellation);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new ToabaException(ErrorCodes.GameDataNotLoaded,
                $"{Path.GetFullPath(folder)} has no {Index}. Download game data into the test project with " +
                "`toaba game-data download --out <project>/TestData` and copy it to the test's output.");
        }
        Downloaded? downloaded;
        try
        {
            downloaded = JsonSerializer.Deserialize<Downloaded>(json, GameDataManifest.Json);
        }
        catch (JsonException)
        {
            throw GameDataManifest.Unreadable(index);
        }
        return downloaded?.ManifestSha256 is { } sha256 && StoredFile.IsSha256(sha256) ? sha256 : throw GameDataManifest.Unreadable(index);
    }

    sealed record Downloaded(string? ManifestSha256);
}
