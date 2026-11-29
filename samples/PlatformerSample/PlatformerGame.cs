using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using Aphelion;
using Aphelion.Animation;
using Aphelion.Audio;
using Aphelion.Coroutines;
using Aphelion.Mathematics;
using Aphelion.Physics;
using Aphelion.Physics2D;
using Aphelion.Rendering;
using Aphelion.Text;
using Aphelion.Tilemaps;
using Aphelion.Tweening;
using Aphelion.UI;

namespace PlatformerSample;

/// <summary>
/// A small platformer: tilemap + tile collider, physics, animation, camera follow, triggers, tweens and text.
/// Run `aphelion dev samples/PlatformerSample` and edit the numbers below while the window is open.
/// Controls: A/D, arrows or gamepad stick = move, Space/W/Up or gamepad A = jump, R = restart, P = pause. Sounds are generated in code (no audio files).
/// Hot reload keeps the player's position (PersistTransform), so you can tune physics values mid-jump.
/// </summary>
public sealed class PlatformerGame : IGameModule
{
    // ---- tweak these while the window is open ----
    public const float MoveSpeed = 7f;
    public const float JumpSpeed = 13f;
    public const float Gravity = -32f;
    static readonly Color Sky = new(0.45f, 0.72f, 0.95f);
    // ----------------------------------------------

    static readonly string[] Level =
    {
        "........................................",
        "........................................",
        "........................................",
        "..............ccc.......................",
        "............BBBBBBB.......ccc...........",
        "........................BBBBBBB.........",
        ".....ccc...........................c....",
        "....BBBBB....................BBBBB......",
        "........................................",
        "...............c..............c........",
        "..P.........BBB.......BBB.......BBB.....",
        "........................................",
        "^^^^^^^^^^^^^^^^....^^^^^^^^^^^^^^^^^^^^",
        "################....####################",
    };

    public void Load(GameContext ctx)
    {
        var scene = ctx.Scene;
        ctx.Game.TimeScale = 1f;
        scene.GetSystem<PhysicsWorld2D>()!.Gravity = new Vector2(0, Gravity);

        // Tilemap + collider
        var mapE = scene.CreateEntity("Level");
        var map = mapE.AddComponent<Tilemap>();
        map.TileSet = Art.MakeTileSet();
        map.SetFromRows(Level, new Dictionary<char, int> { ['#'] = 1, ['^'] = 2, ['B'] = 3 });
        map.SolidTiles.UnionWith(new[] { 1, 2, 3 });
        map.GenerateCollider();

        // Spawn coins and the player from the map text
        var coinClip = Art.CoinClip();
        Vector2 start = new(2, 3);
        int totalCoins = 0;
        for (int row = 0; row < Level.Length; row++)
            for (int x = 0; x < Level[row].Length; x++)
            {
                var pos = map.CellCenterToWorld(x, Level.Length - 1 - row);
                if (Level[row][x] == 'c') { SpawnCoin(scene, pos, coinClip); totalCoins++; }
                else if (Level[row][x] == 'P') start = new Vector2(pos.X, pos.Y - 0.5f);
            }

        // Background clouds
        var cloud = Art.Cloud();
        foreach (var (x, y) in new[] { (6f, 11f), (18f, 12f), (30f, 10.5f), (38f, 12.5f) })
            scene.CreateEntity("Cloud", new Vector3(x, y, -5)).AddComponent<SpriteRenderer>().Sprite = cloud;

        // Player
        var playerE = scene.CreateEntity("Player", new Vector3(start.X, start.Y, 1));
        var sr = playerE.AddComponent<SpriteRenderer>(); sr.SortingLayer = 5;
        var anim = playerE.AddComponent<Animator2D>();
        var (idle, run, jump) = Art.PlayerClips();
        anim.Add(idle); anim.Add(run); anim.Add(jump); anim.Play("idle");
        var col = playerE.AddComponent<CapsuleCollider2D>();
        col.Radius = 0.3f; col.Height = 1f; col.Offset = new Vector2(0, 0.5f);
        col.Material = new PhysicsMaterial { Friction = 0f };
        playerE.AddComponent<Rigidbody2D>();
        playerE.AddComponent<PersistTransform>();
        var pc = playerE.AddComponent<PlayerController>();
        pc.Spawn = start; pc.TotalCoins = totalCoins;

        // Camera
        var camE = scene.CreateEntity("Camera", new Vector3(start.X, start.Y + 2, 30));
        var cam = camE.AddComponent<Camera>();
        cam.SetPixelsPerUnit(48f, ctx.Config.Height);   // 3x pixel zoom of 16 px tiles
        cam.ClearColor = Sky;
        // Post-processing chain: runs after the world is drawn, before the GUI.
        var scanlines = PostFx.Scanlines(0f);                 // toggled from the HUD
        var fade = PostFx.Fade(Color.Black, 1f);              // fade in from black on every (re)load
        cam.PostEffects.Add(PostFx.Vignette(0.35f));
        cam.PostEffects.Add(scanlines);
        cam.PostEffects.Add(fade);
        scene.Tweens().Float(1f, 0f, 0.6f, v => fade.SetFloat("uAmount", v), Ease.QuadOut);
        var follow = camE.AddComponent<CameraFollow2D>();
        follow.Target = playerE.Transform; follow.Offset = new Vector2(0, 2f);
        follow.Limits = new Bounds2(Vector2.Zero, new Vector2(map.Width * map.CellSize.X, map.Height * map.CellSize.Y));
        follow.Snap();
        pc.Follow = follow;

        // World-space text + HUD
        var hint = scene.CreateEntity("Hint", new Vector3(1.0f, 7.5f, 2));
        var tr = hint.AddComponent<TextRenderer>();
        tr.Text = "A/D MOVE   SPACE JUMP   R RESTART"; tr.Color = new Color(1, 1, 1, 0.9f);
        pc.UpdateHud();
        var hud = scene.CreateEntity("HUD").AddComponent<HudGui>();
        hud.Game = ctx.Game; hud.Scanlines = scanlines;
        scene.CreateEntity("Listener").AddComponent<AudioListener>();
    }

