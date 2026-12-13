using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json.Serialization;

namespace Toaba.Functions;

/// <summary>The call being served. Add a parameter of this type to receive it.</summary>
public sealed class FunctionContext
{
    public required string AppId { get; init; }
    public required string OrgId { get; init; }
    public required string PlayerId { get; init; }

    public required string Function { get; init; }

    /// <summary>Also sent back in the x-request-id header, so a failed call can be found in the logs.</summary>
    public required string RequestId { get; init; }

    /// <summary>The SHA-256 of the game data manifest the game loaded, from X-Toaba-Game-Data; null when it sent none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? GameDataSha256 { get; init; }

    /// <summary>The attributes the studio set on the player's account; empty when it set none.</summary>
    [JsonIgnore]
    public PlayerAttributes PlayerAttributes { get; init; } = PlayerAttributes.None;

    /// <summary>Where <see cref="Log"/> and the other log methods write; nowhere by default.</summary>
    public ILogger Logger { internal get; init; } = NullLogger.Instance;

    /// <summary>A line in the function's logs, with this call's request ID. Console output doesn't show there.</summary>
    public void Log(string message) => Write(LogLevel.Information, message);

    public void LogWarning(string message) => Write(LogLevel.Warning, message);

    public void LogError(string message) => Write(LogLevel.Error, message);

    /// <summary>The exception with its stack trace, as an error.</summary>
    public void LogException(Exception exception) => Write(LogLevel.Error, exception.ToString());

    /// <summary>
    /// Fails the call with 409 <c>game_data_changed</c> when the game loaded other game data than this
    /// run reads. Use it before a purchase.
    /// </summary>
    public void RequireSameGameData()
    {
        if (!string.IsNullOrEmpty(GameDataSha256)
            && !string.Equals(GameDataSha256, GameData.Snapshot.ManifestSha256, StringComparison.OrdinalIgnoreCase))
            throw new FunctionException("game_data_changed", "The game and the function read different game data.", 409);
    }

    // The message as given: braces in it aren't a template.
    void Write(LogLevel level, string message) => Logger.Log(level, default, message, null, static (message, _) => message);
}
