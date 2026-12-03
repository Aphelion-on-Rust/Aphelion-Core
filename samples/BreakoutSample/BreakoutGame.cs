using System;
using Aphelion.Audio;
using Aphelion.Mathematics;
using Aphelion.Scenes;
using Aphelion.Tweening;

namespace BreakoutSample;

/// <summary>
/// Breakout in the Phaser style. Shows: two scenes at once (a HUD scene launched on top of the game), the shared Registry with
/// change events, arcade colliders with callbacks, particles, tweens, camera shake, generated sounds and styled text.
/// Controls: mouse or left/right arrows move the paddle; Space or click launches; Space restarts after game over.
/// </summary>
public sealed class BreakoutGame : PhaserGame
{
    public BreakoutGame() : base(new GameOptions
    {
        Title = "Aphelion Breakout", Width = 800, Height = 600, BackgroundColor = "#10131c",
        Scenes = { new PlayScene(), new HudScene() }
    }) { }
}

public sealed class PlayScene : GameScene
{
    static readonly uint[] RowColors = { 0xe74c3c, 0xe67e22, 0xf1c40f, 0x2ecc71, 0x3498db };
    const float BallSpeed = 420f;

    Circle ball = null!;
    Rectangle paddle = null!;
    Group bricks = null!;
    CursorKeys cursors = null!;
    KeyObj spaceKey = null!;
    bool launched, gameOver;
    int lives, bricksLeft;
    float lastPointerX = -1f;
    readonly Random rnd = new();

    public PlayScene() : base("Play") { }

    public override void Init(object? data) { launched = false; gameOver = false; lives = 3; lastPointerX = -1f; }

    public override void Preload()
    {
        Cache.Audio["bounce"] = Sfx.Click();
        Cache.Audio["brick"] = Sfx.Coin();
        Cache.Audio["lose"] = Sfx.Hit();
        Cache.Audio["win"] = Sfx.PowerUp();
        for (int r = 0; r < RowColors.Length; r++)
        {
            var baseColor = Colors.FromHex(RowColors[r]);
            Textures.Generate("brick" + r, 70, 22, (x, y) =>
            {
                float k = (y < 2 || x < 2) ? 1.3f : (y > 19 || x > 67) ? 0.65f : 1f;     // simple bevel
                return new Color(MathF.Min(baseColor.R * k, 1f), MathF.Min(baseColor.G * k, 1f), MathF.Min(baseColor.B * k, 1f));
            });
        }
    }

    public override void Create()
    {
        Registry.Set("score", 0).Set("lives", lives).Set("message", "PRESS SPACE OR CLICK TO LAUNCH");
        Physics.World.SetBounds(0, 0, 800, 600, left: true, right: true, up: true, down: false);   // the ball may fall out of the bottom

        Add.Graphics().LineStyle(2, 0x2b3350).StrokeRect(1, 1, 798, 598);

        paddle = Add.Rectangle(400, 560, 110, 16, 0x7fd1ff);
        Physics.Add.Existing(paddle);
        paddle.SetImmovable(true).SetAllowGravity(false).SetCollideWorldBounds(true);

        ball = Add.Circle(400, 540, 8, 0xffffff);
        Physics.Add.Existing(ball);
        ball.SetBounce(1).SetCollideWorldBounds(true).SetAllowGravity(false);
        Add.Particles(0, 0, null, ParticlePresets.Sparkle()).StartFollow(ball);       // glittering trail

        bricks = Physics.Add.StaticGroup();
        for (int r = 0; r < 5; r++)
            for (int c = 0; c < 10; c++) bricks.Create(75 + c * 76, 80 + r * 26, "brick" + r);
        bricksLeft = bricks.Length;

        Physics.Add.Collider(ball, paddle, (b, p) => OnPaddle());
        Physics.Add.Collider(ball, bricks, (b, brick) => OnBrick((Sprite)brick));

        cursors = Input.Keyboard.CreateCursorKeys();
        spaceKey = Input.Keyboard.AddKey("SPACE");
        Input.On("pointerdown", p => Launch());

        Scene.Launch("Hud");                                                            // HUD scene runs on top of this one
    }