    public void Unload() { }

    static void SpawnCoin(Scene scene, Vector2 pos, SpriteClip clip)
    {
        var e = scene.CreateEntity("Coin", new Vector3(pos.X, pos.Y, 2));
        e.AddComponent<SpriteRenderer>().SortingLayer = 4;
        var a = e.AddComponent<Animator2D>(); a.Add(clip); a.Play("spin");
        var c = e.AddComponent<CircleCollider2D>(); c.Radius = 0.4f; c.IsTrigger = true;
        e.AddComponent<Coin>();
    }
}

public sealed class Coin : Component
{
    bool _taken;
    protected override void OnStart()
    {
        Entity.GetComponent<CircleCollider2D>()!.TriggerEnter += other =>
        {
            if (_taken) return;
            var player = other.Entity.GetComponent<PlayerController>();
            if (player == null) return;
            _taken = true;
            player.Collect();
            // pop up and fade, then remove
            var start = Transform.WorldPosition;
            Transform.MoveTo(start + new Vector3(0, 1f, 0), 0.35f, Ease.QuadOut);
            Entity.GetComponent<SpriteRenderer>()!.FadeTo(0f, 0.35f).OnComplete(() => Entity.Destroy());
        };
    }
}

public sealed class PlayerController : Component
{
    readonly InputMap _controls = MakeControls();
    float _moveX, _groundTimer, _jumpBuffer;
    int _coins;
    readonly AudioClip _coinSfx = Sfx.Coin(), _jumpSfx = Sfx.Jump();
    SpriteRenderer _sr = null!;
    Animator2D _anim = null!;
    Rigidbody2D _rb = null!;

    static InputMap MakeControls()
    {
        var m = new InputMap();
        m.Action("jump").Key(Key.Space, Key.W, Key.Up).Button(GamepadButton.A);
        m.Action("restart").Key(Key.R).Button(GamepadButton.Back);
        m.Axis("move").Keys(Key.A, Key.D).Keys(Key.Left, Key.Right).Stick(GamepadAxis.LeftX);
        return m;
    }

    public Vector2 Spawn;
    public int TotalCoins;
    public CameraFollow2D? Follow;

    protected override void OnStart()
    {
        _sr = Entity.GetComponent<SpriteRenderer>()!;
        _anim = Entity.GetComponent<Animator2D>()!;
        _rb = Entity.GetComponent<Rigidbody2D>()!;
        var col = Entity.GetComponent<CapsuleCollider2D>()!;
        col.CollisionEnter += OnContact; col.CollisionStay += OnContact;
    }

