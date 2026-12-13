# Toaba.Functions

The .NET library for functions on [Toaba](https://toaba.io), the PaaS for live games: C# methods
that run on Toaba's servers, called by your signed-in players. A function reads and changes the
player's items and counters and reads your game data, so the rules a player mustn't bend stay out
of the client.

```csharp
using Toaba.Functions;

public static class Greetings
{
    [Function("hello")]
    public static string Hello(string name, FunctionContext context) =>
        $"Hello {name}, you are player {context.PlayerId}";
}
```

## Install

```sh
dotnet new classlib -n Functions
dotnet add Functions package Toaba.Functions
dotnet publish Functions -o publish
toaba functions deploy ./publish
```

[`toaba functions deploy`](https://docs.toaba.io/docs/cli/commands#toaba-functions-deploy) uploads
the folder and serves its functions on the `main` channel. Reading and changing a player's state
with your generated game data is covered in
[change a player's state](https://docs.toaba.io/docs/functions/change-player-state).
[`samples/Hello`](samples/Hello) is a small functions project.

## Versions

Toaba runs functions built with every published version of this package, so releases only add to
it: a project that builds today keeps building and running. A build that uses a version newer than
Toaba runs yet is refused by `toaba functions deploy`; stay on the earlier version until it is
supported. Toaba runs your functions with its own copy of this package, so a fix in a newer release
reaches your functions the next time you deploy after Toaba runs that release.
`Toaba.Functions.Hosting` is for Toaba's servers and is outside this promise. Requires the .NET 11
SDK; projects target `net11.0`.

## Documentation

[docs.toaba.io](https://docs.toaba.io/docs/functions) covers writing functions, changing a
player's state, calling them from your game, and deploying them.

## Development

With the .NET SDK that `global.json` names:

```sh
dotnet build
dotnet test
dotnet pack src/Toaba.Functions -o artifacts
```

After a release is live on nuget.org, set `PackageValidationBaselineVersion` in
`src/Toaba.Functions/Toaba.Functions.csproj` to its version, so each release is checked against the
one before; setting it earlier breaks restore.

## License

Apache-2.0, see [LICENSE](LICENSE). It covers this library only and grants no right to use the
Toaba name or logo.
