using System;
using System.Collections.Generic;
using System.IO;
using Aphelion.Imaging;
using Aphelion.Rendering;

namespace Aphelion;

/// <summary>
/// Loads files relative to <see cref="Root"/> (defaults to the app folder; `aphelion dev` points it at your project folder,
/// so assets are read straight from disk and changes to .png/.json/.txt/.glsl files trigger a reload).
/// </summary>
public static class Assets
{
    static readonly Dictionary<string, (DateTime stamp, Texture2D tex)> _textures = new();

    public static string Root { get; set; } = AppContext.BaseDirectory;

    public static string Resolve(string relative) =>
        Path.IsPathRooted(relative) ? relative : Path.GetFullPath(Path.Combine(Root, relative));

    public static bool Exists(string relative) => File.Exists(Resolve(relative));
    public static string ReadText(string relative) => File.ReadAllText(Resolve(relative));
    public static byte[] ReadBytes(string relative) => File.ReadAllBytes(Resolve(relative));

    /// <summary>Loads (and caches) a PNG texture. Re-reads the file if it changed on disk.</summary>
    public static Texture2D Texture(string relative, FilterMode filter = FilterMode.Point)
    {
        string path = Resolve(relative);
        var stamp = File.GetLastWriteTimeUtc(path);
        if (_textures.TryGetValue(path, out var e) && e.stamp == stamp) return e.tex;
        var tex = PngCodec.Decode(File.ReadAllBytes(path), Path.GetFileName(path));
        tex.Filter = filter;
        _textures[path] = (stamp, tex);
        return tex;
    }

    /// <summary>Convenience: load a sprite sheet and slice it into a grid of sprites.</summary>
    public static List<Sprite> SpriteSheet(string relative, int tileWidth, int tileHeight, float pixelsPerUnit = 16f, System.Numerics.Vector2? pivot = null)
    {
        var tex = Texture(relative);
        var list = Sprite.SliceGrid(tex, tex.Width / tileWidth, tex.Height / tileHeight, pivot);
        foreach (var s in list) s.PixelsPerUnit = pixelsPerUnit;
        return list;
    }

    public static void ClearCache() => _textures.Clear();
}
