using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

public sealed class LodLevel
{
    /// <summary>Use this level while the object's screen-relative height is &gt;= this value (0..1).</summary>
    public float ScreenRelativeHeight { get; set; }
    public Mesh Mesh { get; set; }
    public Material? Material { get; set; }

    public LodLevel(float screenRelativeHeight, Mesh mesh, Material? material = null)
    {
        ScreenRelativeHeight = screenRelativeHeight; Mesh = mesh; Material = material;
    }
}

/// <summary>
/// Level-of-detail selection. Levels must be ordered from highest to lowest detail
/// (descending thresholds). Drives the sibling <see cref="MeshRenderer"/>.
/// </summary>
public sealed class LodGroup : Component
{
    public List<LodLevel> Levels { get; } = new();
    /// <summary>World-space height of the object used to compute screen-relative size. 0 = use mesh bounds.</summary>
    public float WorldSize { get; set; }
    /// <summary>Below this screen height the object is culled entirely. Negative = never cull.</summary>
    public float CullBelow { get; set; } = 0.01f;
    /// <summary>Dead zone to prevent flicker at thresholds.</summary>
    public float Hysteresis { get; set; } = 0.02f;
    /// <summary>Bias multiplier on distance (like Unity's LOD bias; &gt;1 favours lower detail).</summary>
    public float DistanceBias { get; set; } = 1f;

    public int CurrentLevel { get; private set; }
    public bool Culled { get; private set; }
    /// <summary>Force a level (-1 = automatic).</summary>
    public int ForcedLevel { get; set; } = -1;

    public static float ComputeScreenRelativeHeight(Camera cam, Vector3 worldPos, float worldSize, float distanceBias = 1f)
    {
        if (cam.Projection == ProjectionMode.Orthographic)
            return worldSize / (2f * cam.OrthographicSize);
        float dist = MathF.Max(Vector3.Distance(cam.Transform.WorldPosition, worldPos) * distanceBias, 1e-4f);
        float halfTan = MathF.Tan(cam.FieldOfView * MathUtil.Deg2Rad * 0.5f);
        return worldSize / (2f * dist * halfTan);
    }

    /// <summary>Picks a level for the given screen height. Returns -1 when culled. Updates hysteresis state.</summary>
    public int Evaluate(float screenHeight)
    {
        if (Levels.Count == 0) return -1;
        if (ForcedLevel >= 0) { Culled = false; return CurrentLevel = Math.Min(ForcedLevel, Levels.Count - 1); }

        if (CullBelow >= 0f)
        {
            // Once culled, require a small margin above the threshold to reappear.
            float thr = Culled ? CullBelow + Hysteresis * 0.5f : CullBelow;
            if (screenHeight < thr) { Culled = true; return -1; }
        }
        Culled = false;

        int candidate = Levels.Count - 1;
        for (int i = 0; i < Levels.Count; i++)
            if (screenHeight >= Levels[i].ScreenRelativeHeight) { candidate = i; break; }

        int cur = Math.Clamp(CurrentLevel, 0, Levels.Count - 1);
        if (candidate > cur && screenHeight > Levels[cur].ScreenRelativeHeight - Hysteresis) candidate = cur;     // downgrade needs margin
        else if (candidate < cur && screenHeight < Levels[candidate].ScreenRelativeHeight + Hysteresis) candidate = cur; // upgrade needs margin
        return CurrentLevel = candidate;
    }

    protected internal override void LateUpdate(float dt)
    {
        var cam = Scene.MainCamera;
        var mr = Entity.GetComponent<MeshRenderer>();
        if (cam == null || mr == null || Levels.Count == 0) return;

        float size = WorldSize > 0 ? WorldSize : (mr.Mesh != null ? mr.Mesh.Bounds.Size.Y * Transform.LossyScale.Y : 1f);
        float h = ComputeScreenRelativeHeight(cam, Transform.WorldPosition, size, DistanceBias);
        int lvl = Evaluate(h);
        if (lvl < 0) { mr.LodCulled = true; return; }
        mr.LodCulled = false;
        mr.LodMesh = Levels[lvl].Mesh;
        mr.LodMaterial = Levels[lvl].Material;
    }
}
