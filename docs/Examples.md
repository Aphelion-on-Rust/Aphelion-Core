# What can you build with Aphelion?

Aphelion is a general framework. It does not assume a genre; you assemble the parts you need. The table shows typical games and the modules they use. Screenshots of cafe/store builders, platformers etc. are *examples of what the framework can make*, not built-in game types.

| Game type | Modules you would use | Sample |
|---|---|---|
| **Platformer / metroidvania** | `Tilemap` (+`GenerateCollider`), `Rigidbody2D` + gravity, `CapsuleCollider2D`, `Animator2D`, `CameraFollow2D`, triggers for pickups, tweens | `samples/PlatformerSample` |
| **Top-down action / RPG** | `Tilemap`, `CharacterController2D`, `Physics2D` queries (`OverlapCircle`, `Raycast`), `Animator2D`, `ParticleSystem` | – |
| **Management / builder / tycoon** (cafes, stores, farms, cities) | `Iso2D` *or* `Tilemap` for the grid, A* (`Aphelion.Iso2D.AStar` works on any `IsoGrid`), agents, placement, tweens, `TextRenderer`/UI | `samples/CafeSample` (isometric) |
| **Puzzle / card / board** | `SpriteRenderer`, `Tween`/`After`, `Input` picking via `PhysicsWorld2D.OverlapPoint`, text | – |
| **Shoot-'em-up / arcade** | `Rigidbody2D`, triggers, `ParticleSystem`, `CameraFollow2D.Shake` | – |
| **3D prototype / walking sim** | `MeshRenderer`, `Material`/`ShaderGraph`, `Light`, probes + baking, `CharacterController3D`, `PhysicsWorld3D` | – |
| **Procedural / simulation** | headless `Game` (no window), `Scene`, ray tracer, physics | tests |

## Recipe: platformer core loop
```csharp
scene.GetSystem<PhysicsWorld2D>()!.Gravity = new Vector2(0, -32);
var map = mapEntity.AddComponent<Tilemap>();
map.TileSet = new TileSet(Assets.Texture("tiles.png"), 16, 16, 16);
map.SetFromRows(levelRows, legend); map.SolidTiles.Add(1); map.GenerateCollider();

var player = scene.CreateEntity("Player");
player.AddComponent<SpriteRenderer>(); player.AddComponent<Animator2D>();
player.AddComponent<CapsuleCollider2D>(); player.AddComponent<Rigidbody2D>();
camera.AddComponent<CameraFollow2D>().Target = player.Transform;
```
## Recipe: grid-based management game
Use `IsoMap`/`IsoGrid` (isometric) or your own grid with `Tilemap`; place objects with `Grid.Place`, route characters with `AStar.FindPath`, drive behaviour with small state-machine components (see `Customer` in the cafe sample) and animate with tweens.
## Recipe: no window (simulation, tests, servers)
`new Game(new GameConfig { MaxFrames = 600, FixedFrameDeltaOverride = 1f/60 }).Run()` uses the headless backend.
