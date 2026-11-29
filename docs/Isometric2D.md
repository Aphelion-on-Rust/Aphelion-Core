# Isometric 2D (`Aphelion.Iso2D`)

Built for café / store / mall-builder style games (2:1 diamond tiles).

## Projection
`IsoProjection(tileWidth=2, tileHeight=1)` (world units; with 32 px per unit that is a 64×32 px tile).
- `GridToWorld2D(gx, gy, gz)` → world XY (Y up). `GridToWorld` also returns a depth key in Z.
- `WorldToGrid(world)` / `WorldToCell(world)` for mouse picking.
- Grid (0,0) is the top corner of the diamond; +gx goes down-right, +gy down-left.

## Depth sorting
Depth key = `(gx + gy) * 0.01 + gz * 0.001`. `RenderSystem` sorts sprites by `(SortingLayer, OrderInLayer, Z)`. Put floors in a lower `SortingLayer`, props/characters in the same layer so they interleave correctly. Multi-cell objects use their **front-most** cell for depth. For overlays (e.g. a machine on a counter) use `OrderInLayer`.

## Grid, placement, pathfinding
```csharp
var map = entity.AddComponent<IsoMap>();     // owns IsoGrid + projection
map.Resize(14, 12);
var table = map.Spawn("Table", 4, 6, 1, 1, sprite);   // null if blocked
map.Grid.Place / Move / Remove / CanPlace
var path = AStar.FindPath(map.Grid, start, goal, diagonals: true); // no corner cutting
```
`IsoAgent.MoveTo(x, y)` walks the A* path at `Speed` cells/s and raises `Arrived`. `IsoObject` keeps the entity positioned from its grid coordinates every frame.

## Sprites
`Sprite.Pivot` is normalized, Y up. Use pivot (0.5, 0) for characters (feet), and the center of the ground footprint for blocks (see `samples/CafeSample/ProcArt.cs`). `Sprite.SliceGrid` cuts sprite sheets.

## Camera
`camera.SetPixelsPerUnit(32, viewportHeight)` gives pixel-perfect scaling. Use `Camera.ViewportPointToRay` + `WorldToCell` for picking (see `CafeGame.PickCell`).
