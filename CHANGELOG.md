# Changelog

## v0.0.10-alpha
- **Proportional bitmap fonts:** `BitmapFont.FromBmFont(pageTexture, fntText)` (AngelCode BMFont text format, with kerning), `Load.BitmapFont(key, png, fnt)`, `TextStyle.Font`; word wrap now measures real glyph widths.
- **Animated tiles:** engine `Tilemap.AddTileAnimation`, Phaser `TilemapLayer.SetTileAnimation(tileIndex, frames, fps)`.

## v0.0.9-alpha
- **Multiple cameras:** `Cameras.Add(x, y, w, h)` for minimaps and split screen, `camera.Ignore(obj)`, `Cameras.Get/Remove`; engine `Camera.ViewportRect`, per-camera `RenderFrame`s (`RenderSystem.ExtraFrames`), scissored viewports in the GL backend, layer culling for tilemaps/text/particles/shapes.

## v0.0.8-alpha
- `aphelion publish`: self-contained, single-file builds for win/linux/macOS (`--rid`, `--out`, `--no-single-file`), includes `assets/` and native libraries; `docs/Publishing.md`.
- `aphelion new` projects include an `assets/` folder that is copied to the build/publish output.

## v0.0.7-alpha
- Drag and drop (`SetDraggable`, `Drag/DragStart/DragEnd` on objects and on `Input`), `Add.Zone` hit areas.
- Text styling: stroke/outline, drop shadow, per-line alignment, word wrap (`TextStyle`, `SetStroke/SetShadow/SetAlign/SetWordWrapWidth`); engine `TextRenderer` supports the same.
- `Time.Paused`, particle presets (`ParticlePresets.Fire/Smoke/Explosion/Sparkle/Confetti`) with an automatic soft particle texture (`Add.Particles(x, y)` with no texture).
- New sample `samples/BreakoutSample`: two scenes at once (HUD over the game), Registry change events, colliders with callbacks, particles, tweens, camera shake/flash, generated sound.
- Fix: the Phaser camera uses the game's aspect ratio from the first frame (pointer coordinates were off for one frame at startup).

## v0.0.6-alpha
Phaser-layer completeness.
- `Container` (container-relative children), `Graphics` (rectangles, circles, lines, `GenerateTexture`), `TilemapLayer` (`Add.Tilemap`, `SetCollision`, `PutTileAt`, tile/world conversion, arcade collisions).
- Texture atlases: `Load.Atlas`, `Textures.AddAtlas` (TexturePacker JSON hash/array), sprites by frame name, `Anims.GenerateFrameNames`.
- `Scene.Transition(key, ms)`; arcade physics debug drawing (`ArcadeOptions.Debug`).
- Engine: `ShapeBatch` (rect/disc batch renderer), `Tilemap.SetFromIds`; game-object X/Y are container-relative when parented.

## v0.0.5-alpha
Focus: **Phaser-style API** (the product vision: "Phaser for C#, with Unity components underneath, no editor"), plus physics, UI and rendering additions.

**Phaser-style layer (`Aphelion.Scenes`)**
- `PhaserGame` + `GameOptions` (size, background, pixel art, arcade gravity, scene list); `GameScene` with `Init/Preload/Create/Update(time, delta)`.
- Plugins on every scene: `Add`, `Load`, `Physics` (arcade), `Input` (keyboard/cursor keys/pointer/gamepad/interactive objects), `Cameras` (follow, bounds, zoom, shake, fade, flash), `Tweens` (`TweenConfig`), `Time` (delayed calls, timer events), `Anims` (frame-number animations), `Sound`, `Scene` (start/launch/stop/pause/sleep/wake/restart/switch), `Registry`/`Data`, `Events`, `Textures`/`Cache`.
- Game objects with Phaser conventions (pixels, top-left origin, +Y down, clockwise angles): `Sprite` (image+sprite), `Text`, `Rectangle`, `Circle`, `TileSprite`, `ParticleEmitter`, `Group` (+ static/physics groups, pooling via `Get`), fluent `SetX(...)` API.
- Arcade physics: `Physics.Add.Sprite/StaticSprite/Group/StaticGroup/Existing`, `Collider`/`Overlap` registration with callbacks (typed overloads), `Body` with velocity/bounce/drag/gravity/immovable/world bounds/`Touching`/`Blocked`/`OnFloor`.
- Multiple concurrent scenes (e.g. HUD over game); `Game.Scenes`, `AddScene/RemoveScene`, `Scene.Paused/Visible`, `IRenderBackend.Present()`.
- `aphelion new` now scaffolds a Phaser-style project; `samples/PhaserStyleSample` is a port of Phaser's first-game tutorial.
- `docs/Phaser-Guide.md`: full cheat sheet.

