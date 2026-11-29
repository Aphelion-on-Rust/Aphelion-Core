using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

public enum BlendMode { Opaque, AlphaBlend, Additive, Multiply }
public enum CullMode { Back, Front, None }

/// <summary>A shader plus its property values and render state.</summary>
public sealed class Material
{
    readonly Dictionary<string, object> _props = new();

    public string Name { get; set; }
    public ShaderProgram Shader { get; set; }
    public BlendMode Blend { get; set; } = BlendMode.Opaque;
    public CullMode Cull { get; set; } = CullMode.Back;
    public bool ZWrite { get; set; } = true;
    public bool ZTest { get; set; } = true;
    /// <summary>Opaque = 2000, transparent = 3000 (lower renders first).</summary>
    public int RenderQueue { get; set; } = 2000;

    public IReadOnlyDictionary<string, object> Properties => _props;

    public Material(ShaderProgram shader, string name = "Material")
    {
        Shader = shader; Name = name;
        foreach (var p in shader.Properties)
            if (p.Default != null) _props[p.Name] = p.Default;
    }

    public static Material CreateUnlit(Color c, string name = "Unlit") =>
        new(BuiltinShaders.Unlit, name) { Color = c };

    public static Material CreateLit(Color c, string name = "Lit") =>
        new(BuiltinShaders.Lit, name) { Color = c };

    /// <summary>Main tint/albedo color (uniform "uColor").</summary>
    public Color Color
    {
        get => GetColor("uColor", Color.White);
        set => SetColor("uColor", value);
    }

    public Texture2D? MainTexture
    {
        get => GetTexture("uMainTex");
        set => SetTexture("uMainTex", value);
    }

    public void SetFloat(string n, float v) => _props[n] = v;
    public void SetInt(string n, int v) => _props[n] = v;
    public void SetVector2(string n, Vector2 v) => _props[n] = v;
    public void SetVector3(string n, Vector3 v) => _props[n] = v;
    public void SetVector4(string n, Vector4 v) => _props[n] = v;
    public void SetColor(string n, Color v) => _props[n] = v;
    public void SetTexture(string n, Texture2D? t) { if (t == null) _props.Remove(n); else _props[n] = t; }

    public float GetFloat(string n, float def = 0f) => _props.TryGetValue(n, out var o) && o is float f ? f : def;
    public Color GetColor(string n, Color def) => _props.TryGetValue(n, out var o) && o is Color c ? c : def;
    public Texture2D? GetTexture(string n) => _props.TryGetValue(n, out var o) ? o as Texture2D : null;

    public Material Clone()
    {
        var m = new Material(Shader, Name + " (Clone)")
        {
            Blend = Blend, Cull = Cull, ZWrite = ZWrite, ZTest = ZTest, RenderQueue = RenderQueue
        };
        foreach (var kv in _props) m._props[kv.Key] = kv.Value;
        return m;
    }
}
