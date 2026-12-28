using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Toaba.Functions.Tests;

// Deploys in a folder laid out as TestGameData reads them: files/<sha256>.
sealed class DeployFolder : IDisposable
{
    // The definitions GameData.g.cs was generated from.
    public const string Definitions = """{"format": 1, "templates": [], "value_sets": []}""";

    readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("toaba-game-data-");

    public DeployFolder() => Directory.CreateDirectory(System.IO.Path.Combine(Path, "files"));

    public string Path => directory.FullName;

    public string ManifestSha256 { get; private set; } = "";

    public string DefinitionsSha256 { get; private set; } = "";

    // Each template's instances, two to a part.
    public static DeployFolder Of(string change, params (long Template, string[] Instances)[] templates)
    {
        var folder = new DeployFolder();
        folder.Deploy(change, [.. templates.Select(template => (template.Template, template.Instances
            .Chunk(2)
            .Select((instances, part) => folder.Part(template.Template, part, instances))
            .ToArray()))]);
        return folder;
    }

    // The last deploy unless another manifest is named.
    public Task<GameDataSnapshot> LoadAsync(List<string>? warnings = null, string? manifestSha256 = null) =>
        TestGameData.LoadAsync(Path, manifestSha256 ?? ManifestSha256, (warnings ?? []).Add, TestContext.Current.CancellationToken);

    public string File(string content)
    {
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        System.IO.File.WriteAllText(System.IO.Path.Combine(Path, "files", sha256), content);
        return sha256;
    }

    public string Part(long template, int part, params string[] instances) =>
        File($$"""{"format": 1, "template": {{template}}, "part": {{part}}, "instances": [{{string.Join(", ", instances)}}]}""");

    // A part of instances that are only in campaigns.
    public string SealedPart(params (long Number, string Sealed)[] instances) =>
        File(JsonSerializer.Serialize(new { format = 1, instances = instances.Select(instance => new { id = instance.Number, @sealed = instance.Sealed }) }));

    // An instance encrypted with its key.
    public static string Seal(string key, long template, string instance)
    {
        var json = Encoding.UTF8.GetBytes($$"""{"template": {{template}}, "instance": {{instance}}}""");
        var (nonce, encrypted, tag) = (new byte[12], new byte[json.Length], new byte[16]);
        using var aes = new AesGcm(Convert.FromBase64String(key), tag.Length);
        aes.Encrypt(nonce, json, encrypted, tag);
        return Convert.ToBase64String([.. nonce, .. encrypted, .. tag]);
    }

    public void Deploy(
        string change, (long Template, string[] Parts)[] templates, int format = 1, string definitions = Definitions,
        (long Number, object? Reset)[]? counters = null, string[]? sealedParts = null)
    {
        DefinitionsSha256 = File(definitions);
        ManifestSha256 = File(JsonSerializer.Serialize(new
        {
            format,
            change,
            definitions = new { sha256 = DefinitionsSha256, size_bytes = 1 },
            templates = templates.Select(template => new
            {
                id = template.Template,
                parts = template.Parts.Select((sha256, part) => new { part, count = 1, sha256, size_bytes = 1 }),
            }),
            @sealed = (sealedParts ?? []).Select(sha256 => new { count = 1, sha256, size_bytes = 1 }),
            counters = (counters ?? []).Select(counter => new { number = counter.Number, reset = counter.Reset }),
        }));
    }

    public void Dispose() => directory.Delete(true);
}
