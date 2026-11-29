using System;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

public enum FilterMode { Point, Bilinear, Trilinear }
public enum WrapMode { Clamp, Repeat, Mirror }

/// <summary>CPU-side RGBA8 texture. Render backends upload <see cref="Pixels"/> to the GPU.</summary>
public sealed class Texture2D
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; set; } = "Texture";
    public int Width { get; }
    public int Height { get; }
    /// <summary>Row-major RGBA, 4 bytes per pixel, row 0 = top.</summary>
    public byte[] Pixels { get; }
    public FilterMode Filter { get; set; } = FilterMode.Bilinear;
    public WrapMode Wrap { get; set; } = WrapMode.Clamp;
    /// <summary>Bumped whenever pixels change so a backend can re-upload.</summary>
    public int Revision { get; private set; }
    /// <summary>Call after writing to <see cref="Pixels"/> directly so the GPU copy is refreshed.</summary>
    public void MarkChanged() => Revision++;

    public Texture2D(int width, int height, byte[]? pixels = null)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        Width = width; Height = height;
        Pixels = pixels ?? new byte[width * height * 4];
        if (Pixels.Length != width * height * 4) throw new ArgumentException("Pixel buffer size mismatch.");
    }

    public static Texture2D FromColor(Color c, int size = 4)
    {
        var t = new Texture2D(size, size) { Name = "Solid" };
        t.Fill(c);
        return t;
    }

    public static Texture2D Checkerboard(int size = 64, int cell = 8, Color? a = null, Color? b = null)
    {
        var ca = a ?? Color.White; var cb = b ?? Color.Gray;
        var t = new Texture2D(size, size) { Name = "Checker", Filter = FilterMode.Point, Wrap = WrapMode.Repeat };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                t.SetPixel(x, y, ((x / cell + y / cell) & 1) == 0 ? ca : cb);
        return t;
    }

    public void Fill(Color c) { for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) SetPixel(x, y, c); }

    public void SetPixel(int x, int y, Color c)
    {
        int i = (y * Width + x) * 4;
        Pixels[i] = ToByte(c.R); Pixels[i + 1] = ToByte(c.G); Pixels[i + 2] = ToByte(c.B); Pixels[i + 3] = ToByte(c.A);
        Revision++;
    }

    public Color GetPixel(int x, int y)
    {
        int i = (Math.Clamp(y, 0, Height - 1) * Width + Math.Clamp(x, 0, Width - 1)) * 4;
        return Color.FromBytes(Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
    }

    public static Texture2D FromPng(byte[] data, string name = "png") => Aphelion.Imaging.PngCodec.Decode(data, name);
    public static Texture2D Load(string path) => Aphelion.Assets.Texture(path);
    public byte[] ToPng() => Aphelion.Imaging.PngCodec.Encode(this);
    public void SavePng(string path) => System.IO.File.WriteAllBytes(path, ToPng());

    static byte ToByte(float f) => (byte)Math.Clamp((int)MathF.Round(f * 255f), 0, 255);
}
