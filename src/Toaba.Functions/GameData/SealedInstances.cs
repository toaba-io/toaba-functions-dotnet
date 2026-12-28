using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Toaba;

// A deploy's instances that are only in campaigns. A file is read when one of them is first looked for.
internal sealed class SealedInstances(string folder, GameDataPartFile[] parts)
{
    const int NonceBytes = 12, TagBytes = 16;

    readonly ReadOnce<Dictionary<long, byte[]>> read = new();

    /// <summary>The instance's part, template and JSON, opened with its key, or null when the deploy doesn't have it.</summary>
    /// <exception cref="ToabaException"><c>game_data_not_loaded</c> when a file of the deploy isn't in the folder.</exception>
    public async Task<(GameDataPartFile Part, long Template, JsonNode Json)?> OpenAsync(long number, string key)
    {
        foreach (var part in parts)
            if ((await read.Get(part.Sha256!, () => ReadAsync(part))).TryGetValue(number, out var content))
            {
                var opened = Open(content, key);
                return (part, (long)opened["template"]!, opened["instance"]!);
            }
        return null;
    }

    async Task<Dictionary<long, byte[]>> ReadAsync(GameDataPartFile part)
    {
        var json = await GameDataReader.ReadFileAsync(folder, part.Sha256!, .., CancellationToken.None);
        var content = JsonSerializer.Deserialize<GameDataSealedPart>(json, GameDataManifest.Json)!;
        GameDataManifest.RequireFormat(content.Format);
        return content.Instances.ToDictionary(instance => instance.Id, instance => instance.Sealed);
    }

    // AES-256-GCM: the nonce, the encrypted JSON, then the tag.
    static JsonNode Open(ReadOnlySpan<byte> content, string key)
    {
        var json = new byte[content.Length - NonceBytes - TagBytes];
        using var aes = new AesGcm(Convert.FromBase64String(key), TagBytes);
        aes.Decrypt(content[..NonceBytes], content[NonceBytes..^TagBytes], content[^TagBytes..], json);
        return JsonNode.Parse(json)!;
    }
}
