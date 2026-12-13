using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Toaba.Functions.Tests;

public sealed class PackedSample : IAsyncLifetime
{
    static readonly string Root = Repository(AppContext.BaseDirectory);

    public string Folder { get; } = Directory.CreateTempSubdirectory("toaba-functions-").FullName;

    public string Published => Path.Combine(Folder, "publish");

    public string Description => Path.Combine(Folder, "hello.description.json");

    public async ValueTask InitializeAsync()
    {
        var feed = Path.Combine(Folder, "feed");
        await Dotnet("pack", Path.Combine(Root, "src", "Toaba.Functions"), "--artifacts-path", Path.Combine(Folder, "build"), "-o", feed, "-p:Version=0.1.0");

        var sample = Path.Combine(Folder, "Hello");
        Directory.CreateDirectory(sample);
        foreach (var file in Directory.GetFiles(Path.Combine(Root, "samples", "Hello")))
            File.Copy(file, Path.Combine(sample, Path.GetFileName(file)));
        File.WriteAllText(Path.Combine(sample, "Gifts.cs"), Gifts);
        await Dotnet("publish", sample, "--source", feed, "-o", Published,
            $"-p:RestorePackagesPath={Path.Combine(Folder, "packages")}", $"-p:ToabaFunctionsDescription={Description}");
    }

    public ValueTask DisposeAsync()
    {
        Directory.Delete(Folder, recursive: true);
        return ValueTask.CompletedTask;
    }

    const string Gifts = """
        using Microsoft.AspNetCore.Http;
        using Toaba;
        using Toaba.Functions;

        public static class Gifts
        {
            sealed record Item(long Number) : IOwnable;

            [Function("give")]
            public static long Give(long item, long quantity, PlayerState state)
            {
                state.Add(new Item(item), quantity);
                return state.Quantity(new Item(item));
            }

            [Function("tags")]
            public static int Tag(List<string> tags) => tags.Count;

            [Function("webhook")]
            public static Task Webhook(HttpContext http) => http.Response.WriteAsync("ok");
        }
        """;

    static async Task Dotnet(params string[] args)
    {
        var result = await Process.RunAndCaptureTextAsync("dotnet", args, TestContext.Current.CancellationToken);
        Assert.True(result.ExitStatus.ExitCode == 0, $"dotnet {string.Join(' ', args)}\n{result.StandardOutput}\n{result.StandardError}");
    }

    static string Repository(string folder) =>
        File.Exists(Path.Combine(folder, "Toaba.Functions.slnx")) ? folder : Repository(Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar))!);
}

public class PackageTests(PackedSample sample) : IClassFixture<PackedSample>
{
    [Fact]
    public void Publishing_writes_the_functions_manifest()
    {
        Assert.Equal("{\"format\":1,\"level\":2,\"functions\":[\"give\",\"hello\",\"levels/{level}/score\",\"tags\",\"webhook\"]}\n",
            File.ReadAllText(Path.Combine(sample.Published, "functions.json")));
    }

    [Fact]
    public void Describes_the_functions_a_game_calls_and_their_types_when_asked()
    {
        var description = JsonNode.Parse(File.ReadAllText(sample.Description))!;

        Assert.Equal(1, (int)description["format"]!);
        var functions = description["functions"]!.AsArray().ToDictionary(function => (string)function!["route"]!, function => function!);
        var (hello, score, give) = (functions["hello"], functions["levels/{level}/score"], functions["give"]);
        Assert.Equal(("Hello", "Greetings", "Hello"), ((string)hello["namespace"]!, (string)hello["class"]!, (string)hello["method"]!));
        Assert.Equal("""[{"name":"name","field":"name","route":false,"optional":false,"type":{"kind":"string"}}]""",
            hello["parameters"]!.ToJsonString());
        Assert.Equal("""{"kind":"string"}""", hello["returns"]!.ToJsonString());
        Assert.Equal([true, false], score["parameters"]!.AsArray().Select(parameter => (bool)parameter!["route"]!));
        Assert.Equal("""{"kind":"type","name":"Hello.ScoreResult"}""", score["returns"]!.ToJsonString());
        Assert.False((bool)score["state"]!);
        Assert.Equal(["item", "quantity"], give["parameters"]!.AsArray().Select(parameter => (string)parameter!["name"]!));
        Assert.True((bool)give["state"]!);
        Assert.Equal("""[{"name":"tags","field":"tags","route":false,"optional":false,"type":{"kind":"list","item":{"kind":"string"}}}]""",
            functions["tags"]["parameters"]!.ToJsonString());
        Assert.Equal(["Hello.ScoreResult"], description["types"]!.AsObject().Select(type => type.Key));
        Assert.Equal(["webhook"], description["raw"]!.AsArray().Select(route => (string)route!));
    }
}
