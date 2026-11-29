# Architecture

```
Game ── Scene ── Entity ── Component*
 │        └── ISceneSystem* (PhysicsWorld3D, PhysicsWorld2D, RenderSystem)
 └── IRenderBackend (Null | GlWindowBackend)
```

**Frame order** (`Game.Step`): `PumpEvents` → fixed steps (`Component.FixedUpdate` for all, then each system's `FixedUpdate`, i.e. physics) → `OnUpdate` → `Component.Update` → systems' `Update` (RenderSystem builds the `RenderFrame`) → `LateUpdate` → deferred entity destruction → `Renderer.Render(frame)`.

**Entity/Component.** Components are plain classes; `AddComponent<T>()`, `GetComponent<T>()` (interfaces allowed), `GetComponentInChildren<T>()`. Destruction is deferred to the end of the frame. `Transform` is part of every entity (not a component); it caches its world matrix and exposes `Version` for cache invalidation.

**Systems.** `ISceneSystem` has `Order`, `FixedUpdate`, `Update`. Components find their system with `Scene.GetSystem<T>()` in `OnAttach` (that is how colliders register with physics).

**Backends.** `IRenderBackend` is pull-based: `Initialize`, `PumpEvents`, `Render(RenderFrame)`, `Shutdown`. `RenderFrame` is a backend-neutral snapshot (camera matrices, mesh items with material + baked/probe ambient SH, depth-sorted sprites, lights, reflection probes). New backends (Vulkan, WebGL via Blazor, headless image dumper) only implement this interface.

**Assemblies.** `Aphelion.Core` has no native or windowing dependency. `Aphelion.Window` adds Silk.NET. The C++ ray tracer is loaded lazily through P/Invoke with a managed fallback.

**Threading.** Single-threaded gameplay/physics. `NativeRayTracer.RaycastBatch` is multithreaded internally. Physics solvers (`GjkEpa*`) hold scratch buffers and are not thread-safe.
