using System.ComponentModel;
using System.Text.Json;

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
    public static IDisposable Use(GameDataSnapshot? snapshot, string? deploy) => Use(snapshot, deploy, null);

    /// <summary>The same, with what live campaigns change for the call.</summary>
    public static IDisposable Use(GameDataSnapshot? snapshot, string? deploy, LiveGameData? live) =>
        snapshot is null && deploy is not null ? GameData.Unavailable(deploy, live) : GameData.Use(snapshot, live);

    /// <summary>
    /// What campaigns change for the player, applied to <paramref name="snapshot"/>, whose files must still be in its
    /// folder: the instances they made <paramref name="live"/>, those that ended and are still
    /// <paramref name="claimable"/>, each list in number order, and the values they give parameters.
    /// <paramref name="version"/> names the campaigns live for the player.
    /// </summary>
    public static Task<LiveGameData> ApplyAsync(
        GameDataSnapshot? snapshot, string version, IEnumerable<GivenInstance> live, IEnumerable<GivenInstance> claimable,
        IEnumerable<(long Instance, string Parameter, JsonElement Value)> overrides, CancellationToken cancellation) =>
        snapshot is null
            ? Task.FromResult(new LiveGameData(version, []))
            : snapshot.Overrides.ApplyAsync(version, live, claimable, overrides, cancellation);
}

/// <summary>An instance that is only in campaigns, the key that opens it, and until when the player has it.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly record struct GivenInstance(long Instance, string Key, DateTimeOffset? EndTime);
