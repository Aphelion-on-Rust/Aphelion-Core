using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;

namespace Aphelion.Imaging;

/// <summary>Packs many small textures into one big one (fewer draw calls) and gives you a sprite per name.</summary>
public sealed class TextureAtlas
{
    readonly Dictionary<string, Sprite> _sprites = new();

    public Texture2D Texture { get; }
    public IReadOnlyDictionary<string, Sprite> Sprites => _sprites;
    public Sprite this[string name] => _sprites.TryGetValue(name, out var s) ? s : throw new KeyNotFoundException($"Atlas has no sprite '{name}'.");

    TextureAtlas(Texture2D tex) { Texture = tex; }

    /// <summary>
    /// Shelf-packs the images into the smallest power-of-two square (up to <paramref name="maxSize"/>).
    /// <paramref name="padding"/> transparent pixels separate neighbours (avoids bleeding with bilinear filtering).
    /// </summary>
    public static TextureAtlas Pack(IEnumerable<(string name, Texture2D texture)> items, int maxSize = 2048, int padding = 1,
        float pixelsPerUnit = 16f, Vector2? pivot = null)
    {
        var list = items.OrderByDescending(i => i.texture.Height).ThenByDescending(i => i.texture.Width).ToList();
        if (list.Count == 0) throw new ArgumentException("Nothing to pack.");
        if (list.Select(i => i.name).Distinct().Count() != list.Count) throw new ArgumentException("Sprite names must be unique.");

        for (int size = 64; size <= maxSize; size *= 2)
        {
            var placed = TryPlace(list, size, padding);
            if (placed == null) continue;

            var atlas = new Texture2D(size, size) { Name = "Atlas", Filter = FilterMode.Point };
            var result = new TextureAtlas(atlas);
            for (int i = 0; i < list.Count; i++)
            {
                var (name, tex) = list[i];
                var (px, py) = placed[i];
                for (int y = 0; y < tex.Height; y++)
                    Array.Copy(tex.Pixels, y * tex.Width * 4, atlas.Pixels, ((py + y) * size + px) * 4, tex.Width * 4);
                var uv = new Vector4((float)px / size, (float)py / size, (float)tex.Width / size, (float)tex.Height / size);
                result._sprites[name] = new Sprite(atlas, uv, new Vector2(tex.Width, tex.Height), pivot ?? new Vector2(0.5f, 0.5f)) { PixelsPerUnit = pixelsPerUnit };
            }
            atlas.MarkChanged();
            return result;
        }
        throw new InvalidOperationException($"Images do not fit into {maxSize}x{maxSize}.");
    }

    static List<(int x, int y)>? TryPlace(List<(string name, Texture2D texture)> list, int size, int pad)
    {
        var pos = new List<(int, int)>();
        int x = pad, y = pad, rowH = 0;
        foreach (var (_, tex) in list)
        {
            int w = tex.Width, h = tex.Height;
            if (w + pad * 2 > size || h + pad * 2 > size) return null;
            if (x + w + pad > size) { x = pad; y += rowH + pad; rowH = 0; }
            if (y + h + pad > size) return null;
            pos.Add((x, y));
            x += w + pad; rowH = Math.Max(rowH, h);
        }
        return pos;
    }
}
