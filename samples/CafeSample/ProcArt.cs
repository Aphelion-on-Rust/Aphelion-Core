using System;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;

namespace CafeSample;

/// <summary>Code-generated pixel art, so the sample needs no asset files.</summary>
static class ProcArt
{
    public const float Ppu = 32f; // 64x32 px tile = 2x1 world units

    static bool Inside(Vector2 p, params Vector2[] poly)
    {
        float sign = 0;
        for (int i = 0; i < poly.Length; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Length];
            float c = (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
            if (c == 0) continue;
            if (sign == 0) sign = MathF.Sign(c); else if (MathF.Sign(c) != sign) return false;
        }
        return true;
    }

    static Color Shade(Color c, float k) => new(c.R * k, c.G * k, c.B * k, c.A);

    public static Sprite FloorTile(Color a, Color b)
    {
        var t = new Texture2D(64, 32) { Name = "FloorTile", Filter = FilterMode.Point };
        for (int y = 0; y < 32; y++)
            for (int x = 0; x < 64; x++)
            {
                float d = MathF.Abs(x + 0.5f - 32) / 32f + MathF.Abs(y + 0.5f - 16) / 16f;
                if (d > 1f) continue;
                t.SetPixel(x, y, d > 0.92f ? Shade(a, 0.8f) : Color.Lerp(a, b, ((x / 8 + y / 4) & 1) * 0.35f));
            }
        return new Sprite(t, pivot: new Vector2(0.5f, 0.5f)) { PixelsPerUnit = Ppu };
    }

    /// <summary>Isometric block for a footprint of fw x fh cells and a height in pixels. Pivot = center of the ground footprint.</summary>
    public static Sprite Block(int fw, int fh, int heightPx, Color top)
    {
        int W = (fw + fh) * 32, H = (fw + fh) * 16 + heightPx;
        var tex = new Texture2D(W, H) { Name = $"Block{fw}x{fh}", Filter = FilterMode.Point };
        var p0 = new Vector2(fh * 32, 0);
        var px = p0 + new Vector2(fw * 32, fw * 16);
        var py = p0 + new Vector2(-fh * 32, fh * 16);
        var pxy = new Vector2(fw * 32, (fw + fh) * 16);
        var down = new Vector2(0, heightPx);
        Color left = Shade(top, 0.72f), right = Shade(top, 0.52f);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                if (Inside(p, p0, px, pxy, py)) tex.SetPixel(x, y, top);
                else if (Inside(p, py, pxy, pxy + down, py + down)) tex.SetPixel(x, y, left);
                else if (Inside(p, px, pxy, pxy + down, px + down)) tex.SetPixel(x, y, right);
            }
        float cx = fh * 32 + (fw - fh) * 16, cy = (fw + fh) * 8 + heightPx;
        return new Sprite(tex, pivot: new Vector2(cx / W, 1f - cy / H)) { PixelsPerUnit = Ppu };
    }

    /// <summary>A small chibi-style character: pivot at the feet.</summary>
    public static Sprite Character(Color body, Color hair)
    {
        const int W = 20, H = 34;
        var tex = new Texture2D(W, H) { Name = "Character", Filter = FilterMode.Point };
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float hx = x + 0.5f - 10, hy = y + 0.5f - 9;
                if (hx * hx + hy * hy <= 8.5f * 8.5f) { tex.SetPixel(x, y, hy < -2 ? hair : new Color(1f, 0.85f, 0.72f)); continue; }
                if (y >= 17 && y < 31 && MathF.Abs(x + 0.5f - 10) <= 6 - (y - 17) * 0.1f) tex.SetPixel(x, y, body);
                else if (y >= 31 && (x >= 5 && x < 9 || x >= 11 && x < 15)) tex.SetPixel(x, y, Shade(body, 0.5f));
            }
        return new Sprite(tex, pivot: new Vector2(0.5f, 0f)) { PixelsPerUnit = Ppu };
    }
}
