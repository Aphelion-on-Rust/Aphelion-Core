# Physics

Two independent worlds are added by `Game.CreateDefaultScene`: `PhysicsWorld3D` and `PhysicsWorld2D`. Both step at the fixed rate (default 60 Hz).

## Narrowphase
Every collider is made of convex *parts* described by a **support function**. `GjkEpa3D` / `GjkEpa2D` (GJK for overlap, EPA for depth/normal/contact point) handle every pair of shapes, so all combinations work with no special cases. Concave things are compounds of convex parts (mesh = triangles, edge = segments, composite = polygons).

## 3D colliders (`Aphelion.Physics`)
| Component | Notes |
|---|---|
| `SphereCollider` | `Radius` |
| `BoxCollider` | `Size` (full size) |
| `CapsuleCollider` | `Radius`, `Height` (total) |
| `CylinderCollider`, `ConeCollider` | `Radius`, `Height` |
| `PrismCollider` | `PrismShape.Regular(sides, r, halfH)` (triangular, hexagonal…) or any convex polygon |
| `ConvexHullCollider` | `SetPoints(...)` |
| `MeshCollider` | `SetMesh` / `SetTriangles`; **static** level geometry, brute-force over triangles (no BVH yet, keep to a few thousand) |
| `TerrainCollider` | `SetHeights(float[,], cellSize, heightScale)` |

Only **uniform** scale is supported (largest axis is used).

## 2D colliders (`Aphelion.Physics2D`)
`CircleCollider2D`, `BoxCollider2D`, `CapsuleCollider2D`, `PolygonCollider2D` (convex), `EdgeCollider2D` (polyline), `CompositeCollider2D` (several convex polygons / boxes). `PhysicsWorld2D.Gravity` defaults to zero (top-down/iso); set `(0,-9.81)` for platformers.

## Bodies
`Rigidbody3D` / `Rigidbody2D`: `Mass`, `Velocity`, `Drag`, `IsKinematic`, `UseGravity`/`GravityScale`, `AddForce(ForceMode)`. Kinematic bodies derive their velocity from movement so they push dynamic bodies. A collider needs a body on **either** side to participate; two static colliders never collide.
Materials: `PhysicsMaterial { Friction, Restitution }` (friction = geometric mean, restitution = max).
**Limitation (alpha):** contacts apply linear impulses only (no contact torque), no sleeping, no joints, no continuous collision detection (fast thin objects can tunnel).

## Events
`CollisionEnter/Stay/Exit(Collision3D|2D)` and `TriggerEnter/Stay/Exit(other)` on each collider. Set `IsTrigger` for sensors.

## Queries
```csharp
var w = scene.GetSystem<PhysicsWorld3D>()!;
w.Raycast(new Ray3(origin, dir), 100, out RaycastHit3D hit);
w.OverlapSphere(c, r, list); w.OverlapBox(c, half, rot, list);
var w2 = scene.GetSystem<PhysicsWorld2D>()!;
w2.Raycast(origin, dir, 20, out var hit2); w2.OverlapCircle(...); w2.OverlapPoint(...);
```
Ray casts are analytic for spheres/circles/boxes and triangle-based (tessellated) for round shapes, so capsule/cylinder/cone hits are approximate to the tessellation. Convex hulls are not ray-castable yet.

## Layers
`entity.Layer` (0–31). `world.SetLayerCollision(a, b, false)` disables a pair. Queries take a layer mask.

## Character controllers
`CharacterController3D.Move(delta)` – capsule, collide-and-depenetrate, returns `CollisionFlags` (`Below` = grounded). You apply gravity yourself. `CharacterController2D.Move(delta)` – circle, for top-down/iso characters.
