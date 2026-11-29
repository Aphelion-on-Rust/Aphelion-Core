using System;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;
using Aphelion.Scenes;

namespace PhaserStyleSample;

/// <summary>
/// A port of Phaser's "Making your first Phaser 3 game" tutorial: collect stars, dodge bombs.
/// Controls: arrow keys (jump with Up). Everything is Phaser-style: pixels, origin top-left, +Y down.
/// Art is generated in code in <c>Preload</c>; swap in <c>Load.Image("sky", "assets/sky.png")</c> when you have files.
/// </summary>
public sealed class FirstGame : PhaserGame
{
    public FirstGame() : base(new GameOptions
    {
        Title = "Aphelion - first game",
        Width = 800, Height = 600,
        Physics = new ArcadeOptions { Gravity = new Vector2(0, 300) },
        Scenes = { new MainScene() }
    }) { }
}

public sealed class MainScene : GameScene
{
    Sprite player = null!;
    Group platforms = null!, stars = null!, bombs = null!;
    Text scoreText = null!;
    CursorKeys cursors = null!;
    KeyObj restartKey = null!;
    int score;
    bool gameOver;
    readonly Random rnd = new();

    public MainScene() : base("Main") { }

    public override void Init(object? data)
    {
        // scene instances are reused on restart, so reset state here
        score = 0; gameOver = false;
    }

    public override void Preload()
    {
        TextureArt.Generate(Textures);
    }

    public override void Create()
    {
        Add.Image(400, 300, "sky");

        platforms = Physics.Add.StaticGroup();
        platforms.Create(400, 568, "ground").SetScale(2).RefreshBody();
        platforms.Create(600, 400, "ground");
        platforms.Create(50, 250, "ground");
        platforms.Create(750, 220, "ground");

        player = Physics.Add.Sprite(100, 450, "dude");
        player.SetBounce(0.2f).SetCollideWorldBounds(true);

        Anims.Create("left", Anims.GenerateFrameNumbers("dude", 0, 3), 10, repeat: -1);
        Anims.Create("turn", new[] { new AnimFrame("dude", 4) }, 20);
        Anims.Create("right", Anims.GenerateFrameNumbers("dude", 5, 8), 10, repeat: -1);

        cursors = Input.Keyboard.CreateCursorKeys();
        restartKey = Input.Keyboard.AddKey("SPACE");

        stars = Physics.Add.Group();
        stars.CreateMultiple("star", 12, 12, 0, stepX: 70);
        stars.Iterate(star => star.SetBounce(0f, 0.4f + (float)rnd.NextDouble() * 0.4f));

        bombs = Physics.Add.Group();

        scoreText = Add.Text(16, 16, "score: 0", new TextStyle { FontSize = 32, Color = "#000000" });

        Physics.Add.Collider(player, platforms);
        Physics.Add.Collider(stars, platforms);
        Physics.Add.Collider(bombs, platforms);
        Physics.Add.Overlap<Sprite, Sprite>(player, stars, CollectStar);
        Physics.Add.Collider<Sprite, Sprite>(player, bombs, HitBomb);
    }

    public override void Update(float time, float delta)
    {
        if (gameOver)
        {
            if (restartKey.JustDown) Scene.Restart();
            return;
        }

        if (cursors.Left.IsDown) { player.SetVelocityX(-160); player.Anims.Play("left", true); }
        else if (cursors.Right.IsDown) { player.SetVelocityX(160); player.Anims.Play("right", true); }
        else { player.SetVelocityX(0); player.Anims.Play("turn"); }

        if (cursors.Up.IsDown && player.Body!.Touching.Down) player.SetVelocityY(-330);
    }

    void CollectStar(Sprite p, Sprite star)
    {
        star.DisableBody(true, true);
        score += 10;
        scoreText.SetText("score: " + score);

        if (stars.CountActive(true) == 0)
        {
            // a new batch of stars falls, and a bomb appears
            stars.Iterate(child => child.EnableBody(true, child.X, 0, true, true));

            float x = player.X < 400 ? Range(400, 800) : Range(0, 400);
            var bomb = bombs.Create(x, 16, "bomb");
            bomb.SetBounce(1).SetCollideWorldBounds(true).SetVelocity(Range(-200, 200), 20).SetAllowGravity(false);
        }
    }

