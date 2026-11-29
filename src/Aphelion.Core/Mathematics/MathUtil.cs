using System;
using System.Numerics;

namespace Aphelion.Mathematics;

/// <summary>Small math helpers that System.Numerics does not provide.</summary>
public static class MathUtil
{
    public const float Epsilon = 1e-6f;
    public const float Pi = MathF.PI;
    public const float Deg2Rad = MathF.PI / 180f;
    public const float Rad2Deg = 180f / MathF.PI;

    public static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    public static float Saturate(float v) => Clamp(v, 0f, 1f);
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    public static float InverseLerp(float a, float b, float v) => MathF.Abs(b - a) < Epsilon ? 0f : (v - a) / (b - a);
    public static float SmoothStep(float e0, float e1, float x)
    {
        float t = Saturate(InverseLerp(e0, e1, x));
        return t * t * (3f - 2f * t);
    }
    public static bool Approximately(float a, float b, float eps = 1e-5f) => MathF.Abs(a - b) <= eps;

    /// <summary>Component access by index.</summary>
    public static float Axis(Vector3 v, int i) => i == 0 ? v.X : (i == 1 ? v.Y : v.Z);

    public static Vector3 SafeNormalize(Vector3 v, Vector3 fallback)
    {
        float l2 = v.LengthSquared();
        return l2 < 1e-12f ? fallback : v / MathF.Sqrt(l2);
    }
    public static Vector2 SafeNormalize(Vector2 v, Vector2 fallback)
    {
        float l2 = v.LengthSquared();
        return l2 < 1e-12f ? fallback : v / MathF.Sqrt(l2);
    }

    public static Vector2 Perp(Vector2 v) => new(-v.Y, v.X);
    public static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    public static Vector2 Rotate(Vector2 v, float radians)
    {
        float c = MathF.Cos(radians), s = MathF.Sin(radians);
        return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }

    /// <summary>Any unit vector perpendicular to <paramref name="n"/>.</summary>
    public static Vector3 AnyPerpendicular(Vector3 n)
    {
        Vector3 a = MathF.Abs(n.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY;
        return Vector3.Normalize(Vector3.Cross(n, a));
    }
}
