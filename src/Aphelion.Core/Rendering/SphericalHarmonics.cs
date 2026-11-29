using System;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

/// <summary>
/// Order-2 (9 coefficient) spherical harmonics, RGB. Used for light probes and ambient lighting.
/// Basis ordering: 0=Y00, 1=y, 2=z, 3=x, 4=xy, 5=yz, 6=3z²-1, 7=xz, 8=x²-y².
/// </summary>
public struct SphericalHarmonics9
{
    public Vector3 C0, C1, C2, C3, C4, C5, C6, C7, C8;

    public Vector3 this[int i]
    {
        readonly get => i switch
        {
            0 => C0, 1 => C1, 2 => C2, 3 => C3, 4 => C4, 5 => C5, 6 => C6, 7 => C7, 8 => C8,
            _ => throw new IndexOutOfRangeException()
        };
        set
        {
            switch (i)
            {
                case 0: C0 = value; break; case 1: C1 = value; break; case 2: C2 = value; break;
                case 3: C3 = value; break; case 4: C4 = value; break; case 5: C5 = value; break;
                case 6: C6 = value; break; case 7: C7 = value; break; case 8: C8 = value; break;
                default: throw new IndexOutOfRangeException();
            }
        }
    }

    public static SphericalHarmonics9 Zero => default;

    /// <summary>SH of a constant-radiance environment.</summary>
    public static SphericalHarmonics9 FromConstant(Color c)
    {
        var sh = new SphericalHarmonics9();
        sh.C0 = c.ToVector3() * (MathF.Sqrt(4f * MathF.PI)); // ∫Y00 dω * L
        return sh;
    }

    public static float Basis(int i, Vector3 n) => i switch
    {
        0 => 0.282095f,
        1 => 0.488603f * n.Y,
        2 => 0.488603f * n.Z,
        3 => 0.488603f * n.X,
        4 => 1.092548f * n.X * n.Y,
        5 => 1.092548f * n.Y * n.Z,
        6 => 0.315392f * (3f * n.Z * n.Z - 1f),
        7 => 1.092548f * n.X * n.Z,
        8 => 0.546274f * (n.X * n.X - n.Y * n.Y),
        _ => 0f
    };

    /// <summary>Accumulate one radiance sample. <paramref name="weight"/> = solid angle (4π/N for uniform sampling).</summary>
    public void AddSample(Vector3 dir, Vector3 radiance, float weight)
    {
        for (int i = 0; i < 9; i++) this[i] += radiance * (Basis(i, dir) * weight);
    }

    /// <summary>Raw radiance reconstruction in direction n.</summary>
    public readonly Vector3 EvaluateRadiance(Vector3 n)
    {
        var r = Vector3.Zero;
        for (int i = 0; i < 9; i++) r += this[i] * Basis(i, n);
        return r;
    }

    /// <summary>Applies the cosine-lobe convolution and divides by π, so that
    /// <c>albedo * Evaluate(n)</c> is the diffuse outgoing radiance. This is what the GPU expects.</summary>
    public readonly SphericalHarmonics9 ConvolveCosine()
    {
        var r = new SphericalHarmonics9();
        for (int i = 0; i < 9; i++)
        {
            float band = i == 0 ? 1f : (i < 4 ? 2f / 3f : 0.25f);
            r[i] = this[i] * band;
        }
        return r;
    }

    /// <summary>Diffuse irradiance/π at normal n (raw SH input).</summary>
    public readonly Vector3 EvaluateDiffuse(Vector3 n) => ConvolveCosine().EvaluateRadiance(n);

    public static SphericalHarmonics9 Lerp(in SphericalHarmonics9 a, in SphericalHarmonics9 b, float t)
    {
        var r = new SphericalHarmonics9();
        for (int i = 0; i < 9; i++) r[i] = Vector3.Lerp(a[i], b[i], t);
        return r;
    }

    public static SphericalHarmonics9 operator +(in SphericalHarmonics9 a, in SphericalHarmonics9 b)
    {
        var r = new SphericalHarmonics9();
        for (int i = 0; i < 9; i++) r[i] = a[i] + b[i];
        return r;
    }

    public static SphericalHarmonics9 operator *(in SphericalHarmonics9 a, float s)
    {
        var r = new SphericalHarmonics9();
        for (int i = 0; i < 9; i++) r[i] = a[i] * s;
        return r;
    }
}
