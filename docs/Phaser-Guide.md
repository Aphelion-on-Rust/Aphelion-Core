# Phaser-style API guide

Aphelion has two layers that you can mix freely:

1. **The Phaser-style layer** (`Aphelion.Scenes`): scenes with `Preload / Create / Update`, `this.add`, `this.physics`, `this.input`, `this.tweens`, `this.anims`, `this.cameras`, `this.time`, `this.sound`, groups, arcade physics. Pixels, origin top-left, **+Y down**, angles clockwise, times in **milliseconds**, exactly like Phaser.
2. **The component layer** (Unity-style entities, components, systems). Every Phaser-style object wraps an engine `Entity`, so `sprite.Entity.AddComponent<MyComponent>()` works, and a `GameScene` exposes its engine scene as `World`.

There is no editor: scenes are code.

## A whole game
```csharp
using System.Numerics;
using Aphelion.Scenes;

public sealed class MyGame : PhaserGame                       // new Phaser.Game(config)
{
    public MyGame() : base(new GameOptions
    {
        Title = "My game", Width = 800, Height = 600, BackgroundColor = "#1d2330",
        Physics = new ArcadeOptions { Gravity = new Vector2(0, 300) },
        Scenes = { new PlayScene() }
    }) { }
}

public sealed class PlayScene : GameScene                      // class PlayScene extends Phaser.Scene
{
    Sprite player = null!; CursorKeys cursors = null!;
    public PlayScene() : base("Play") { }

    public override void Preload() { Load.Image("sky", "assets/sky.png"); Load.SpriteSheet("dude", "assets/dude.png", 32, 48); }
    public override void Create()  { Add.Image(400, 300, "sky"); player = Physics.Add.Sprite(100, 450, "dude"); cursors = Input.Keyboard.CreateCursorKeys(); }
    public override void Update(float time, float delta) { if (cursors.Left.IsDown) player.SetVelocityX(-160); }
}
```
Run: `AphelionApp.Run(new MyGame())` or `aphelion dev <project>` (hot reload restarts your scenes on every save; compile errors show in the window and the old version keeps running).

