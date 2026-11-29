using System;
using System.Collections.Generic;

namespace Aphelion.Rendering;

public enum ShaderPropertyType { Float, Vector2, Vector3, Vector4, Color, Texture2D, Int }

public sealed record ShaderPropertyDecl(string Name, ShaderPropertyType Type, object? Default = null);

/// <summary>
/// GLSL 3.30 shader program (source only; compiled by the render backend).
/// Matrix convention: upload System.Numerics matrices WITHOUT transposing and use <c>M * v</c> in GLSL.
/// </summary>
public sealed class ShaderProgram
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; }
    public string VertexSource { get; }
    public string FragmentSource { get; }
    public IReadOnlyList<ShaderPropertyDecl> Properties { get; }
    /// <summary>True when the shader reads the light + probe uniforms.</summary>
    public bool UsesLighting { get; init; }

    public ShaderProgram(string name, string vertex, string fragment, IEnumerable<ShaderPropertyDecl>? props = null)
    {
        Name = name; VertexSource = vertex; FragmentSource = fragment;
        Properties = new List<ShaderPropertyDecl>(props ?? Array.Empty<ShaderPropertyDecl>());
    }
}
