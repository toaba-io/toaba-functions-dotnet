# Changelog

## 0.1.0

- `[Function("name")]` makes a public method a function your game calls, with `{name}` segments in the route filling its parameters.
- `FunctionContext`: the app, the player, the request ID and the player's attributes, with `Log`, `LogWarning`, `LogError` and `LogException` for the function's logs.
- `FunctionContext.RequireSameGameData`: fails a call when the game loaded other game data than the function reads.
- `FunctionException` fails a call with your own error code, message and status.
- `PlayerState`: read and change the calling player's items and counters, saved when the function returns.
- `GameData`, `Ref<T>`, `IOwnable` and `PlayerCounter` for the code `toaba game-data generate` writes, with `TestGameData` to load game data in tests.
- Building the project writes `functions.json`, which `toaba functions deploy` checks, and `dotnet publish` includes it.
- Unity's **Tools → Toaba → Generate Functions Code** reads your functions through this package.