## Cheat sheet: Phaser (JS) → Aphelion (C#)
| Phaser | Aphelion |
|---|---|
| `this.load.image('k','a.png')` | `Load.Image("k", "a.png")` (also `SpriteSheet`, `Audio` (WAV), `Text`, `Json`, `SetPath`) |
| `this.textures.generate/addCanvas` | `Textures.Generate("k", w, h, (x, y) => color)` / `Textures.Add("k", texture2D)` |
| `this.add.image(x,y,'k')` / `.sprite` | `Add.Image(x, y, "k")` / `Add.Sprite(...)` (same class `Sprite`) |
| `this.add.text(x,y,'hi',{fontSize:'32px',fill:'#000'})` | `Add.Text(x, y, "hi", new TextStyle { FontSize = 32, Color = "#000" })` |
| `this.add.rectangle / circle / tileSprite / group / particles` | `Add.Rectangle / Circle / TileSprite / Group / Particles` |
| `this.add.container(x, y, [a, b])` | `Add.Container(x, y, a, b)` (children are container-relative; `Add/Remove`, `SetSize`) |
| `this.add.graphics()` + `fillStyle / fillRect / lineStyle / lineBetween / generateTexture` | `Add.Graphics()` with the same methods in PascalCase (`FillStyle(0xff0000).FillRect(...)`, `GenerateTexture("key", w, h)`) |
| `this.load.atlas('k','a.png','a.json')`, `add.sprite(x,y,'k','frameName')` | `Load.Atlas("k", "a.png", "a.json")`, `Add.Sprite(x, y, "k", "frameName")` (TexturePacker JSON, hash or array) |
| `anims.generateFrameNames('k',{prefix:'run_',start:1,end:6})` | `Anims.GenerateFrameNames("k", "run_", 1, 6)` |
| `map.createLayer(0, tileset, 0, 0)` + `layer.setCollision([0,1])` | `Add.Tilemap(x, y, "tiles", 16, 16, data)` + `layer.SetCollision(0, 1)`; then `Physics.Add.Collider(player, layer)`; `GetTileAt / PutTileAt / WorldToTileX` |
| `this.add.zone(x,y,w,h)` | `Add.Zone(x, y, w, h)` (interactive hit area; give it a static body for overlap triggers) |
| `obj.setInteractive({draggable:true})` + `input.on('drag', …)` | `obj.SetDraggable()` + `obj.Drag += (p, x, y) => …` (also `DragStart`, `DragEnd`; or `Input.Drag += …`) |
| `fontSize/fill/stroke/strokeThickness/shadow/align/wordWrap:{width}` | `new TextStyle { FontSize, Color, Stroke, StrokeThickness, ShadowColor, ShadowOffsetX/Y, Align, WordWrapWidth }` (also `SetStroke`, `SetShadow`, `SetAlign`, `SetWordWrapWidth`) |
| `this.load.bitmapFont('k','f.png','f.fnt')` + `add.bitmapText` | `Load.BitmapFont("k", "f.png", "f.fnt")`, then `new TextStyle { Font = Cache.Fonts["k"] }` (BMFont **text** format; proportional, kerning, wrapping) |
| tilemap tile animations | `layer.SetTileAnimation(tileIndex, new[]{ 4, 5, 6 }, 8f)` |
| `this.time.paused = true` | `Time.Paused = true` |
| particle emitters with configs | `Add.Particles(x, y, null, ParticlePresets.Fire() / Smoke() / Explosion(tint) / Sparkle() / Confetti())`, `emitter.Explode(n)`, `StartFollow(obj)` |
| `this.scene.transition(...)` / fade then start | `Scene.Transition("Next", 500)` (fades the camera, then starts the scene) |
| `physics: { arcade: { debug: true } }` | `Physics = new ArcadeOptions { Debug = true }` (outlines bodies: green dynamic, blue static) |
| `obj.setScale(2).setAlpha(.5).setOrigin(0)` | `obj.SetScale(2).SetAlpha(.5f).SetOrigin(0)` (fluent) |
| `obj.x, obj.y, obj.angle, obj.depth` | `obj.X, obj.Y, obj.Angle, obj.Depth` |
| `obj.setInteractive().on('pointerdown', cb)` | `obj.On("pointerdown", p => ...)` or `obj.PointerDown += ...` |
| `this.physics.add.sprite(x,y,'k')` | `Physics.Add.Sprite(x, y, "k")` |
| `this.physics.add.staticGroup()` / `.group()` | `Physics.Add.StaticGroup()` / `Physics.Add.Group()` |
| `group.create(x,y,'k')`, `group.children.iterate(fn)` | `group.Create(x, y, "k")`, `group.Iterate(child => ...)` |
| `sprite.setVelocityX(-160)` | `sprite.SetVelocityX(-160)` |
| `sprite.setBounce(.2)`, `setCollideWorldBounds(true)` | `SetBounce(.2f)`, `SetCollideWorldBounds()` |
| `sprite.body.touching.down` / `onFloor()` / `blocked.down` | `sprite.Body!.Touching.Down` / `OnFloor()` / `Blocked.Down` |
| `sprite.setGravityY(300)`, `setImmovable(true)`, `setDrag`, `setMaxVelocity` | same names in PascalCase |
| `sprite.body.setSize(w,h)`, `setCircle(r)`, `setOffset(x,y)` | `SetBodySize(w, h)`, `SetCircle(r)`, `SetOffset(x, y)` |
| `this.physics.add.collider(a,b,cb)` | `Physics.Add.Collider(a, b, cb)` (cb: `(a, b) => ...` or typed `Collider<Sprite,Sprite>(…)`) |
| `this.physics.add.overlap(a,b,cb)` | `Physics.Add.Overlap(a, b, cb)` |
| `star.disableBody(true,true)` / `enableBody(...)` | `star.DisableBody(true, true)` / `EnableBody(true, x, y, true, true)` |
| `this.physics.pause()` / `world.setBounds(...)` | `Physics.Pause()` / `Physics.World.SetBounds(...)` |
| `this.input.keyboard.createCursorKeys()` | `Input.Keyboard.CreateCursorKeys()` → `.Left.IsDown`, `.Up.JustDown` |
| `keyboard.addKey('SPACE')` / `addKeys('W,A,S,D')` | `Input.Keyboard.AddKey("SPACE")` / `AddKeys("W,A,S,D")` |
| `this.input.on('pointerdown', cb)`, `this.input.activePointer` | `Input.On("pointerdown", p => ...)`, `Input.ActivePointer` (`X, Y, WorldX, WorldY`) |
| `this.cameras.main.startFollow(player)` | `Cameras.Main.StartFollow(player, false, 0.1f, 0.1f)` |
| `this.cameras.add(x, y, w, h)` (minimap / split screen), `camera.ignore(obj)` | `Cameras.Add(x, y, w, h, "mini")`, `camera.Ignore(obj)`, `Cameras.Get/Remove` (extra cameras are transparent until `SetBackgroundColor`; an object can be ignored by one camera) |
| `camera.setBounds / setZoom / shake / fadeIn / flash` | `SetBounds / SetZoom / Shake / FadeIn / Flash` (ms) |
| `this.tweens.add({targets, x:400, duration:1000, ease:'Sine.easeInOut', yoyo:true, repeat:-1})` | `Tweens.Add(new TweenConfig { Targets = obj, X = 400, Duration = 1000, Ease = Ease.SineInOut, Yoyo = true, Repeat = -1 })` |
| `this.time.delayedCall(500, cb)` / `addEvent({delay, loop:true, callback})` | `Time.DelayedCall(500, cb)` / `Time.AddEvent(new TimerConfig { Delay = …, Loop = true, Callback = … })` |
| `this.anims.create({key, frames: this.anims.generateFrameNumbers('dude',{start:0,end:3}), frameRate:10, repeat:-1})` | `Anims.Create("left", Anims.GenerateFrameNumbers("dude", 0, 3), 10, repeat: -1)` |
| `sprite.anims.play('left', true)` | `sprite.Anims.Play("left", true)` or `sprite.Play("left", true)` |
| `this.sound.add('boom').play()` / `this.sound.play('boom')` | `Sound.Add("boom").Play()` / `Sound.Play("boom")` (audio: `Load.Audio` WAV or `Cache.Audio["boom"] = Sfx.Coin()`) |
| `this.scene.start('Menu', data)` / `launch` / `pause` / `restart` / `switch` | `Scene.Start("Menu", data)` / `Launch` / `Pause` / `Restart` / `Switch` |
| `init(data)` | `Init(object? data)` (scene instances are reused on restart: reset fields here) |
| `this.registry.set/get`, `this.data` | `Registry.Set("k", v)` / `Registry.Get<int>("k")`, `Data` |
| `this.events.on('shutdown', cb)` | `Events.On("shutdown", args => ...)` |
| `this.scale.width` | `Scale.Width` |

