using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion;
using Aphelion.Mathematics;
using Aphelion.Scenes;
using Xunit;
using Texture2D = Aphelion.Rendering.Texture2D;

namespace Aphelion.Core.Tests;

// ============================================================ Phaser-style layer
public sealed class ProbeScene : GameScene
{
    public Action<ProbeScene>? OnCreate;
    public Action<ProbeScene, float, float>? OnUpdate;
    public object? InitData;
    public int Updates;

    public ProbeScene(string key = "Probe") : base(key) { }

    public override void Init(object? data) { InitData = data; }
    public override void Preload()
    {
        Textures.Generate("box", 16, 16, (x, y) => Color.White);
        Textures.Generate("plat", 400, 32, (x, y) => Color.Green);
        var sheet = new Texture2D(48, 16);
        Textures.AddSpriteSheet("sheet", sheet, 16, 16);
    }
    public override void Create() => OnCreate?.Invoke(this);
    public override void Update(float time, float delta) { Updates++; OnUpdate?.Invoke(this, time, delta); }
}

public sealed class ProbeGame : PhaserGame
{
    public ProbeGame(params GameScene[] scenes) : base(Make(scenes)) { }
    static GameOptions Make(GameScene[] scenes)
    {
        var o = new GameOptions { Width = 800, Height = 600, Physics = new ArcadeOptions { Gravity = new Vector2(0, 300) } };
        o.Scenes.AddRange(scenes);
        return o;
    }
}

[Collection("global-state")]
public class PhaserLayerTests
{
    static (Game game, ProbeGame pg) Boot(params GameScene[] scenes)
    {
        var cfg = new GameConfig { Width = 800, Height = 600 };
        var game = new Game(cfg);
        game.Renderer.Initialize(cfg);
        var pg = new ProbeGame(scenes);
        pg.Load(new GameContext(game, game.Scene, false));
        return (game, pg);
    }

    static void Run(Game g, int frames) { for (int i = 0; i < frames; i++) g.Step(1f / 60f); }

    [Fact]
    public void CoordinatesAreTopLeftYDownAndFluent()
    {
        var scene = new ProbeScene();
        Sprite? s = null;
        scene.OnCreate = sc => s = sc.Add.Sprite(100, 50, "box").SetScale(2).SetAlpha(0.5f).SetOrigin(0f);
        var (game, _) = Boot(scene);
        Assert.Equal(100f, s!.X); Assert.Equal(50f, s.Y);
        var world = s.Entity.Transform.WorldPosition;
        Assert.Equal(100f, world.X); Assert.Equal(-50f, world.Y);      // engine space is Y up
        Assert.Equal(32f, s.DisplayWidth);
        Assert.Equal(0.5f, s.Alpha);
        var b = s.GetBounds();
        Assert.Equal(100f, b.X); Assert.Equal(50f, b.Y);                // origin 0,0 => top-left at (x,y)
        s.Angle = 90f;
        Assert.InRange(s.Rotation, 1.57f, 1.58f);
    }

    [Fact]
    public void BodiesOnlyCollideWhenAColliderIsRegistered()
    {
        Sprite? free = null, landed = null;
        var scene = new ProbeScene();
        scene.OnCreate = sc =>
        {
            var plat = sc.Physics.Add.StaticSprite(400, 200, "plat");
            free = sc.Physics.Add.Sprite(100, 0, "box");        // no collider registered => falls through
            landed = sc.Physics.Add.Sprite(500, 0, "box");
            sc.Physics.Add.Collider(landed, plat);
        };
        var (game, _) = Boot(scene);
        Run(game, 150);
        Assert.True(free!.Y > 260f);
        Assert.InRange(landed!.Y, 170f, 180f);                      // platform top = 184, sprite is 16 tall => center ~176
        Assert.True(landed.Body!.Touching.Down);
        Assert.True(landed.Body.OnFloor());
    }

