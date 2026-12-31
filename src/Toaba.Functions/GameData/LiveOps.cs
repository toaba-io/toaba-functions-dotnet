namespace Toaba;

/// <summary>
/// The instances campaigns made live for the calling player, among those that are only in campaigns.
/// Reads outside a run throw a <see cref="ToabaException"/>, as those of <see cref="GameData"/> do.
/// </summary>
public static class LiveOps
{
    /// <summary>The template's instances campaigns made live, by instance number.</summary>
    public static IReadOnlyList<Live<T>> Live<T>() where T : GameDataDocument => GameData.Snapshot.Documents<T>().Live;

    /// <summary>
    /// The template's instances that ended and players can still claim from, by instance number.
    /// <see cref="GameData.All{T}"/> leaves them out, and <see cref="GameData.Find{T}"/> finds them.
    /// </summary>
    public static IReadOnlyList<Live<T>> Claimable<T>() where T : GameDataDocument => GameData.Snapshot.Documents<T>().Claimable;

    /// <summary>
    /// Fails the call with 409 <c>not_live</c> when <paramref name="instance"/> is only in campaigns and none makes it live now,
    /// also in its claim period. Use it where players earn or buy.
    /// </summary>
    public static void RequireLive(IGameDataDocument instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        var table = GameData.Snapshot.Deploy.Registered(instance.GetType());
        if (!table.Has(instance.Number) && GameData.Live?.Of(table)?.IsLive(instance.Number) != true)
            throw new ToabaException(ErrorCodes.NotLive, $"Instance {instance.Number} of template {table.Type.Label} isn't live.", 409);
    }
}

/// <summary>An instance a campaign gives the player, and until when.</summary>
public sealed class Live<T> where T : GameDataDocument
{
    internal Live(T item, DateTimeOffset? endTime) => (Item, EndTime) = (item, endTime);

    public T Item { get; }

    /// <summary>When the campaign ends, null for one with no end; for an instance to claim, when its claim period ends.</summary>
    public DateTimeOffset? EndTime { get; }
}
