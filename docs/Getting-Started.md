# Getting Started

> Coming from Phaser? Start with **[Phaser-Guide.md](Phaser-Guide.md)**. This page covers the underlying Unity-style component API (`IGameModule`, entities, components) which the Phaser layer is built on.

## Install
1. Install the **.NET 8 SDK**.
2. Clone/unzip Aphelion Core.
3. (Optional, recommended) build the native ray tracer: `cd native/aphelion_rt && ./build.sh` (needs g++/clang++), or use CMake: `cmake -S native/aphelion_rt -B build && cmake --build build`.
   Without it everything still works; ray tracing falls back to the slower managed implementation.
4. Run a sample: `./aphelion dev samples/PhaserStyleSample` (Phaser tutorial port) or `samples/PlatformerSample` (or `samples/CafeSample` for the isometric demo).

## Your first game
```bash
./aphelion new MyGame
cd MyGame
../aphelion dev
```
A game is a class implementing `IGameModule`:

```csharp
public sealed class MyGame : IGameModule
{
    public void Load(GameContext ctx)   // build the scene here; called again on every hot reload
    {
        var scene = ctx.Scene;
        ...
    }
    public void Unload() { }            // release static state / events (the scene is destroyed for you)
}
```

Behaviour lives in **components**:

```csharp
public sealed class Mover : Component
{
    public float Speed = 3;
    protected override void Update(float dt)
        => Transform.Translate(new Vector3(Input.Axis() * Speed * dt, 0));
}
```
Override signature rule: inside Aphelion.Core use `protected internal override`; in your own projects use **`protected override`**.
Lifecycle: `OnAttach → OnStart → (FixedUpdate)* → Update → LateUpdate → OnDestroy`.

## Running without dev mode
`dotnet run` in your game project calls `AphelionApp.Run(new MyGame())` (template does this) and opens the window once.

## Headless / tests
`new Game(new GameConfig { MaxFrames = 100, FixedFrameDeltaOverride = 1f/60 })` uses the `NullRenderBackend`; call `game.Run()` or `game.Step(dt)`. All simulation (physics, pathfinding, baking) works without a window.

## Conventions
Right-handed, Y up, camera/entity forward = -Z. 2D uses X right, Y up; Z is a depth/sort key. Matrices follow System.Numerics (row vectors, `v * M`). Angles: radians in code except `Camera.FieldOfView`, `Light.SpotAngle` and `SlopeLimitDegrees` (degrees, named accordingly).