    [Fact]
    public void OverlapCallbackFiresWithoutPhysicalResponse()
    {
        int hits = 0; Sprite? coin = null, player = null;
        var scene = new ProbeScene();
        scene.OnCreate = sc =>
        {
            player = sc.Physics.Add.Sprite(100, 100, "box");
            player.SetAllowGravity(false);
            coin = sc.Physics.Add.Sprite(104, 100, "box");
            coin.SetAllowGravity(false);
            sc.Physics.Add.Overlap<Sprite, Sprite>(player, coin, (p, c) => { hits++; c.DisableBody(true, true); });
        };
        var (game, _) = Boot(scene);
        Run(game, 10);
        Assert.Equal(1, hits);
        Assert.False(coin!.Active);
        Assert.Equal(100f, player!.X);                              // nothing pushed it
    }

    [Fact]
    public void WorldBoundsKeepBodiesInside()
    {
        Sprite? s = null;
        var scene = new ProbeScene();
        scene.OnCreate = sc => { s = sc.Physics.Add.Sprite(400, 500, "box").SetCollideWorldBounds(true).SetVelocity(0, 400); };
        var (game, _) = Boot(scene);
        Run(game, 120);
        Assert.InRange(s!.Y, 580f, 592.1f);                         // bottom edge at 600 => center 592
        Assert.True(s.Body!.Blocked.Down);
    }

    [Fact]
    public void TweensYoyoAndTimeEvents()
    {
        Sprite? s = null; int fired = 0, loops = 0;
        var scene = new ProbeScene();
        scene.OnCreate = sc =>
        {
            s = sc.Add.Sprite(0, 0, "box");
            sc.Tweens.Add(new TweenConfig { Targets = s, X = 100, Duration = 1000, Yoyo = true, Ease = Aphelion.Tweening.Ease.Linear });
            sc.Time.DelayedCall(500, () => fired++);
            sc.Time.AddEvent(new TimerConfig { Delay = 100, Loop = true, Callback = () => loops++ });
        };
        var (game, _) = Boot(scene);
        Run(game, 31);                                              // just over 0.5 s (float-safe)
        Assert.InRange(s!.X, 45f, 56f);
        Assert.Equal(1, fired);
        Assert.InRange(loops, 4, 5);
        Run(game, 90);                                              // 2.0 s total: forward 1 s + back 1 s => back at start
        Assert.InRange(s.X, -1f, 2f);
    }

    [Fact]
    public void AnimationsAdvanceFramesAndComplete()
    {
        Sprite? s = null; bool done = false;
        var scene = new ProbeScene();
        scene.OnCreate = sc =>
        {
            sc.Anims.Create("walk", sc.Anims.GenerateFrameNumbers("sheet", 0, 2), 10, repeat: 0);
            s = sc.Add.Sprite(0, 0, "sheet");
            s.Anims.AnimationComplete += _ => done = true;
            s.Play("walk");
        };
        var (game, _) = Boot(scene);
        Run(game, 9);                                               // 0.15 s => second frame
        Assert.Equal(1, s!.FrameIndex);
        Run(game, 30);
        Assert.Equal(2, s.FrameIndex);
        Assert.True(done); Assert.False(s.Anims.IsPlaying);
    }

    [Fact]
    public void SpriteSheetsSliceIntoNumberedFrames()
    {
        var scene = new ProbeScene();
        var (game, pg) = Boot(scene);
        Assert.Equal(3, scene.Textures.FrameCount("sheet"));
        Assert.Equal(16, (int)scene.Textures.GetFrame("sheet", 1).PixelSize.X);
    }

    [Fact]
    public void CameraFollowsAndClampsToBounds()
    {
        Sprite? target = null;
        var scene = new ProbeScene();
        scene.OnCreate = sc =>
        {
            target = sc.Add.Sprite(1500, 300, "box");
            sc.Cameras.Main.SetBounds(0, 0, 2000, 600).StartFollow(target);
        };
        var (game, _) = Boot(scene);
        Run(game, 2);
        Assert.InRange(scene.Cameras.Main.ScrollX, 1099f, 1101f);   // 1500 - 800/2
        target!.X = 1990;
        Run(game, 2);
        Assert.InRange(scene.Cameras.Main.ScrollX, 1199f, 1201f);   // clamped at 2000 - 800
        Assert.InRange(scene.Cameras.Main.ScrollY, -0.5f, 0.5f);    // view as tall as the bounds
    }

