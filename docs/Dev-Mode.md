# Dev Mode (`aphelion dev`)

Like `npm run dev`, but the output is a desktop window.

```
$ ./aphelion dev samples/CafeSample

  ▲ Aphelion Core v0.0.1-alpha  (dev)
  - Project:   /…/samples/CafeSample/CafeSample.csproj
  - Watching:  **/*.cs  **/*.csproj   (save = hot reload, F5 = force rebuild)

 ○ Compiling...
 ✓ Compiled in 2.4s
 ✓ Loaded CafeGame
 ○ Compiling...
 ✓ Compiled in 1.1s
 ✓ Hot reloaded (CafeGame) #1
```

## How it works
1. The host opens the window and keeps it open for the whole session (window, GL context and input persist).
2. A `FileSystemWatcher` watches `*.cs`, `*.csproj`, `*.props` (ignoring `bin/`, `obj/`). Changes are debounced (250 ms).
3. The host runs `dotnet build -c Debug -o <temp>/bN` on your project in the background (the window keeps rendering).
4. On success the new assembly is loaded into a **collectible `AssemblyLoadContext`**. Its `IGameModule` is created, `Load()` builds a **fresh scene**, and the host swaps it in at the next frame. The old scene is destroyed, `Unload()` is called on the old module, and the old assembly is unloaded.
5. `Aphelion.*`, `Silk.NET.*` and framework assemblies always come from the host, so types are shared between host and game.

## Failure handling
| Situation | Behaviour |
|---|---|
| Compile error | Errors are printed in the terminal **and drawn in the game window**; the **previous version keeps running**; title bar shows `✗ build error`. |
| Exception in `Load()` | Printed; old version keeps running. |
| Exception at runtime (`Update` etc.) | Printed once per second and shown in the window; the frame is skipped, the window stays open; fix and save. |
| No `IGameModule` found | Printed; nothing swapped. |

## Keys
`F5` forces a rebuild.

## Assets
`Assets.Root` points at your project folder, so `Assets.Texture("hero.png")` reads the file you are editing. Saving a `.png`, `.json`, `.txt`, `.glsl`, `.tmj` or `.csv` file triggers the same reload (the asset cache is cleared first), so art changes show up as fast as code changes. A "RELOADED #n" toast appears in the window after each successful swap.

## What is preserved across a reload
Always: window, input state, window size, audio device. The scene is rebuilt by `Load`, but you can opt state in:

```csharp
public sealed class Player : Component
{
    [Persist] public int Coins;              // field or property, carried as JSON
    [Persist] public Vector2 Spawn;
}
// entity.AddComponent<PersistTransform>();  // keeps the entity's position/rotation/scale
```
Values are captured from the old scene and re-applied to the new one right after `Load()` (matched by entity name + order and component type name). Use simple types (numbers, strings, bools, enums, Vector2/3, Quaternion, lists/arrays). Anything else, such as physics velocities, is rebuilt. Put values you want to keep tweaking in `const`/`static readonly` fields at the top of your module (as the samples do) so a save changes them instantly.

## Requirements and limits
- `dotnet` on PATH, a GPU/driver with OpenGL 3.3.
- Your project must reference `Aphelion.Core` (the template does) and contain one public class implementing `IGameModule` with a parameterless constructor.
- `Unload()` runs after the new version's `Load()`, so do not clear shared static state there. Hot reload is a rebuild + scene swap, not Edit-and-Continue; typical turnaround is 1–3 s. Changing Aphelion.Core itself requires restarting the host.
- Static fields inside your game assembly are reset on reload (new assembly). Native handles must be released in `Unload()`.