    void HitBomb(Sprite p, Sprite bomb)
    {
        Physics.Pause();
        player.SetTint(0xff0000);
        player.Anims.Play("turn");
        gameOver = true;
        Add.Text(400, 300, "GAME OVER\nPRESS SPACE TO RESTART", new TextStyle { FontSize = 32, Color = "#ffffff" })
           .SetOrigin(0.5f).SetDepth(10);
    }

    float Range(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
}

/// <summary>Draws the tutorial's sprites in code so the sample needs no asset files.</summary>
static class TextureArt
{
    public static void Generate(TextureManager t)
    {
        t.Generate("sky", 800, 600, (x, y) =>
        {
            float k = y / 600f;
            return new Color(0.35f + 0.4f * k, 0.6f + 0.3f * k, 0.95f, 1f);
        });

        t.Generate("ground", 400, 32, (x, y) =>
        {
            float n = ((x * 73 + y * 151) % 17) / 170f;
            return y < 8 ? new Color(0.3f + n, 0.7f + n, 0.25f) : new Color(0.5f + n, 0.33f + n, 0.2f);
        });

        t.Generate("star", 24, 22, (x, y) => InStar(x + 0.5f, y + 0.5f, 12f, 11.5f, 11f, 4.8f) ? new Color(1f, 0.85f, 0.1f) : Color.Transparent);

        t.Generate("bomb", 14, 14, (x, y) =>
        {
            float dx = x + 0.5f - 7f, dy = y + 0.5f - 7f, d = MathF.Sqrt(dx * dx + dy * dy);
            if (d > 7f) return Color.Transparent;
            return (dx < -1f && dy < -1f && d < 4f) ? new Color(0.9f, 0.3f, 0.3f) : new Color(0.12f, 0.12f, 0.15f);
        });

        // 9 frames of 32x48: 0-3 walking left, 4 facing front, 5-8 walking right
        var sheet = new Texture2D(32 * 9, 48) { Name = "dude" };
        for (int f = 0; f < 9; f++) PaintDude(sheet, f);
        t.AddSpriteSheet("dude", sheet, 32, 48);
    }

    static bool InStar(float px, float py, float cx, float cy, float outer, float inner)
    {
        // even-odd test against a 10-vertex star polygon
        var v = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = -MathF.PI / 2f + i * MathF.PI / 5f, r = i % 2 == 0 ? outer : inner;
            v[i] = new Vector2(cx + MathF.Cos(a) * r, cy + MathF.Sin(a) * r);
        }
        bool inside = false;
        for (int i = 0, j = 9; i < 10; j = i++)
            if ((v[i].Y > py) != (v[j].Y > py) && px < (v[j].X - v[i].X) * (py - v[i].Y) / (v[j].Y - v[i].Y) + v[i].X) inside = !inside;
        return inside;
    }

    static void PaintDude(Texture2D t, int frame)
    {
        int ox = frame * 32;
        bool front = frame == 4, left = frame < 4;
        int phase = left ? frame : (frame - 5);
        int swing = front ? 0 : new[] { -3, 0, 3, 0 }[phase];
        var skin = new Color(1f, 0.82f, 0.65f); var shirt = new Color(0.2f, 0.45f, 0.9f); var pants = new Color(0.2f, 0.2f, 0.45f); var hair = new Color(0.35f, 0.2f, 0.1f);
        void Rect(int x0, int y0, int w, int h, Color c) { for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + w; x++) t.SetPixel(ox + x, y, c); }
        Rect(10, 2, 12, 14, skin);                       // head
        Rect(10, 1, 12, 5, hair);                        // hair
        if (front) { Rect(13, 8, 2, 2, Color.Black); Rect(18, 8, 2, 2, Color.Black); }
        else Rect(left ? 11 : 19, 8, 2, 2, Color.Black);  // eye on the side we face
        Rect(8, 17, 16, 16, shirt);                      // body
        Rect(10 + swing, 33, 5, 14, pants);              // legs swing
        Rect(17 - swing, 33, 5, 14, pants);
    }
}