    [Fact]
    public void GroupsPoolAndCount()
    {
        Group? g = null; Sprite? a = null, b = null, reused = null;
        var scene = new ProbeScene();
        scene.OnCreate = sc =>
        {
            g = sc.Add.Group();
            a = g.Create(0, 0, "box"); b = g.Create(10, 0, "box");
            b.Active = false;
            reused = g.Get(50, 60, "box");
        };
        var (game, _) = Boot(scene);
        Assert.Same(b, reused);
        Assert.Equal(2, g!.Length);
        Assert.Equal(2, g.CountActive(true));
        Assert.Equal(50f, reused!.X);
    }

    [Fact]
    public void ScenesStartDataAndRestartAndLaunch()
    {
        var a = new ProbeScene("A"); var b = new ProbeScene("B");
        a.OnCreate = sc => sc.Scene.Start("B", "hello");
        var (game, pg) = Boot(a, b);
        Run(game, 2);                                               // transition is applied at the end of the frame
        Assert.Equal(SceneStatus.Stopped, pg.Host!.StatusOf("A"));
        Assert.Equal(SceneStatus.Running, pg.Host.StatusOf("B"));
        Assert.Equal("hello", b.InitData);
        Assert.Equal("hello", b.StartData);

        b.OnCreate = sc => { };
        b.Scene.Restart("again");
        Run(game, 2);
        Assert.Equal("again", b.InitData);
    }

    [Fact]
    public void LaunchedScenesRunSideBySideAndCanPause()
    {
        var a = new ProbeScene("A"); var hud = new ProbeScene("HUD");
        a.OnCreate = sc => sc.Scene.Launch("HUD");
        var (game, pg) = Boot(a, hud);
        Run(game, 3);
        Assert.Equal(2, game.Scenes.Count);
        a.Scene.Pause();
        Run(game, 1);                                               // the pause is applied at the end of this frame
        int u = a.Updates;
        Run(game, 3);
        Assert.Equal(SceneStatus.Paused, pg.Host!.StatusOf("A"));
        Assert.Equal(u, a.Updates);                                 // paused scene stops updating
        Assert.True(hud.Updates > 0);
    }

    [Fact]
    public void KeysAndPointerUseGameSpace()
    {
        Input.State = new InputState();
        var scene = new ProbeScene();
        KeyObj? space = null;
        scene.OnCreate = sc => space = sc.Input.Keyboard.AddKey("SPACE");
        var (game, _) = Boot(scene);
        Assert.False(space!.IsDown);
        Input.State.SetKey(Key.Space, true);
        Assert.True(space.IsDown); Assert.True(space.JustDown);

        // pointer at the window center maps to the game center (camera not scrolled)
        Input.State.MousePosition = new Vector2(400, 300);
        Run(game, 1);
        Assert.InRange(scene.Input.ActivePointer.WorldX, 399f, 401f);
        Assert.InRange(scene.Input.ActivePointer.WorldY, 299f, 301f);
        Input.State = new InputState();
    }

    [Fact]
    public void InteractiveObjectsGetPointerEvents()
    {
        Input.State = new InputState();
        int downs = 0;
        var scene = new ProbeScene();
        scene.OnCreate = sc => sc.Add.Sprite(400, 300, "box").SetScale(4).On("pointerdown", p => downs++);
        var (game, _) = Boot(scene);
        Input.State.MousePosition = new Vector2(400, 300);
        Input.State.SetMouse(0, true);
        Run(game, 1);
        Assert.Equal(1, downs);
        Input.State = new InputState();
    }
}
