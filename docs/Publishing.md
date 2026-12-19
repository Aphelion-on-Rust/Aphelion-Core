# Publishing your game

```bash
aphelion publish                      # current folder, for the OS you are on
aphelion publish MyGame --rid win-x64 # build for Windows from any OS
aphelion publish --rid linux-x64 --out dist/linux
aphelion publish --no-single-file     # a folder of files instead of one executable
```
(From a source checkout use `./aphelion publish …`.)

The output is a **self-contained** folder: players do not need .NET installed. By default it is a single executable plus your `assets/` folder and the native libraries (windowing, OpenAL audio, optional ray tracer). Zip the folder to share it.

Runtime identifiers (`--rid`): `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`. Cross-compiling works for managed code; test on the target OS before releasing.

## Assets
Projects created with `aphelion new` copy everything under `assets/` next to the executable (`<None Include="assets\**" CopyToOutputDirectory="PreserveNewest" />`). Load with paths relative to the game folder: `Load.Image("hero", "assets/hero.png")`, `Assets.Texture("assets/hero.png")`. For an existing project add the same `<None Include>` line to your `.csproj`.

## Save files
`SaveData` writes to the player's user folder (`%AppData%/AphelionGames/<GameName>` on Windows, `~/.config/AphelionGames/...` elsewhere). Set `SaveData.GameName` once at startup.

## Checklist
- Set `GameOptions.Title`, `Width/Height`, `Fullscreen` as you want them.
- Run the published build once on a clean machine (or VM) to check audio, window and assets.
- Optional: build the native ray tracer for each platform (`native/aphelion_rt/build.sh`) before publishing if your game uses `Aphelion.Lighting` baking/ray tracing; otherwise the managed fallback is used.
- `F11` toggles fullscreen unless you set `AllowFullscreenToggle = false`.
