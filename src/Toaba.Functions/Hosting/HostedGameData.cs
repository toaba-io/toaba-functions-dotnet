using System.ComponentModel;

namespace Toaba.Functions.Hosting;

/// <summary>For the server that runs functions. Not for functions or their tests; may change in any release.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class HostedGameData
{
    /// <summary>
    /// Reads the deploy whose manifest has the SHA-256 <paramref name="manifestSha256"/> from <c>files/&lt;sha256&gt;</c>
    /// in <paramref name="folder"/>, through the generated code in the loaded assemblies and those they reference.
    /// </summary>
    public static Task<GameDataSnapshot> LoadAsync(string folder, string manifestSha256, Action<string> warn, CancellationToken cancellation)
    {
        GameDataCode.RegisterFrom(AppDomain.CurrentDomain.GetAssemblies());
        return GameDataReader.ReadAsync(folder, manifestSha256, GameDataSchema.Registered, warn, cancellation);
    }

    /// <summary>
    /// Makes <paramref name="snapshot"/> what code reads until disposed; when it is null and <paramref name="deploy"/>
    /// is named, that deploy couldn't be loaded.
    /// </summary>
    public static IDisposable Use(GameDataSnapshot? snapshot, string? deploy) =>
        snapshot is null && deploy is not null ? GameData.Unavailable(deploy) : GameData.Use(snapshot);
}
