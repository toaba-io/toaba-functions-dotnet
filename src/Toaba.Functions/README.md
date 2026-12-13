# Toaba.Functions

Server code for games on [Toaba](https://toaba.io): mark a public method `[Function("name")]` in a
.NET 11 class library, and signed-in players can call it from your game.

```csharp
using Toaba.Functions;

public static class Greetings
{
    [Function("hello")]
    public static string Hello(string name, FunctionContext context) =>
        $"Hello {name}, you are player {context.PlayerId}";
}
```

Building the project writes `functions.json` next to it, which `toaba functions deploy` needs.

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
