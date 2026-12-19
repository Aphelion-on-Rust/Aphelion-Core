using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

public struct MeshDrawItem
{
    public Mesh Mesh;
    public Material Material;
    public Matrix4x4 World;
    /// <summary>Cosine-convolved SH, ready for the shader (uAmbientSH).</summary>
    public SphericalHarmonics9 Ambient;
    public bool CastShadows, ReceiveShadows;
}

public struct SpriteDrawItem
{
    public Sprite Sprite;
    public Material? Material;
    public Matrix4x4 World;
    public Vector2 Size;
    /// <summary>Overrides <see cref="Sprite.Pivot"/> for this draw (per-object origin).</summary>
    public Vector2? PivotOverride;
    public Color Tint;
    public bool FlipX, FlipY;
    public int SortingLayer, Order;
    public float Depth;
}

public struct LightData
{
    public LightType Type;
    public Vector3 Position;
    /// <summary>Direction the light points (spot/directional).</summary>
    public Vector3 Direction;
    /// <summary>Color * intensity.</summary>
    public Vector3 Radiance;
    public float Range;
    public float SpotOuterCos, SpotInnerCos;
    public bool CastShadows;
}

/// <summary>Everything a backend needs to draw one frame. Rebuilt every frame by <see cref="RenderSystem"/>.</summary>
public sealed class RenderFrame
{
    public Camera? Camera;
    public Matrix4x4 View = Matrix4x4.Identity, Projection = Matrix4x4.Identity, ViewProjection = Matrix4x4.Identity;
    public Vector3 CameraPosition;
    public Color ClearColor = Color.Black;
    /// <summary>False for overlay scenes that must draw on top of what is already on screen.</summary>
    public bool ClearColorEnabled = true;
    /// <summary>Viewport on the window (x, y, w, h in 0..1, origin bottom-left). Anything other than the full window uses scissoring.</summary>
    public Vector4 ViewportRect = new(0f, 0f, 1f, 1f);
    public long FrameIndex;
    public readonly List<MeshDrawItem> Meshes = new();
    /// <summary>Sorted back-to-front by (layer, order, depth).</summary>
    public readonly List<SpriteDrawItem> Sprites = new();
    public readonly List<LightData> Lights = new();
    /// <summary>Post-processing chain copied from the camera (empty = draw straight to the screen).</summary>
    public readonly List<Material> PostEffects = new();
    /// <summary>Screen-space sprites in pixels (origin top-left, y in [-height, 0]). Drawn last with an orthographic pixel matrix.</summary>
    public readonly List<SpriteDrawItem> Overlay = new();
    public readonly List<ReflectionProbe> ReflectionProbes = new();

    public void Clear()
    {
        Meshes.Clear(); Sprites.Clear(); Overlay.Clear(); PostEffects.Clear(); Lights.Clear(); ReflectionProbes.Clear();
    }
}
