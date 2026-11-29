using System.Collections.Generic;
using System.Numerics;

namespace Aphelion.Rendering;

/// <summary>A rectangular region of a texture with a pivot, used by <see cref="SpriteRenderer"/>.</summary>
public sealed class Sprite
{
    public Texture2D Texture { get; }
    /// <summary>Normalized UV rect: X,Y = min corner (top-left origin), Z,W = width,height.</summary>
    public Vector4 UvRect { get; }
    public Vector2 PixelSize { get; }
    /// <summary>Normalized pivot inside the sprite. (0.5, 0) = bottom-center, ideal for isometric props.</summary>
    public Vector2 Pivot { get; set; }
    public float PixelsPerUnit { get; set; } = 100f;
    public Vector2 WorldSize => PixelSize / PixelsPerUnit;

    public Sprite(Texture2D texture, Vector4? uvRect = null, Vector2? pixelSize = null, Vector2? pivot = null)
    {
        Texture = texture;
        UvRect = uvRect ?? new Vector4(0, 0, 1, 1);
        PixelSize = pixelSize ?? new Vector2(texture.Width * UvRect.Z, texture.Height * UvRect.W);
        Pivot = pivot ?? new Vector2(0.5f, 0.5f);
    }

    /// <summary>Slice a texture into a cols x rows grid of equal sprites (row-major, top-left first).</summary>
    public static List<Sprite> SliceGrid(Texture2D tex, int cols, int rows, Vector2? pivot = null)
    {
        var list = new List<Sprite>(cols * rows);
        float w = 1f / cols, h = 1f / rows;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                list.Add(new Sprite(tex, new Vector4(c * w, r * h, w, h),
                    new Vector2(tex.Width * w, tex.Height * h), pivot));
        return list;
    }
}
