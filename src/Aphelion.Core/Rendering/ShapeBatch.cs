using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

/// <summary>
/// Draws filled rectangles and discs (any size, rotation, color) as sprites. Used by debug drawing and Phaser-style
/// <c>Graphics</c>. Coordinates are local to the entity (Y up).
/// </summary>
public sealed class ShapeBatch : Component
{
    enum Kind { Rect, Disc }
    struct Cmd { public Kind Kind; public Vector2 Center, Size; public float Rotation; public Color Color; }

    readonly List<Cmd> _cmds = new();

    /// <summary>1x1-pixel white sprite (center pivot) used for rectangles.</summary>
    public Sprite? White { get; set; }
    /// <summary>Soft-edged white disc sprite (center pivot) used for circles.</summary>
    public Sprite? Disc { get; set; }
    public int SortingLayer { get; set; } = 6;
    public int OrderInLayer { get; set; }
    public int Count => _cmds.Count;

    public void Clear() => _cmds.Clear();
    public void Rect(Vector2 center, Vector2 size, float rotationRadians, Color color) =>
        _cmds.Add(new Cmd { Kind = Kind.Rect, Center = center, Size = size, Rotation = rotationRadians, Color = color });
    public void Circle(Vector2 center, float radius, Color color) =>
        _cmds.Add(new Cmd { Kind = Kind.Disc, Center = center, Size = new Vector2(radius * 2f), Color = color });

    internal void AppendSprites(List<SpriteDrawItem> list)
    {
        if (White == null || Disc == null || _cmds.Count == 0) return;
        var world = Transform.WorldMatrix;
        float depth = world.Translation.Z;
        foreach (var c in _cmds)
        {
            var local = Matrix4x4.CreateRotationZ(c.Rotation) * Matrix4x4.CreateTranslation(c.Center.X, c.Center.Y, 0f);
            list.Add(new SpriteDrawItem
            {
                Sprite = c.Kind == Kind.Rect ? White : Disc, World = local * world, Size = c.Size, Tint = c.Color,
                SortingLayer = SortingLayer, Order = OrderInLayer, Depth = depth
            });
        }
    }
}
