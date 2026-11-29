using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

public sealed class MeshRenderer : Component
{
    public Mesh? Mesh { get; set; }
    public Material? Material { get; set; }
    public bool CastShadows { get; set; } = true;
    public bool ReceiveShadows { get; set; } = true;
    /// <summary>Static renderers are included in baking and in the ray-traced scene.</summary>
    public bool IsStatic { get; set; }

    // Written by LodGroup.
    internal Mesh? LodMesh;
    internal Material? LodMaterial;
    internal bool LodCulled;

    public Mesh? ActiveMesh => LodMesh ?? Mesh;
    public Material? ActiveMaterial => LodMaterial ?? Material;
    public bool Visible => !LodCulled;

    public Bounds3 WorldBounds
    {
        get
        {
            var m = ActiveMesh;
            if (m == null) return Bounds3.Empty;
            return m.Bounds.Transformed(Transform.WorldMatrix);
        }
    }
}

public sealed class SpriteRenderer : Component
{
    public Sprite? Sprite { get; set; }
    public Color Tint { get; set; } = Color.White;
    public bool FlipX { get; set; }
    public bool FlipY { get; set; }
    public int SortingLayer { get; set; }
    public int OrderInLayer { get; set; }
    public Material? Material { get; set; }
    /// <summary>Optional override of world size (units). Default: Sprite.WorldSize.</summary>
    public Vector2? SizeOverride { get; set; }
    /// <summary>Per-object origin (0..1, Y up) overriding the sprite's own pivot.</summary>
    public Vector2? PivotOverride { get; set; }
    public Vector2 Size => SizeOverride ?? Sprite?.WorldSize ?? Vector2.One;
}
