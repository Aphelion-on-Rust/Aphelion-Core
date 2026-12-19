using System;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

public enum ProjectionMode { Perspective, Orthographic }

public sealed class Camera : Component
{
    public ProjectionMode Projection { get; set; } = ProjectionMode.Orthographic;
    /// <summary>Vertical field of view in degrees (perspective).</summary>
    public float FieldOfView { get; set; } = 60f;
    /// <summary>Half of the visible height in world units (orthographic).</summary>
    public float OrthographicSize { get; set; } = 5f;
    public float NearClip { get; set; } = 0.1f;
    public float FarClip { get; set; } = 1000f;
    /// <summary>Set false on a camera of a scene that is drawn on top of another (HUD scenes).</summary>
    public bool ClearEnabled { get; set; } = true;
    public Color ClearColor { get; set; } = new(0.1f, 0.12f, 0.16f, 1f);
    /// <summary>Width / height. Set automatically by the game from its viewport.</summary>
    public float Aspect { get; set; } = 16f / 9f;
    /// <summary>Bitmask over entity layers (bit n = layer n).</summary>
    public uint CullingMask { get; set; } = uint.MaxValue;
    /// <summary>Where on the window this camera draws: (x, y, width, height), each 0..1, origin at the BOTTOM-left.</summary>
    public Vector4 ViewportRect { get; set; } = new(0f, 0f, 1f, 1f);
    /// <summary>Full-screen effects applied in order after the world is drawn (see <see cref="PostFx"/>).</summary>
    public System.Collections.Generic.List<Material> PostEffects { get; } = new();

    public Matrix4x4 ViewMatrix
    {
        get
        {
            var q = Transform.WorldRotation;
            return Matrix4x4.CreateTranslation(-Transform.WorldPosition) *
                   Matrix4x4.CreateFromQuaternion(Quaternion.Inverse(q));
        }
    }

    public Matrix4x4 ProjectionMatrix => Projection == ProjectionMode.Perspective
        ? Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView * MathUtil.Deg2Rad, Aspect, NearClip, FarClip)
        : Matrix4x4.CreateOrthographic(2f * OrthographicSize * Aspect, 2f * OrthographicSize, NearClip, FarClip);

    public Matrix4x4 ViewProjectionMatrix => ViewMatrix * ProjectionMatrix;

    /// <summary>Ray through a normalized viewport point (0,0 = bottom-left, 1,1 = top-right).</summary>
    public Ray3 ViewportPointToRay(Vector2 viewport)
    {
        float nx = viewport.X * 2f - 1f, ny = viewport.Y * 2f - 1f;
        Matrix4x4.Invert(ViewProjectionMatrix, out var inv);
        var near = Vector4.Transform(new Vector4(nx, ny, 0f, 1f), inv);
        var far = Vector4.Transform(new Vector4(nx, ny, 1f, 1f), inv);
        var n = new Vector3(near.X, near.Y, near.Z) / near.W;
        var f = new Vector3(far.X, far.Y, far.Z) / far.W;
        return new Ray3(n, f - n);
    }

    /// <summary>Convert a world position to normalized viewport coords (z = depth in [0,1]).</summary>
    public Vector3 WorldToViewportPoint(Vector3 world)
    {
        var c = Vector4.Transform(new Vector4(world, 1f), ViewProjectionMatrix);
        var ndc = new Vector3(c.X, c.Y, c.Z) / c.W;
        return new Vector3(ndc.X * 0.5f + 0.5f, ndc.Y * 0.5f + 0.5f, ndc.Z);
    }

    /// <summary>
    /// Orthographic cameras: converts window pixels (origin top-left, e.g. <see cref="Input.MousePosition"/>) to world XY.
    /// </summary>
    public Vector2 ScreenToWorld(Vector2 screenPixels, Vector2 viewportPixels)
    {
        var ray = ViewportPointToRay(new Vector2(screenPixels.X / viewportPixels.X, 1f - screenPixels.Y / viewportPixels.Y));
        return new Vector2(ray.Origin.X, ray.Origin.Y);
    }

    /// <summary>Orthographic cameras: world XY to window pixels (origin top-left).</summary>
    public Vector2 WorldToScreen(Vector2 world, Vector2 viewportPixels)
    {
        var v = WorldToViewportPoint(new Vector3(world, 0f));
        return new Vector2(v.X * viewportPixels.X, (1f - v.Y) * viewportPixels.Y);
    }

    /// <summary>For pixel-perfect 2D: choose OrthographicSize so 1 world unit = <paramref name="ppu"/> screen pixels.</summary>
    public void SetPixelsPerUnit(float ppu, int viewportHeightPixels) =>
        OrthographicSize = viewportHeightPixels / (2f * ppu);

    protected internal override void OnAttach()
    {
        Scene.MainCamera ??= this;
    }
}
