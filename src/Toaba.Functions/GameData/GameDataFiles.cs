using System.Text.Json;
using System.Text.RegularExpressions;

namespace Toaba;

internal partial class StoredFile
{
    public string? Sha256 { get; set; }
    public long SizeBytes { get; set; }

    // A hash names a file in the cache, so one that isn't a hash is refused.
    public bool IsValid() => IsSha256(Sha256) && SizeBytes >= 0;

    public static bool IsSha256(string? sha256) => sha256 is not null && Hex().IsMatch(sha256);

    [GeneratedRegex(@"^[0-9a-f]{64}\z")]
    private static partial Regex Hex();
}

// A deploy's manifest file: the parts of each template's instances, and how each counter resets.
internal sealed class GameDataManifest
{
    public const int KnownFormat = 1;

    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public int? Format { get; set; }
    public string? Change { get; set; }
    public GameDataTemplate[]? Templates { get; set; }
    public StoredFile? Definitions { get; set; }
    public GameDataPartFile[] Sealed { get; set; } = [];
    public GameDataCounter?[]? Counters { get; set; }

    public bool IsValid() =>
        Change is not null && (Definitions?.IsValid() ?? false) && Templates is not null
        && Templates.All(template => template?.Parts is not null && AreValid(template.Parts)) && AreValid(Sealed);

    static bool AreValid(GameDataPartFile?[] parts) => parts.All(part => part?.IsValid() ?? false);

    /// <summary>Refuses the files of a format this runtime can't read.</summary>
    public static void RequireFormat(long? format)
    {
        if (format != KnownFormat)
            throw new ToabaException(
                ErrorCodes.GameDataUnreadable,
                $"The game data is format {format?.ToString() ?? "unknown"}, and this version of Toaba.Functions reads format {KnownFormat}. Update Toaba.Functions.");
    }

    public static ToabaException Unreadable(string file) =>
        new(ErrorCodes.GameDataUnreadable, $"Couldn't read the game data's {file}.");
}

internal sealed class GameDataTemplate
{
    public long Id { get; set; }
    public GameDataPartFile[]? Parts { get; set; }
}

internal sealed class GameDataPartFile : StoredFile
{
    public int Part { get; set; }
    public int Count { get; set; }
}

// A part's instances that are only in campaigns, each encrypted with its own key.
internal sealed record GameDataSealedPart(int? Format, GameDataSealedInstance[] Instances);

internal sealed record GameDataSealedInstance(long Id, byte[] Sealed);

internal sealed class GameDataCounter
{
    public long Number { get; set; }
    public JsonElement Reset { get; set; }
}
