using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;
using Aphelion.Tilemaps;

namespace PlatformerSample;

/// <summary>Code-generated 16x16 pixel art (swap for PNGs via Assets.Texture / Assets.SpriteSheet when you have real art).</summary>
static class Art
{
    public const float Ppu = 16f;
    static Color C(int r, int g, int b) => Color.FromBytes((byte)r, (byte)g, (byte)b);

    public static TileSet MakeTileSet()
    {
        var t = new Texture2D(64, 16) { Name = "Tiles", Filter = FilterMode.Point };
        var rng = new Random(3);
        for (int tile = 0; tile < 3; tile++)
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    Color c;
                    int n = rng.Next(-8, 9);
                    if (tile == 0) c = C(121 + n, 85 + n, 58 + n);                                   // dirt
                    else if (tile == 1) c = y < 4 ? C(88 + n, 170 + n, 70 + n) : C(121 + n, 85 + n, 58 + n); // grass top
                    else c = (y % 8 == 0 || (x + (y / 8) * 8) % 16 == 0) ? C(110, 60, 50) : C(178 + n, 92 + n, 72 + n); // brick
                    t.SetPixel(tile * 16 + x, y, c);
                }
        return new TileSet(t, 16, 16, Ppu);
    }

    static void Rect(Texture2D t, int ox, int x0, int y0, int w, int h, Color c)
    {
        for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + w; x++) t.SetPixel(ox + x, y, c);
    }

    /// <summary>One player frame. legPhase 0..3 animates the run cycle; jump tucks the legs.</summary>
    static void PlayerFrame(Texture2D t, int index, int legPhase, bool jump, int bob)
    {
        int ox = index * 16;
        var skin = C(255, 214, 170); var shirt = C(70, 130, 220); var pants = C(60, 60, 110); var hair = C(70, 40, 20);
        Rect(t, ox, 5, 3 + bob, 6, 5, skin);        // head
        Rect(t, ox, 5, 2 + bob, 6, 2, hair);        // hair
        Rect(t, ox, 7, 5 + bob, 1, 1, C(0, 0, 0));  // eye
        Rect(t, ox, 4, 8 + bob, 8, 4, shirt);       // torso
        if (jump) { Rect(t, ox, 4, 12, 3, 2, pants); Rect(t, ox, 9, 12, 3, 2, pants); Rect(t, ox, 3, 5 + bob, 1, 3, skin); Rect(t, ox, 12, 5 + bob, 1, 3, skin); }
        else
        {
            int a = new[] { 0, 2, 0, -2 }[legPhase % 4];
            Rect(t, ox, 5 + a, 12, 2, 4, pants);
            Rect(t, ox, 9 - a, 12, 2, 4, pants);
        }
    }

    public static (SpriteClip idle, SpriteClip run, SpriteClip jump) PlayerClips()
    {
        var t = new Texture2D(16 * 8, 16) { Name = "Player", Filter = FilterMode.Point };
        PlayerFrame(t, 0, 0, false, 0); PlayerFrame(t, 1, 0, false, 1);               // idle
        for (int i = 0; i < 4; i++) PlayerFrame(t, 2 + i, i, false, i % 2 == 0 ? 0 : 1); // run
        PlayerFrame(t, 6, 0, true, 0);                                                    // jump
        var sprites = Sprite.SliceGrid(t, 8, 1, new Vector2(0.5f, 0f));
        foreach (var s in sprites) s.PixelsPerUnit = Ppu;
        return (new SpriteClip("idle", new[] { sprites[0], sprites[1] }, 2.5f),
                new SpriteClip("run", new[] { sprites[2], sprites[3], sprites[4], sprites[5] }, 12f),
                new SpriteClip("jump", new[] { sprites[6] }, 1f, loop: false));
    }

    public static SpriteClip CoinClip()
    {
        var t = new Texture2D(8 * 4, 8) { Name = "Coin", Filter = FilterMode.Point };
        int[] halfWidths = { 3, 2, 1, 2 };
        for (int f = 0; f < 4; f++)
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    float dx = x + 0.5f - 4, dy = y + 0.5f - 4;
                    float hw = halfWidths[f] + 0.5f;
                    if ((dx * dx) / (hw * hw) + (dy * dy) / 12.25f <= 1f)
                        t.SetPixel(f * 8 + x, y, Math.Abs(dx) < 1f && Math.Abs(dy) < 2f ? C(255, 240, 120) : C(240, 190, 30));
                }
        var sprites = Sprite.SliceGrid(t, 4, 1, new Vector2(0.5f, 0.5f));
        foreach (var s in sprites) s.PixelsPerUnit = Ppu;
        return new SpriteClip("spin", sprites, 8f);
    }

    public static Sprite Cloud()
    {
        var t = new Texture2D(48, 16) { Name = "Cloud", Filter = FilterMode.Point };
        foreach (var (cx, cy, r) in new[] { (12, 9, 7), (24, 7, 8), (36, 9, 6), (24, 11, 6) })
            for (int y = 0; y < 16; y++) for (int x = 0; x < 48; x++)
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) t.SetPixel(x, y, new Color(1, 1, 1, 0.85f));
        return new Sprite(t, pivot: new Vector2(0.5f, 0.5f)) { PixelsPerUnit = Ppu };
    }
}