## Things that differ from Phaser
- **Static typing:** `Sprite`, `Text`, `Rectangle`, `Circle`, `TileSprite`, `ParticleEmitter` are separate classes; collider callbacks take `GameObject` (cast, or use the generic `Collider<TA,TB>/Overlap<TA,TB>` overloads).
- **Ease names** are an enum (`Ease.QuadOut`, `SineInOut`, `BackOut`, `BounceOut`, …).
- **Colors** are `"#rrggbb"` strings (text) or `0xRRGGBB` numbers (tints/fills), or `Color` values.
- **Name clash:** inside a `GameScene`, `Input`, `Time`, `Sound`, `Physics`, `Scene` mean the scene plugins (like `this.input`). The engine's static `Aphelion.Input` etc. are still reachable by their full name.
- **`Sprite`** is both Phaser's Image and Sprite. If you also import `Aphelion.Rendering` (engine `Sprite` texture region) alias one of them.
- **Tilemap layers** are built from in-code data (`int[][]` or text rows + legend); there is no Tiled `.json` import (by design: code-only).
- **Bitmap fonts only**: the built-in 5×7 pixel font, `BitmapFont.FromSheet` (monospace) or BMFont `.fnt` files (proportional). No TrueType/vector fonts; export one from a tool like Hiero/BMFont.
- **Container alpha/tint are not inherited by children** (set them on the children, or use the container's `Visible`/`Depth`).
- **Arcade bodies are boxes/circles, no rotation.** For rotating bodies, joints and polygons use the engine's `Rigidbody2D`/`HingeJoint2D` through `sprite.Entity`.
- **Collisions only happen for registered pairs** (like Phaser): bodies without a `Collider` pass through each other.
- **Camera `Fit`/`Scale` modes:** the game area is `Width × Height`; a wider window reveals more world on the sides (like Phaser's ENVELOP in one axis).

## Mixing in the component layer
```csharp
var enemy = Physics.Add.Sprite(300, 200, "enemy");
enemy.Entity.AddComponent<PatrolBehaviour>();               // any Unity-style component
World.GetSystem<Aphelion.Physics2D.PhysicsWorld2D>();         // engine systems
Entity e = World.CreateEntity("Thing");                        // raw engine entities coexist with game objects
```