    public override void Update(float time, float delta)
    {
        float dt = delta / 1000f;
        if (gameOver) { if (spaceKey.JustDown) Scene.Restart(); return; }

        if (cursors.Left.IsDown) paddle.X -= 520f * dt;
        if (cursors.Right.IsDown) paddle.X += 520f * dt;
        var pointer = Input.ActivePointer;
        if (pointer.WorldX != lastPointerX) { paddle.X = pointer.WorldX; lastPointerX = pointer.WorldX; }
        paddle.X = MathUtil.Clamp(paddle.X, 55f, 745f);

        if (spaceKey.JustDown) Launch();

        if (!launched)
        {
            ball.X = paddle.X; ball.Y = 540f;
            ball.SetVelocity(0, 0);
            return;
        }

        // keep the speed constant and avoid boring near-horizontal rallies
        var v = ball.Body!.Velocity;
        if (MathF.Abs(v.Y) < 90f) v.Y = v.Y >= 0 ? 90f : -90f;
        ball.Body.Velocity = v / v.Length() * BallSpeed;

        if (ball.Y > 620f) LoseLife();
    }

    void Launch()
    {
        if (launched || gameOver) return;
        launched = true;
        ball.SetVelocity(-120f + (float)rnd.NextDouble() * 240f, -BallSpeed);
        Registry.Set("message", "");
    }

    void OnPaddle()
    {
        float offset = (ball.X - paddle.X) / 55f;                                       // -1 (left edge) .. 1 (right edge)
        ball.SetVelocity(offset * 320f, -MathF.Abs(ball.Body!.VelocityY));
        Sound.Play("bounce");
    }

    void OnBrick(Sprite brick)
    {
        brick.DisableBody(false, false);
        Tweens.Add(new TweenConfig { Targets = brick, Alpha = 0f, Scale = 1.2f, Duration = 160, OnComplete = brick.Destroy });
        var burst = Add.Particles(brick.X, brick.Y, null, ParticlePresets.Explosion(0xffd27f));
        burst.Explode(10);
        Time.DelayedCall(700, () => burst.Destroy());
        Sound.Play("brick");
        Cameras.Main.Shake(60, 0.004f);

        Registry.Set("score", Registry.Get<int>("score") + 10);
        if (--bricksLeft <= 0) Win();
    }

    void Win()
    {
        gameOver = true;
        ball.SetVelocity(0, 0);
        Registry.Set("message", "YOU WIN!\nPRESS SPACE TO PLAY AGAIN");
        Sound.Play("win");
        Cameras.Main.Flash(400, 0xffffff);
    }

    void LoseLife()
    {
        lives--;
        Registry.Set("lives", lives);
        Sound.Play("lose");
        Cameras.Main.Shake(200, 0.01f);
        launched = false;
        if (lives <= 0)
        {
            gameOver = true;
            Registry.Set("message", "GAME OVER\nPRESS SPACE TO TRY AGAIN");
        }
        else Registry.Set("message", "PRESS SPACE OR CLICK TO LAUNCH");
    }
}

/// <summary>Score, lives and messages: listens to the shared Registry, so it knows nothing about the game scene.</summary>
public sealed class HudScene : GameScene
{
    Text score = null!, lives = null!, message = null!;

    public HudScene() : base("Hud") { }

    public override void Create()
    {
        var style = new TextStyle { FontSize = 24, Stroke = "#000000", StrokeThickness = 2 };
        score = Add.Text(16, 12, "SCORE 0", style);
        lives = Add.Text(784, 12, "LIVES 3", style).SetOrigin(1f, 0f);
        message = Add.Text(400, 330, "", new TextStyle
        {
            FontSize = 24, Color = "#ffe08a", Stroke = "#000000", StrokeThickness = 2, Align = "center", WordWrapWidth = 700
        }).SetOrigin(0.5f);

        Registry.Events.On("changedata-score", a => score.SetText("SCORE " + a[0]));
        Registry.Events.On("changedata-lives", a => lives.SetText("LIVES " + a[0]));
        Registry.Events.On("changedata-message", a => message.SetText((string?)a[0] ?? ""));

        score.SetText("SCORE " + Registry.Get<int>("score"));
        lives.SetText("LIVES " + Registry.Get<int>("lives", 3));
        message.SetText(Registry.Get<string>("message", ""));
    }
}
