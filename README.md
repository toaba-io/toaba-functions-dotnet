# Toaba.Functions

The .NET library for functions on [Toaba](https://toaba.io), the PaaS for live games: C# methods
that run on Toaba's servers, called by your signed-in players. A function reads and changes the
player's collectibles and counters and reads your game data, so the rules a player mustn't bend stay out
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
toaba functions deploy Functions --channel main
```

[`toaba functions deploy`](https://docs.toaba.io/docs/cli/commands#toaba-functions-deploy) builds
the project and serves its functions on the channel. Reading and changing a player's state
with your generated game data is covered in
[change a player's state](https://docs.toaba.io/docs/functions/change-player-state).
[`samples/Hello`](samples/Hello) is a small functions project.

## Test

A unit test calls a function as a method. In the folder that holds the functions project and its
test project:

1. Generate the game data types into the functions project:

   ```sh
   toaba game-data generate --out Functions/GameData
   ```

2. Download the game data that channel `main` serves into the test project:

   ```sh
   toaba game-data download --out Functions.Tests/TestData
   ```

3. Copy it to the test's output, in `Functions.Tests.csproj`:

   ```xml
   <ItemGroup>
     <None Include="TestData/**" CopyToOutputDirectory="PreserveNewest" />
   </ItemGroup>
   ```

4. Load it in the test:

   ```csharp
   using var gameData = TestGameData.Use(await TestGameData.LoadAsync("TestData"));
   var state = new PlayerState();
   Summons.Summon("summer", state, FunctionContext.ForTest());
   Assert.Single(state.All<OwnedUnit>());
   ```

To move to a newer deploy, run `toaba game-data generate` and `toaba game-data download` again,
and commit `TestData` with the generated code.

## Versions

Until 1.0, a minor release such as 0.7.0 can change or remove what your project uses. Its
[changelog](https://github.com/toaba-io/toaba-functions-dotnet/blob/main/CHANGELOG.md) entry then
says what to do in a line that starts with Breaking. A patch release such as 0.7.1 keeps your
project building and running. A build that uses a version newer than Toaba runs yet is refused by
`toaba functions deploy`; stay on the earlier version until it is supported. Toaba runs your
functions with its own copy of this package, so a fix in a newer release reaches your functions the
next time you deploy after Toaba runs that release. `Toaba.Functions.Hosting` is for Toaba's
servers and is outside this promise. Requires the .NET 11 SDK; projects target `net11.0`.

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
