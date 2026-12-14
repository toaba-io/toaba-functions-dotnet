using System;

namespace Toaba
{
    /// <summary>A player's record of a player data template, kept by the functions that write it.</summary>
    public abstract class PlayerData
    {
        private protected PlayerData()
        {
        }

        /// <summary>When the record was first stored, null until it is.</summary>
        public DateTimeOffset? CreateTime { get; internal set; }

        /// <summary>When the record was last stored, null until it is.</summary>
        public DateTimeOffset? UpdateTime { get; internal set; }
    }

    /// <summary>One of the player's many records of a template, implemented by generated code.</summary>
    public abstract class PlayerRecord : PlayerData
    {
        /// <summary>The record's key, set when it is added to the player.</summary>
        public string? Key { get; internal set; }
    }

    /// <summary>The player's one record of a template, implemented by generated code.</summary>
    public abstract class PlayerSingleton : PlayerData
    {
    }
}