**Also in this release**
- Physics: rotating `Rigidbody2D` (contact torque, `FreezeRotation`, inertia), `DistanceJoint2D` (rod/rope/spring), `HingeJoint2D` (pin + motor).
- GUI: `BeginRow/EndRow` layouts, `TextField`, `ImageAt`, typed-character input.
- Post-processing: `Camera.PostEffects` with `PostFx` (Vignette, Bloom, Pixelate, Scanlines, ColorAdjust, Fade, Grayscale, Sepia) and render-target plumbing in the GL backend.
- Engine hooks: per-object sprite pivot, per-body extra gravity, collision pair rules, `PhysicsWorld2D.Paused`, `ParticleSystem` fan emitter, `GameConfig`/`IConfiguresGame` for window size.

## v0.0.4-alpha
Focus: the gameplay toolkit (things every game ends up writing by hand).

**New**
- **Coroutines**: `StartCoroutine(IEnumerator)` on any component or scene; `yield return null / WaitForSeconds / WaitForFrames / WaitUntil / WaitWhile / another Coroutine / nested IEnumerator`; auto-stop when the owner is destroyed; runs on scaled game time.
- **Input actions**: `InputMap` with rebindable `Action` (keys, mouse, gamepad buttons) and `Axis` (key pairs + gamepad stick); **gamepad support** (buttons, sticks, triggers, deadzone) via the window backend; `Input.Axis()` now includes d-pad and left stick.
- **TimeScale / pause**: `Game.TimeScale` scales physics, updates, tweens and coroutines; UI and rendering keep running at 0. `GameTime.UnscaledDeltaTime`.
- **Utilities**: `ObjectPool<T>`, `EntityPool`, seedable `Rng` (ranges, chance, pick, shuffle, circle/sphere sampling), enum `StateMachine<T>`, `PrefabLibrary` (code-defined entity factories).
- **Window**: `GameConfig.Fullscreen/Resizable/AllowFullscreenToggle`, F11 toggles fullscreen, `GlWindowBackend.Fullscreen`.
- **Camera**: `ScreenToWorld` / `WorldToScreen` (orthographic) for mouse picking.
- Platformer sample: `InputMap` with gamepad, respawn flash coroutine, pause (P / checkbox).
- `docs/Gameplay.md`.

## v0.0.3-alpha
Focus: audio, UI, and a faster edit loop.

