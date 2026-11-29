using System;
using System.Numerics;

namespace Aphelion.Mathematics;

/// <summary>Linear-space RGBA color, components nominally in [0,1].</summary>
public readonly struct Color : IEquatable<Color>
{
    public readonly float R, G, B, A;

    public Color(float r, float g, float b, float a = 1f) { R = r; G = g; B = b; A = a; }

    public static Color White => new(1, 1, 1, 1);
    public static Color Black => new(0, 0, 0, 1);
    public static Color Transparent => new(0, 0, 0, 0);
    public static Color Red => new(1, 0, 0, 1);
    public static Color Green => new(0, 1, 0, 1);
    public static Color Blue => new(0, 0, 1, 1);
    public static Color Yellow => new(1, 1, 0, 1);
    public static Color Gray => new(0.5f, 0.5f, 0.5f, 1);

    public static Color FromBytes(byte r, byte g, byte b, byte a = 255) => new(r / 255f, g / 255f, b / 255f, a / 255f);

    /// <summary>0xRRGGBBAA</summary>
    public static Color FromHex(uint rgba) =>
        FromBytes((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);

    public static Color Lerp(Color a, Color b, float t) =>
        new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);

    public Vector3 ToVector3() => new(R, G, B);
    public Vector4 ToVector4() => new(R, G, B, A);
    public static Color FromVector3(Vector3 v, float a = 1f) => new(v.X, v.Y, v.Z, a);
    public Color WithAlpha(float a) => new(R, G, B, a);

    public static Color operator *(Color c, float f) => new(c.R * f, c.G * f, c.B * f, c.A);
    public static Color operator *(Color a, Color b) => new(a.R * b.R, a.G * b.G, a.B * b.B, a.A * b.A);
    public static Color operator +(Color a, Color b) => new(a.R + b.R, a.G + b.G, a.B + b.B, a.A + b.A);

    public bool Equals(Color o) => R == o.R && G == o.G && B == o.B && A == o.A;
    public override bool Equals(object? obj) => obj is Color c && Equals(c);
    public override int GetHashCode() => HashCode.Combine(R, G, B, A);
    public static bool operator ==(Color a, Color b) => a.Equals(b);
    public static bool operator !=(Color a, Color b) => !a.Equals(b);
    public override string ToString() => $"RGBA({R:0.###}, {G:0.###}, {B:0.###}, {A:0.###})";
}
