# 2D Toolkit (v0.0.3)

## Images and assets
```csharp
Assets.Root = "path";                         // automatic: app folder, or your project folder under `aphelion dev`
Texture2D tex = Assets.Texture("hero.png");   // cached, reloaded if the file changes (point filtering by default)
List<Sprite> frames = Assets.SpriteSheet("hero.png", 16, 16, pixelsPerUnit: 16);
tex.SavePng("out.png");                       // handy for exporting generated art
```
`PngCodec` reads all PNG color types (gray, RGB, palette + tRNS, gray-alpha, RGBA; 1–16 bit; non-interlaced) and writes RGBA8. Put art next to your `.csproj` (set `CopyToOutputDirectory` for release builds). Under `aphelion dev`, editing a `.png` triggers a reload so art changes appear immediately.

## Tilemaps
```csharp
var map = entity.AddComponent<Tilemap>();
map.TileSet = new TileSet(texture, tileW: 16, tileH: 16, pixelsPerUnit: 16);   // tile id n = n-th tile, 0 = empty
map.Resize(100, 40); map.Set(x, y, 3);
map.SetFromRows(new[] { "..##", "####" }, new Dictionary<char,int>{ ['#']=1 });  // row 0 = TOP
map.SolidTiles.Add(1);
map.GenerateCollider();                                  // CompositeCollider2D, merged runs
var (cx, cy) = map.WorldToCell(mouseWorld);  Vector2 p = map.CellCenterToWorld(cx, cy);
```
Cell (0,0) is bottom-left, Y up; the entity position is the map origin. Only visible tiles (orthographic camera) are drawn. Layer: `SortingLayer` (default −10 = behind sprites).

## Sprite animation
```csharp
var anim = entity.AddComponent<Animator2D>();        // needs a SpriteRenderer on the same entity
anim.Add(new SpriteClip("run", frames.GetRange(4, 4), fps: 12));
anim.Add(new SpriteClip("jump", new[]{ frames[8] }, loop: false));
anim.Play("run");  anim.ClipFinished += name => ...;
```
`Play` of the already-playing clip is a no-op, so you can call it every frame from a state check.

## Camera
`CameraFollow2D { Target, Offset, Smoothing, Limits }`, `Shake(duration, magnitude)`, `Snap()`. `Camera.SetPixelsPerUnit(ppu, viewportHeight)` for crisp pixel art (use a multiple of your sprite PPU for integer zoom, e.g. 48 for 16 px tiles = 3×).

## Tweens and timers
```csharp
transform.MoveTo(target, 0.4f, Ease.BackOut);
spriteRenderer.FadeTo(0f, 0.3f).OnComplete(() => entity.Destroy());
scene.Tweens().After(2f, () => SpawnWave());
scene.Tweens().Float(0, 1, 0.5f, v => bar.Fill = v, Ease.QuadInOut).SetRepeat(-1, yoyo: true);
```
Eases: Linear, Quad/Cubic In/Out/InOut, SineInOut, BackOut, BounceOut, ElasticOut. Tweens belong to the scene and vanish on hot reload.

## Text
`TextRenderer` (world space: `Text`, `Color`, `Scale` in world units per font pixel, `Align`) and `DebugOverlay` (screen space):
```csharp
DebugOverlay.ShowFps = true;
DebugOverlay.Set("score", $"SCORE {score}", x: 12, y: 12, scale: 3, color: Color.Yellow);
```
The built-in 5×7 font has A–Z (lowercase shown as uppercase), 0–9 and common punctuation. `BitmapFont.Measure(text)` returns pixel size. A full UI system and TTF/SDF fonts come later.

## Texture atlases, custom fonts, saves
```csharp
var atlas = TextureAtlas.Pack(new[] { ("hero", heroTex), ("coin", coinTex) }, maxSize: 1024, padding: 1, pixelsPerUnit: 16);
spriteRenderer.Sprite = atlas["hero"];                       // one texture => fewer draw calls

var font = BitmapFont.FromSheet(Assets.Texture("font.png"), cellWidth: 8, cellHeight: 12, firstChar: ' ');
textRenderer.Font = font;                                    // any monospace sheet, row-major from firstChar

SaveData.GameName = "MyGame";
SaveData.Set("highscore", 4200); int hs = SaveData.Get("highscore", 0);   // JSON in %AppData%/AphelionGames/MyGame/save.json
```

## Isometric (optional)
See [Isometric2D.md](Isometric2D.md). It is independent of the modules above and can be ignored entirely.
