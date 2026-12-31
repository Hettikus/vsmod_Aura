# Aura Sample

This small mod gives an administrator a 20-second walking speed bonus. It shows how a provider registers a C# operation, configures it from JSON, applies it to a player and removes its own stat contribution.

The example deliberately overlaps Aura's built-in `aura:modifyStat`. Use the built-in operation for ordinary speed bonuses. Use the registration pattern when you need custom behavior.

## Try it

1. Install `aura_1.0.0-rc.10.zip` and `aurasample_0.1.7.zip` on your test server and clients. Both mods are universal. AuraTestProvider is optional.
2. Join as a player with `auraadmin`. Run `/aura types aurasample:stride` to check registration.
3. Enter `/aurastride` in player chat. Inspect `/aura list` for `aurasample:quick-step`. Walking speed should increase by 0.10. The sample ships no artwork, so the default HUD shows a question mark if the buff bar is enabled.
4. Repeat the command after ten seconds. Expect a single refreshed effect with the same bonus. After twenty more seconds of server simulation, the bonus should disappear. Other movement bonuses remain.
5. Let the effect expire before removing the sample from server and clients.

## Build from source

Use the .NET 10 SDK. Open the extracted `aurasample-source-0.1.7.zip` folder, or the repository's `examples/MinimalProvider` folder. Extract the Aura ZIP into a separate reference folder. Point `GameDir` at a Vintage Story installation containing `VintagestoryAPI.dll` and `Lib/Newtonsoft.Json.dll`. Point `AuraDir` at the directory containing `Aura.dll`.

```sh
dotnet build AuraSample.csproj -c Release -p:GameDir="/path/to/game" -p:AuraDir="/path/to/extracted-aura"
```

On Windows, use paths such as `-p:GameDir="D:\VS\1.22.8"` and `-p:AuraDir="D:\VS\references\aura"`. Package `bin/Release/net10.0/AuraSample.dll` and `modinfo.json` at the root of the mod ZIP. Keep the MIT license with the example. Exclude game DLLs and Aura.dll.

## Adapt Stride.cs

- `Start` registers `aurasample:stride` on the server before Aura closes its registry. `Validate` checks the specification at startup.
- `StartServerSide` registers the command. The command applies the specification to its caller through `ApplyDirect`. Your own mod can call it from an existing gameplay event.
- `aurasample:quick-step` identifies the effect for stacking. `aurasample:command` identifies its source. `aurasample:stride` selects the operation implementation.
- `Configure` checks the operation's fields and rejects periodic use. It has no gameplay side effects. Keep player state out of the operation object because a compiled specification can be shared.
- `Stride` implements [`IMagnitudeOperation`](DEVELOPERS.md#editing-magnitude) to opt into partial cleansing and direct strength edits.
- `Activate` uses the resolved `MagnitudeFactor` and Aura's contribution key. `Deactivate` removes only that key. Aura owns the timer.
- When adapting the example, change the mod ID, namespace, operation and effect codes, source and command name together. Keep the new operation registered while saved effects depend on it.
