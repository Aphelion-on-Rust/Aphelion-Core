using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

public enum LightType { Directional, Point, Spot, Area }
public enum LightMode { Realtime, Baked, Mixed }

/// <summary>
/// Light source. Direction = entity forward (-Z). Directional lights ignore position.
/// Area lights are rectangles in the entity's local XY plane, emitting along forward; they are
/// supported by the baker and approximated as point lights in realtime.
/// </summary>
public sealed class Light : Component
{
    public LightType Type { get; set; } = LightType.Point;
    public Color Color { get; set; } = Color.White;
    public float Intensity { get; set; } = 1f;
    public float Range { get; set; } = 10f;
    /// <summary>Full outer cone angle in degrees (spot).</summary>
    public float SpotAngle { get; set; } = 60f;
    /// <summary>Full inner cone angle in degrees (spot) - full intensity inside.</summary>
    public float InnerSpotAngle { get; set; } = 40f;
    public Vector2 AreaSize { get; set; } = new(1f, 1f);
    public LightMode Mode { get; set; } = LightMode.Realtime;
    /// <summary>Data only in v0.0.1: shadow maps arrive with the first GPU backend.</summary>
    public bool CastShadows { get; set; } = true;
    public int ShadowResolution { get; set; } = 1024;
    public float ShadowBias { get; set; } = 0.005f;
    public uint CullingMask { get; set; } = uint.MaxValue;

    public Vector3 Direction => Transform.Forward;
    public Vector3 Radiance => Color.ToVector3() * Intensity;

    public static Light CreateDirectional(Scene scene, string name = "Directional Light", float pitchDeg = -50f, float yawDeg = 30f, float intensity = 1f)
    {
        var e = scene.CreateEntity(name);
        e.Transform.LocalRotation = Quaternion.CreateFromYawPitchRoll(yawDeg * MathUtil.Deg2Rad, pitchDeg * MathUtil.Deg2Rad, 0);
        var l = e.AddComponent<Light>();
        l.Type = LightType.Directional; l.Intensity = intensity;
        return l;
    }

    public static Light CreatePoint(Scene scene, Vector3 pos, Color color, float intensity = 1f, float range = 10f, string name = "Point Light")
    {
        var e = scene.CreateEntity(name, pos);
        var l = e.AddComponent<Light>();
        l.Type = LightType.Point; l.Color = color; l.Intensity = intensity; l.Range = range;
        return l;
    }

    public static Light CreateSpot(Scene scene, Vector3 pos, Vector3 target, Color color, float intensity = 1f,
        float range = 15f, float spotAngle = 60f, string name = "Spot Light")
    {
        var e = scene.CreateEntity(name, pos);
        e.Transform.LookAt(target, Vector3.UnitY);
        var l = e.AddComponent<Light>();
        l.Type = LightType.Spot; l.Color = color; l.Intensity = intensity; l.Range = range;
        l.SpotAngle = spotAngle; l.InnerSpotAngle = spotAngle * 0.7f;
        return l;
    }
}
