using System.Diagnostics.CodeAnalysis;

namespace Toaba;

/// <summary>
/// The app's published game data, as the classes generated from its templates, in the deploy the
/// function's run started with. Reads outside a run, or in a run of an app with no published game
/// data, throw a <see cref="ToabaException"/> with the code <c>game_data_not_loaded</c>, and in a
/// run whose game data couldn't be loaded, with <c>game_data_unavailable</c>.
/// </summary>
public static class GameData
{
    static readonly AsyncLocal<Run?> run = new();

    /// <summary>Makes <paramref name="snapshot"/>, or none for an app without published game data, what code reads until disposal.</summary>
    internal static IDisposable Use(GameDataSnapshot? snapshot, LiveGameData? live = null) => Use(new Run(snapshot, null, live));

    /// <summary>Makes the deploy <paramref name="manifestSha256"/>, which couldn't be loaded, what code reads until disposal.</summary>
    internal static IDisposable Unavailable(string manifestSha256, LiveGameData? live = null) => Use(new Run(null, manifestSha256, live));

    static IDisposable Use(Run current)
    {
        var restore = new Restore(run.Value);
        run.Value = current;
        return restore;
    }

    /// <summary>A document template's instances, by instance number.</summary>
    public static IReadOnlyList<T> All<T>() where T : GameDataDocument => Snapshot.Documents<T>().All;

    /// <summary>The instance with a number, or <c>not_found</c>.</summary>
    public static T Get<T>(long number) where T : GameDataDocument => Snapshot.Documents<T>().Get(number);

    /// <summary>The instance with a number, if there is one.</summary>
    public static bool TryGet<T>(long number, [NotNullWhen(true)] out T? document) where T : GameDataDocument =>
        (document = Current?.Documents<T>().Search(number)) is not null;

    /// <summary>A singleton template's instance, or <c>not_found</c>.</summary>
    public static T Get<T>() where T : GameDataSingleton => Snapshot.Singleton<T>().Get();

    /// <summary>The instance whose key parameter holds <paramref name="key"/>, or <c>not_found</c>.</summary>
    public static T Find<T>(string key) where T : GameDataDocument => Snapshot.Documents<T>().Find(key);

    /// <summary>The instance whose key parameter holds <paramref name="key"/>, if there is one.</summary>
    public static bool TryFind<T>(string key, [NotNullWhen(true)] out T? document) where T : GameDataDocument =>
        (document = Current?.Documents<T>().Lookup(key)) is not null;

    /// <summary>The run's reset for a counter, null without game data or one; throws when it can't be loaded or read.</summary>
    internal static CounterReset? Reset(long counter) => run.Value is { } current ? Of(current)?.Reset(counter) : null;

    /// <summary>What live campaigns change in the run, or null outside one or when unknown.</summary>
    internal static LiveGameData? Live => run.Value?.Live;

    /// <summary>The run's snapshot.</summary>
    internal static GameDataSnapshot Snapshot => Current
        ?? throw new ToabaException(ErrorCodes.GameDataNotLoaded, "The app has no published game data.");

    static GameDataSnapshot? Current => Of(run.Value);

    static GameDataSnapshot? Of(Run? current) => current switch
    {
        null => throw new ToabaException(
            ErrorCodes.GameDataNotLoaded, "Game data is read while a function runs, or in unit tests inside TestGameData.Use."),
        { Unavailable: { } deploy } => throw new ToabaException(
            ErrorCodes.GameDataUnavailable, $"The game data deploy {deploy} couldn't be loaded. Call again.", 503),
        { Snapshot: var snapshot } => snapshot,
    };

    // A run's game data: a snapshot, none, or a deploy that couldn't be loaded, and what live campaigns change in it.
    sealed record Run(GameDataSnapshot? Snapshot, string? Unavailable, LiveGameData? Live);

    sealed class Restore(Run? previous) : IDisposable
    {
        public void Dispose() => run.Value = previous;
    }
}
