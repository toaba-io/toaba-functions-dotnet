namespace Toaba
{
    /// <summary>
    /// Thrown by game data reads and checks, counter writes and record changes that fail. A function that lets it through fails with its
    /// <see cref="Status"/> and <see cref="Code"/>, or with <c>function_failed</c> when the status is 0.
    /// </summary>
    public sealed class ToabaException : Exception
    {
        /// <summary>One of <see cref="ErrorCodes"/>.</summary>
        public string Code { get; }

        /// <summary>The HTTP status the call fails with, or 0 for <c>function_failed</c>.</summary>
        public int Status { get; }

        internal ToabaException(string code, string message, int status = 0) : base(message)
        {
            Code = code;
            Status = status;
        }
    }

    /// <summary>The codes of <see cref="ToabaException"/>.</summary>
    public static class ErrorCodes
    {
        /// <summary>The game data has no such instance, the reference is empty, or the player has no such record.</summary>
        public const string NotFound = "not_found";

        /// <summary>The game data was read outside a function's run, or the app has no published game data.</summary>
        public const string GameDataNotLoaded = "game_data_not_loaded";

        /// <summary>The call's game data couldn't be loaded, with status 503: the game can call again.</summary>
        public const string GameDataUnavailable = "game_data_unavailable";

        /// <summary>The game data's files couldn't be read.</summary>
        public const string GameDataUnreadable = "game_data_unreadable";

        /// <summary>The instance is only in campaigns and none makes it live now, with status 409.</summary>
        public const string NotLive = "not_live";

        /// <summary>A counter's reset is newer than this version reads, with status 500: deploy the functions again.</summary>
        public const string CounterResetUnsupported = "counter_reset_unsupported";

        /// <summary>An offer's price is newer than this version reads, with status 500: update the package and deploy the functions again.</summary>
        public const string PriceUnsupported = "price_unsupported";

        /// <summary>A player's records would go over a limit of size or count, with status 409.</summary>
        public const string RecordLimitExceeded = "record_limit_exceeded";

        /// <summary>A record holds a value that can't be stored, such as a NUL character or NaN.</summary>
        public const string RecordUnwritable = "record_unwritable";
    }
}
