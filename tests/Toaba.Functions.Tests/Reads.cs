namespace Toaba.Functions.Tests;

static class Reads
{
    // What read answers with snapshot as the run's game data.
    public static T In<T>(GameDataSnapshot snapshot, Func<T> read)
    {
        using (TestGameData.Use(snapshot))
            return read();
    }
}