**New**
- **Audio** (`Aphelion.Audio`): `AudioClip` (WAV read/write, mono/stereo, 8/16/24/32-bit + float), `AudioSource`, `AudioListener`, `AudioSystem`, groups + master volume (`Sound`), `Sound.PlayOneShot`, pluggable `IAudioBackend`, `NullAudioBackend`, and an **OpenAL Soft backend** in `Aphelion.Window` (3D positional, looping, pitch, pause). `Sfx` generates sounds in code (coin, jump, hit, click, explosion, power-up, custom tones) so prototypes have audio with no files.
- **Immediate-mode GUI** (`Aphelion.UI`): `Gui` with `Label`, `Button`, `Checkbox`, `Slider`, `Panel`, `Box`, `Text`; implement `IGuiPainter` on any component. `PointerOverUi` lets gameplay ignore clicks that hit UI.
- **State-preserving hot reload**: `[Persist]` fields/properties and the `PersistTransform` component survive `aphelion dev` reloads (JSON-carried, matched by entity/component name).
- `TextureAtlas.Pack` (shelf packer with padding), `BitmapFont.FromSheet` (custom monospace PNG fonts, `TextRenderer.Font`), `SaveData` (JSON key/value saves in the user's AppData).
- Platformer sample now has sound effects, a GUI panel (restart + volume slider) and mid-jump hot reload.

**Changed**
- `IRenderBackend.ViewportSize` (logical window size): camera aspect, GUI layout and overlay now follow window resizes and HiDPI scaling correctly.
- `Game.CreateDefaultScene` also registers `AudioSystem` and `GuiSystem`.
- `Texture2D.MarkChanged()` for direct pixel edits.

## v0.0.2-alpha
Focus: make the framework genre-neutral and complete the everyday 2D toolkit. (Isometric support is unchanged but now documented as an optional module.)

**New**
- `PngCodec` / `Texture2D.FromPng/Load/ToPng/SavePng`: dependency-free PNG reader (all color types, 1-16 bit, non-interlaced) and RGBA8 writer.
- `Assets` loader (`Root`, `Texture`, `SpriteSheet`, `ReadText`) with change detection; `aphelion dev` reloads on `.png/.json/.txt/.glsl/.tmj/.csv` changes.
- `Tilemap` + `TileSet`: orthogonal tile grids, view-culled drawing, text-row level loading, `GenerateCollider()` that merges runs of solid tiles into a `CompositeCollider2D`.
- `Animator2D` + `SpriteClip`: sprite-sheet animation with loop/one-shot and `ClipFinished`.
- `CameraFollow2D`: smoothing, world limits, shake, `Snap()`.
- `TweenSystem` / `Tween` / `Easing` (11 curves) with `MoveTo`, `ScaleTo`, `FadeTo`, `After(seconds, action)`, repeat/yoyo/delay.
- Text: built-in 5x7 `BitmapFont`, world-space `TextRenderer`, screen-space `DebugOverlay` (FPS, HUD lines).
- Dev mode: compile errors, `Load()` errors and runtime errors are drawn **inside the window**; "RELOADED #n" toast.
- `PlatformerSample` (tilemap, gravity physics, coyote time, coins as triggers, animation, camera follow, tweens, text).
- `docs/Examples.md`, `docs/Toolkit2D.md`.

**Changed**
- `RenderFrame.Overlay` (pixel-space sprites) drawn by the GL backend after the world.
- `aphelion new` no longer takes a template argument.
- Docs/README reposition Aphelion as genre-neutral; `Iso2D` documented as optional.

## v0.0.1-alpha
First public alpha.

**Runtime**: Entity/Component, Transform hierarchy (right-handed, Y up, forward -Z), Scene + scene systems, fixed-timestep `Game` loop, headless `NullRenderBackend`, `Input`, logging.
**Dev mode**: `aphelion dev` (file watcher, background `dotnet build`, collectible assembly swap, compile/runtime errors keep the old version running), `aphelion new`.
**Window**: Silk.NET + OpenGL 3.3 backend (sprites with batching, lit/unlit meshes, textures, keyboard/mouse).
**2D**: isometric projection, IsoGrid, A*, IsoAgent, IsoObject depth sorting; Physics2D (GJK/EPA) with Circle/Box/Capsule/Polygon/Edge/Composite colliders, Rigidbody2D, triggers, overlap + raycast queries, CharacterController2D.
**3D**: Physics3D (GJK/EPA) with Sphere/Box/Capsule/Cylinder/Cone/Prism/ConvexHull/Mesh/Terrain colliders, Rigidbody3D, ConstantForce3D, layer matrix, raycast + overlap queries, CharacterController3D.
**Rendering**: Mesh primitives, Texture2D, Sprite, Material, ShaderProgram, built-in Unlit/Lit/Sprite shaders, code-only ShaderGraph, Camera, Light (4 types), LodGroup, LightProbeGroup (SH L2), ReflectionProbe, ParticleSystem.
**Baking**: LightBaker (probes, per-vertex lighting, reflection cubemaps) on top of the ray tracer.
**Ray tracing**: native C++ BVH (`aphelion_rt`, binned SAH, multithreaded batches) + managed fallback.
