# Changelog

## 0.9.0

- `OfferPrice.Usd`: the price of an offer sold for real money.

## 0.8.0

- An offer has one counter, `bought`.
- Breaking: regenerate your game data code and deploy your functions again.

## 0.7.0

- Collectibles replace ownable items: `IOwnable` is now `ICollectible`.
- `Collectibles`: some collectibles with quantities, as rewards and costs in game data hold them.
- `PlayerState.Add(collectibles)` gives all of them, and `Remove(collectibles)` takes all or fails.
- `IOffer`: an offer's `Price`, `Gives` and `Limit`.
- `LiveOps.RequireLive` takes offers and collectibles of any type.
- `PlayerState.Bought(offer)`: how many of an offer the player ever bought.
- Breaking: regenerate your game data code and deploy your functions again.

## 0.6.0

- Campaigns can make instances live: `GameData` has them while they're live for the player.
- `LiveOps.Live<T>()`: the live instances and when each ends.
- `LiveOps.Claimable<T>()`: the instances that ended and can still be claimed.
- `LiveOps.RequireLive(instance)`: fails a call with 409 `not_live` when the instance isn't live.

## 0.5.1

- Campaigns that change many instances take less time and memory to apply.

## 0.5.0

- Game data reads have the values that live campaigns change for the player.
- `FunctionContext.LiveOpsVersion`: the version of those values the game has.
- `FunctionContext.RequireSameGameData` also fails a call when the game has other live values.

## 0.4.0

- `TestGameData.LoadAsync(folder)` loads the game data `toaba game-data download` wrote.
- `FunctionContext.ForTest` makes a context for a unit test.
- Needs toaba CLI 0.4.0.

## 0.3.0

- Player data: `PlayerState.Add`, `All`, `Find`, `TryFind`, `Remove` and `Get` for a player's records, saved when the function returns.
- Saving fails with 409 `record_limit_exceeded` over 16,384 bytes in a record, 1,000 records or 262,144 bytes in all.
- Components are C# records: replace one with `with`.
- Breaking: regenerate your game data code. Components are now records and compare by value; a component named like a record member (such as `Equals`) gets a trailing `_`.

## 0.2.0

- Counters reset on the period set in the game data: `Counter.Value` is 0 once the value has lapsed.
- `Counter.ExpireTime`: when the value lapses.
- `new PlayerState(startTime, utcOffsetMinutes)` and `PlayerState.At(startTime)` for tests that cross a reset.
- A counter write can fail with `game_data_unavailable` or the new `counter_reset_unsupported`.
- Deploy your functions again to get resets.

## 0.1.0

- `[Function("name")]` makes a public method a function your game calls, with `{name}` segments in the route filling its parameters.
- `FunctionContext`: the app, the player, the request ID and the player's attributes, with `Log`, `LogWarning`, `LogError` and `LogException` for the function's logs.
- `FunctionContext.RequireSameGameData`: fails a call when the game loaded other game data than the function reads.
- `FunctionException` fails a call with your own error code, message and status.
- `PlayerState`: read and change the calling player's items and counters, saved when the function returns.
- `GameData`, `Ref<T>`, `IOwnable` and `PlayerCounter` for the code `toaba game-data generate` writes, with `TestGameData` to load game data in tests.
- Building the project writes `functions.json`, which `toaba functions deploy` checks, and `dotnet publish` includes it.
- Unity's **Tools → Toaba → Generate Functions Code** reads your functions through this package.
