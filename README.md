# Aphelion Core

**v0.0.10-alpha** · **Phaser for C#**: a code-only game framework with a Phaser-style scene API on top of Unity-style components. No editor, no scene files: everything is code.
Write `Preload / Create / Update`, use `Add`, `Physics`, `Input`, `Tweens`, `Anims`, `Cameras` like `this.add`, `this.physics`…; drop down to entities, components, shaders, 3D and a native ray tracer when you need more.

Aphelion is **genre-neutral**: platformers, top-down games, management/builder games, puzzle games, 3D prototypes. Genre-specific helpers (like the isometric toolkit) are optional modules you can ignore. See [docs/Examples.md](docs/Examples.md).

```
aphelion dev samples/CafeSample     # opens a window; edit code, press save, the window updates
```

## What is in v0.0.10

| Area | Status |
|---|---|
| **Phaser-style layer** (`Aphelion.Scenes`): `GameScene`, `PhaserGame`, `Add`/`Load`/`Physics`/`Input`/`Cameras`/`Tweens`/`Time`/`Anims`/`Sound`/`Scene`, groups, containers, graphics, tilemap layers, atlases, arcade physics, multi-scene (HUD overlays), transitions | ✅ (0.0.5–0.0.7) |
| Entity/Component runtime, transform hierarchy, scenes, fixed-timestep loop | ✅ |
| **Dev mode**: window + hot reload on save, in-window error overlay, asset hot reload (`aphelion dev`) | ✅ (needs a real machine to run, see Known Issues) |
| OpenGL 3.3 window backend: sprites, lit/unlit meshes, input | ✅ first version |
| **Tilemaps** (orthogonal) with auto-merged colliders, **sprite animation**, **camera follow + shake**, **tweens/timers**, **bitmap text**, **PNG loading**, asset loader | ✅ new in 0.0.2 |
| Optional genre module: isometric toolkit (projection, grid, A*, agents, depth sorting) | ✅ |
| 2D physics: Circle, Box, Capsule, Polygon, Edge, Composite colliders, Rigidbody2D, triggers, queries, character controller | ✅ |
| 3D physics: Sphere, Box, Capsule, Cylinder, Cone, Prism, ConvexHull, Mesh, Terrain colliders, Rigidbody, character controller, raycasts | ✅ |
| Rendering data: Mesh, Material, Shader (GLSL), Texture, Sprite, Camera | ✅ |
| Code-only **ShaderGraph** (nodes compile to GLSL) | ✅ |
| Lights: Directional, Point, Spot, Area (baked) | ✅ data + shader; shadows pending |
| LOD groups, Light Probes (SH L2), Reflection Probes, **light baking** (probes, vertex, cubemaps) | ✅ |
| **Ray tracing**: C++ BVH library (`native/aphelion_rt`) + managed C# fallback | ✅ |
| CPU particle system | ✅ |
| **Audio** (OpenAL, 3D positional, procedural SFX), **immediate-mode GUI**, **state-preserving hot reload**, texture atlas packer, custom bitmap fonts, SaveData | ✅ new in 0.0.3 |
| **Gameplay toolkit**: coroutines, input actions + gamepad, time scale/pause, pools, RNG, state machine, prefab library, fullscreen | ✅ new in 0.0.4 |
| Joints, render textures/post-processing, shadows, networking | ⏳ see `docs/Roadmap.md` |

## Quick start

Requirements: .NET 8 SDK. Optional: `g++`/`clang++` or CMake for the native ray tracer.

```bash
./aphelion dev samples/PhaserStyleSample  # Windows: aphelion.cmd dev samples\PhaserStyleSample
./aphelion new MyGame                  # scaffold a new game next to your current folder
cd MyGame && ../aphelion dev
```

Then edit `MyGameGame.cs`, save, and watch the window change. Full guide: [docs/Getting-Started.md](docs/Getting-Started.md), [docs/Dev-Mode.md](docs/Dev-Mode.md).

## Minimal game (Phaser style)

```csharp
public sealed class MyGame : PhaserGame
{
    public MyGame() : base(new GameOptions { Width = 800, Height = 600, Scenes = { new PlayScene() } }) { }
}

public sealed class PlayScene : GameScene
{
    Sprite hero = null!;
    public PlayScene() : base("Play") { }
    public override void Preload() => Load.Image("hero", "assets/hero.png");
    public override void Create()  => hero = Add.Image(400, 300, "hero");
    public override void Update(float time, float delta) => hero.Angle += 0.1f * delta;
}
```
See [docs/Phaser-Guide.md](docs/Phaser-Guide.md) for the full Phaser → Aphelion cheat sheet. The Unity-style component API underneath: (Phaser style)

```csharp
public sealed class MyGame : IGameModule
{
    public void Load(GameContext ctx)
    {
        var cam = ctx.Scene.CreateEntity("Camera", new Vector3(0, 0, 10)).AddComponent<Camera>();
        cam.OrthographicSize = 5;

        var hero = ctx.Scene.CreateEntity("Hero");
        hero.AddComponent<SpriteRenderer>().Sprite = new Sprite(Texture2D.Checkerboard());
        hero.AddComponent<Spinner>();
    }
    public void Unload() { }
}

public sealed class Spinner : Component
{
    float _t;
    protected override void Update(float dt)          // note: "protected override" in your own code
    {
        _t += dt;
        Transform.LocalRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, _t);
    }
}
```

## Repository layout

```
src/Aphelion.Core        engine (no windowing dependency, runs headless)
src/Aphelion.Window      Silk.NET window + OpenGL backend
tools/Aphelion.Cli       the `aphelion` command (dev, new)
native/aphelion_rt       C++ ray tracer (BVH, threads), C ABI
samples/BreakoutSample     Phaser-style Breakout: HUD scene over game, particles, tweens, sound
samples/PhaserStyleSample  port of Phaser's "first game" tutorial (Phaser-style API)
samples/PlatformerSample platformer: tilemap, physics, animation, camera, tweens, text
samples/CafeSample       isometric management-style demo (optional iso module)
tests/                   xunit tests
docs/                    documentation
```

## Documentation

[**Phaser Guide**](docs/Phaser-Guide.md) · [Getting Started](docs/Getting-Started.md) · [Examples & Genres](docs/Examples.md) · [2D Toolkit](docs/Toolkit2D.md) · [Gameplay Toolkit](docs/Gameplay.md) · [Audio](docs/Audio.md) · [GUI](docs/Gui.md) · [Dev Mode](docs/Dev-Mode.md) · [Publishing](docs/Publishing.md) · [Architecture](docs/Architecture.md) · [Isometric 2D](docs/Isometric2D.md) · [Physics](docs/Physics.md) · [Rendering](docs/Rendering.md) · [ShaderGraph](docs/ShaderGraph.md) · [Lighting & Baking](docs/Lighting-and-Baking.md) · [Ray Tracing](docs/RayTracing.md) · [Unity Parity](docs/Unity-Parity.md) · [Roadmap](docs/Roadmap.md) · [Known Issues](docs/Known-Issues.md) · [Changelog](CHANGELOG.md)