    void OnContact(Collision2D c)
    {
        if (c.Normal.Y < -0.5f) _groundTimer = 0.1f;    // the other collider is below us (coyote time window)
    }

    public void Collect() { _coins++; UpdateHud(); Follow?.Shake(0.12f, 0.06f); Sound.PlayOneShot(_coinSfx); }

    public void UpdateHud() =>
        DebugOverlay.Set("score", $"COINS {_coins}/{TotalCoins}", 12, 12, 3f, new Color(1f, 0.9f, 0.3f));

    protected override void Update(float dt)
    {
        bool typing = Scene.GetSystem<GuiSystem>()?.Gui.WantsKeyboard ?? false;   // ignore game keys while typing in a text field
        _moveX = typing ? 0f : _controls.GetAxis("move");
        if (!typing && _controls["jump"].WasPressed) _jumpBuffer = 0.12f;
        if (!typing && _controls["restart"].WasPressed) Respawn();
        _groundTimer -= dt; _jumpBuffer -= dt;

        if (_moveX != 0) _sr.FlipX = _moveX < 0;
        bool grounded = _groundTimer > 0f;
        _anim.Play(!grounded ? "jump" : (MathF.Abs(_moveX) > 0.1f ? "run" : "idle"));

        if (Transform.WorldPosition.Y < -6f) Respawn();
    }

    protected override void FixedUpdate(float dt)
    {
        var v = _rb.Velocity;
        v.X = MathUtil.Lerp(v.X, _moveX * PlatformerGame.MoveSpeed, 0.35f);
        if (_jumpBuffer > 0f && _groundTimer > 0f) { v.Y = PlatformerGame.JumpSpeed; _jumpBuffer = 0f; _groundTimer = 0f; Sound.PlayOneShot(_jumpSfx, 0.8f); }
        _rb.Velocity = v;
    }

    public void Respawn()
    {
        Transform.WorldPosition = new Vector3(Spawn.X, Spawn.Y, Transform.WorldPosition.Z);
        _rb.Velocity = Vector2.Zero;
        Follow?.Snap();
        this.StartCoroutine(Flash());
    }

    /// <summary>Blink briefly after respawning. Runs on game time, so it pauses with the game.</summary>
    IEnumerator Flash()
    {
        for (int i = 0; i < 8; i++)
        {
            _sr.Tint = _sr.Tint.WithAlpha(i % 2 == 0 ? 0.25f : 1f);
            yield return new WaitForSeconds(0.08f);
        }
        _sr.Tint = Color.White;
    }
}

/// <summary>Immediate-mode UI: a small settings panel in the top-right corner.</summary>
public sealed class HudGui : Component, IGuiPainter
{
    static readonly AudioClip ClickSfx = Sfx.Click();
    bool _paused;
    public Game? Game { get; set; }

    protected override void Update(float dt)
    {
        bool typing = Scene.GetSystem<GuiSystem>()?.Gui.WantsKeyboard ?? false;
        if (!typing && Input.WasKeyPressed(Key.P)) { _paused = !_paused; if (Game != null) Game.TimeScale = _paused ? 0f : 1f; }
    }

    public Material? Scanlines { get; set; }
    bool _crt;
    [Persist] string _name = "Hero";

    public void OnGui(Gui gui)
    {
        gui.Begin(gui.Viewport.X - 236, 12, 220);
        gui.Panel(212);
        gui.BeginRow(2);
        if (gui.Button("RESTART")) { Sound.PlayOneShot(ClickSfx); Scene.FindComponentsFirst<PlayerController>()?.Respawn(); }
        if (gui.Button("MUTE")) { Sound.MasterVolume = 0f; Sound.PlayOneShot(ClickSfx); }
        gui.TextField("name", ref _name, 12);
        DebugOverlay.Set("name", "HELLO, " + _name, 12, 44, 2f, new Color(1f, 1f, 1f, 0.9f));
        if (gui.Checkbox("PAUSED (P)", ref _paused) && Game != null) Game.TimeScale = _paused ? 0f : 1f;
        if (gui.Checkbox("CRT FX", ref _crt)) Scanlines?.SetFloat("uIntensity", _crt ? 0.3f : 0f);
        Sound.MasterVolume = gui.Slider("VOLUME", Sound.MasterVolume, 0f, 1f);
    }
}
