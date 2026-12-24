# Known Issues (v0.0.10-alpha)

**Verification status – please read. Run `./verify.sh` (or `verify.cmd`) first: it builds, tests and writes `verify-report.txt` you can send me.** The package was authored in an environment without the .NET SDK or a GPU.
- ✅ **Verified**: the C++ ray tracer (compiled, BVH checked against brute force, C ABI checked through ctypes), and every C# file passes a structural check (balanced braces, no truncation).
- ⚠️ **Not yet compiled or run**: all C# (Core, Window, CLI, sample, tests) and all GLSL. Expect a handful of compile errors or small bugs on first build. Suggested first steps:
  1. `dotnet build AphelionCore.sln` and fix anything reported (please send me the error text and I will patch the next version).
  2. `dotnet test` – the tests cover math, collisions (GJK/EPA), physics stepping, A*, LOD, ShaderGraph, ray tracer parity, baking.
  3. `./aphelion dev samples/CafeSample`.

**Additional notes for 0.0.5 (Phaser-style layer)**
- Brand-new and the largest unverified surface: expect compile errors / small behavioural differences from Phaser. Please report the first error text and I will patch.
- Arcade bodies are boxes/circles without rotation, no `Body.Debug` drawing, no `physics.add.collider` process-callback, no tilemap-layer colliders (use the engine `Tilemap` + `GenerateCollider`).
- Phaser features not yet present: `Add.DOMElement`, pointer picking through extra cameras, TrueType fonts (BMFont is supported), BMFont XML/binary formats and multi-page fonts, drag constraints (`dragDistanceThreshold`), atlas trimming/rotation.
- Hot reload restarts Phaser scenes from `Init/Preload/Create` (scene state is not persisted).
- Post-processing and multi-scene rendering are untested on real GPUs.

**Additional notes for 0.0.4**
- Gamepad polling uses Silk.NET's gamepad API; the vertical stick direction differs between drivers, so if up/down feels inverted set `Input.State.GamepadInvertY = false`.
- **Hot reload gotcha:** `static` fields in *your* game that hold game code (lambdas, components, `InputMap`s with captured delegates) can keep the old assembly alive and stale. Keep such state in instance fields of your `IGameModule`/components. Engine statics (`Input`, `Sound`, `DebugOverlay`, `SaveData`) are safe.
- Coroutines that throw are logged and the exception propagates to the dev host's error overlay.

**Additional notes for 0.0.3**
- OpenAL (Silk.NET.OpenAL + OpenAL Soft native package) is untested here; if no audio device exists the game falls back to silence and logs a warning.
- Audio formats: WAV only (OGG/MP3 planned). Clips are uploaded once and cached per `AudioClip` instance, so create clips once rather than per frame.
- `[Persist]` carries values as JSON: use simple types. Changing a component's or entity's *name* resets its persisted state.
- Immediate-mode GUI has no layout containers, scrolling or text input yet; mouse coordinates are window coordinates (HiDPI-safe).

**Additional notes for 0.0.2**
- The PNG decoder (`PngCodec`) is new and only round-trip tested against its own encoder; if a particular PNG fails to load, send me the file.
- Font covers A-Z, 0-9 and common punctuation (lowercase renders as uppercase); no accented characters yet.
- `DebugOverlay` is a debugging aid, not a UI system (UI toolkit planned).
- `Unload()` runs *after* the new `Load()` during hot reload, so do not clear shared static state (e.g. `DebugOverlay.ClearAll()`) there.

**Behavioural limitations**
- GL backend: no shadows, no probe/reflection sampling, no text, no image files; one sampler (`uMainTex`) per material.
- Physics: no contact torque, sleeping, joints or CCD; uniform scale only; `MeshCollider` has no BVH.
- Hot reload rebuilds the scene (component state is not preserved); a failed reload keeps the old scene.
- Particles are sprites (no 3D billboards/mesh particles).
- Light baking ignores textures and uses `Material.Color` as albedo.
- Mouse coordinates are window coordinates; HiDPI scaling for picking may need adjusting on some platforms.
