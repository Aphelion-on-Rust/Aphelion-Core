using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Aphelion.Mathematics;

namespace Aphelion.Rendering.ShaderGraphs;

public enum SGType { Float = 1, Vec2 = 2, Vec3 = 3, Vec4 = 4 }
public enum SGInputKind { UV, WorldPosition, WorldNormal, ViewDirection, VertexColor, Time }

/// <summary>Compilation state shared by all nodes of one graph.</summary>
public sealed class SGContext
{
    readonly StringBuilder _body = new();
    readonly Dictionary<SGNode, string> _names = new();
    readonly SortedDictionary<string, string> _uniforms = new();
    readonly List<ShaderPropertyDecl> _props = new();
    int _counter;

    public string Body => _body.ToString();
    public IEnumerable<string> UniformDeclarations => _uniforms.Values;
    public IReadOnlyList<ShaderPropertyDecl> Properties => _props;

    public static string GlslType(SGType t) => t switch
    {
        SGType.Float => "float", SGType.Vec2 => "vec2", SGType.Vec3 => "vec3", _ => "vec4"
    };

    public static string Fmt(float v)
    {
        string s = v.ToString("0.0#####", CultureInfo.InvariantCulture);
        return v < 0 ? "(" + s + ")" : s;
    }

    /// <summary>Returns a GLSL expression (or temp variable name) for the node, emitting dependencies first.</summary>
    public string Ref(SGNode n)
    {
        if (n.Inline) return n.Emit(this);
        if (_names.TryGetValue(n, out var existing)) return existing;
        string expr = n.Emit(this);
        string name = "n" + _counter++;
        _body.AppendLine($"    {GlslType(n.Type)} {name} = {expr};");
        _names[n] = name;
        return name;
    }

    public string As(SGNode n, SGType target) => Cast(Ref(n), n.Type, target);

    public static string Cast(string expr, SGType from, SGType to)
    {
        if (from == to) return expr;
        if (from == SGType.Float) return $"{GlslType(to)}({expr})";
        return (from, to) switch
        {
            (_, SGType.Float) => $"({expr}).x",
            (SGType.Vec2, SGType.Vec3) => $"vec3({expr}, 0.0)",
            (SGType.Vec2, SGType.Vec4) => $"vec4({expr}, 0.0, 1.0)",
            (SGType.Vec3, SGType.Vec2) => $"({expr}).xy",
            (SGType.Vec3, SGType.Vec4) => $"vec4({expr}, 1.0)",
            (SGType.Vec4, SGType.Vec2) => $"({expr}).xy",
            (SGType.Vec4, SGType.Vec3) => $"({expr}).xyz",
            _ => expr
        };
    }

    public void DeclareUniform(string glslType, string name) => _uniforms[name] = $"uniform {glslType} {name};";

    public void DeclareProperty(ShaderPropertyDecl p)
    {
        if (_props.All(x => x.Name != p.Name)) _props.Add(p);
    }
}

public abstract class SGNode
{
    public SGType Type { get; protected set; }
    /// <summary>Inline nodes are substituted as expressions rather than stored in a temp variable.</summary>
    protected internal virtual bool Inline => false;
    protected internal abstract string Emit(SGContext c);
}

public sealed class SGFloat : SGNode
{
    public float Value { get; }
    public SGFloat(float v) { Value = v; Type = SGType.Float; }
    protected internal override bool Inline => true;
    protected internal override string Emit(SGContext c) => SGContext.Fmt(Value);
}

public sealed class SGVectorConst : SGNode
{
    readonly float[] _v;
    public SGVectorConst(params float[] v)
    {
        if (v.Length < 2 || v.Length > 4) throw new ArgumentException("Vector constants have 2..4 components.");
        _v = v; Type = (SGType)v.Length;
    }
    protected internal override bool Inline => true;
    protected internal override string Emit(SGContext c) =>
        $"{SGContext.GlslType(Type)}({string.Join(", ", _v.Select(SGContext.Fmt))})";
}

/// <summary>A material property exposed as a uniform. Defaults are applied by <see cref="Material"/>.</summary>
public sealed class SGProperty : SGNode
{
    public string Name { get; }
    readonly ShaderPropertyDecl _decl;

    public SGProperty(string name, SGType type, ShaderPropertyType propType, object? def)
    {
        Name = name; Type = type; _decl = new ShaderPropertyDecl(name, propType, def);
    }
    protected internal override bool Inline => true;
    protected internal override string Emit(SGContext c)
    {
        c.DeclareUniform(SGContext.GlslType(Type), Name);
        c.DeclareProperty(_decl);
        return Name;
    }
}

public sealed class SGInput : SGNode
{
    public SGInputKind Kind { get; }
    public SGInput(SGInputKind kind)
    {
        Kind = kind;
        Type = kind switch
        {
            SGInputKind.UV => SGType.Vec2,
            SGInputKind.VertexColor => SGType.Vec4,
            SGInputKind.Time => SGType.Float,
            _ => SGType.Vec3
        };
    }
    protected internal override bool Inline => true;
    protected internal override string Emit(SGContext c) => Kind switch
    {
        SGInputKind.UV => "vUV",
        SGInputKind.WorldPosition => "vWorldPos",
        SGInputKind.WorldNormal => "normalize(vWorldNormal)",
        SGInputKind.ViewDirection => "normalize(uCameraPos - vWorldPos)",
        SGInputKind.VertexColor => "vColor",
        _ => "uTime"
    };
}

public sealed class SGSampleTexture : SGNode
{
    readonly string _tex; readonly SGNode _uv;
    public SGSampleTexture(string textureProperty, SGNode uv) { _tex = textureProperty; _uv = uv; Type = SGType.Vec4; }
    protected internal override string Emit(SGContext c)
    {
        c.DeclareUniform("sampler2D", _tex);
        c.DeclareProperty(new ShaderPropertyDecl(_tex, ShaderPropertyType.Texture2D));
        return $"texture({_tex}, {c.As(_uv, SGType.Vec2)})";
    }
}

public sealed class SGBinary : SGNode
{
    readonly char _op; readonly SGNode _a, _b;
    public SGBinary(char op, SGNode a, SGNode b)
    {
        _op = op; _a = a; _b = b;
        Type = (SGType)Math.Max((int)a.Type, (int)b.Type);
    }
    protected internal override string Emit(SGContext c) =>
        $"({c.As(_a, Type)} {_op} {c.As(_b, Type)})";
}

/// <summary>Call of a GLSL built-in function.</summary>
public sealed class SGFunc : SGNode
{
    readonly string _fn; readonly SGNode[] _args; readonly SGType[]? _argTypes;
    public SGFunc(string fn, SGType? result, SGType[]? argTypes, params SGNode[] args)
    {
        _fn = fn; _args = args; _argTypes = argTypes;
        var common = (SGType)args.Max(a => (int)a.Type);
        Type = result ?? common;
        if (_argTypes == null) _argTypes = args.Select(_ => common).ToArray();
    }
    protected internal override string Emit(SGContext c)
    {
        var parts = new string[_args.Length];
        for (int i = 0; i < _args.Length; i++) parts[i] = c.As(_args[i], _argTypes![i]);
        return $"{_fn}({string.Join(", ", parts)})";
    }
}

public sealed class SGSwizzle : SGNode
{
    readonly SGNode _n; readonly string _mask;
    public SGSwizzle(SGNode n, string mask)
    {
        _n = n; _mask = mask;
        if (mask.Length < 1 || mask.Length > 4) throw new ArgumentException("Swizzle mask must be 1..4 characters.");
        Type = (SGType)mask.Length;
    }
    protected internal override string Emit(SGContext c) => $"({c.Ref(_n)}).{_mask}";
}

public sealed class SGCombine : SGNode
{
    readonly SGNode[] _parts;
    public SGCombine(params SGNode[] parts)
    {
        _parts = parts;
        int total = parts.Sum(p => (int)p.Type);
        if (total < 2 || total > 4) throw new ArgumentException("Combine must produce a vec2..vec4.");
        Type = (SGType)total;
    }
    protected internal override string Emit(SGContext c) =>
        $"{SGContext.GlslType(Type)}({string.Join(", ", _parts.Select(c.Ref))})";
}

// ---------------------------------------------------------------- masters

public abstract class SGMaster
{
    internal abstract bool IsLit { get; }
    internal abstract string EmitMain(SGContext ctx);
}

public sealed class SGUnlitMaster : SGMaster
{
    public SGNode Color { get; }
    public SGNode? Alpha { get; }
    public SGUnlitMaster(SGNode color, SGNode? alpha = null) { Color = color; Alpha = alpha; }
    internal override bool IsLit => false;
    internal override string EmitMain(SGContext ctx)
    {
        string rgb = ctx.As(Color, SGType.Vec3);
        string a = Alpha != null ? ctx.As(Alpha, SGType.Float) : (Color.Type == SGType.Vec4 ? $"({ctx.Ref(Color)}).w" : "1.0");
        return $"    FragColor = vec4({rgb}, {a});\n";
    }
}

public sealed class SGLitMaster : SGMaster
{
    public SGNode Albedo { get; }
    public SGNode? Emission { get; }
    public SGNode? Alpha { get; }
    public SGNode? Shininess { get; }
    public SGNode? SpecularStrength { get; }
    public SGLitMaster(SGNode albedo, SGNode? emission = null, SGNode? alpha = null, SGNode? shininess = null, SGNode? specularStrength = null)
    { Albedo = albedo; Emission = emission; Alpha = alpha; Shininess = shininess; SpecularStrength = specularStrength; }
    internal override bool IsLit => true;
    internal override string EmitMain(SGContext ctx)
    {
        string albedo = ctx.As(Albedo, SGType.Vec3);
        string emis = Emission != null ? ctx.As(Emission, SGType.Vec3) : "vec3(0.0)";
        string alpha = Alpha != null ? ctx.As(Alpha, SGType.Float) : (Albedo.Type == SGType.Vec4 ? $"({ctx.Ref(Albedo)}).w" : "1.0");
        string shin = Shininess != null ? ctx.As(Shininess, SGType.Float) : "32.0";
        string spec = SpecularStrength != null ? ctx.As(SpecularStrength, SGType.Float) : "0.5";
        var sb = new StringBuilder();
        sb.AppendLine("    vec3 N = normalize(vWorldNormal);");
        sb.AppendLine("    vec3 V = normalize(uCameraPos - vWorldPos);");
        sb.AppendLine("    vec3 diffuseL, specularL;");
        sb.AppendLine($"    AccumulateLights(N, V, vWorldPos, {shin}, diffuseL, specularL);");
        sb.AppendLine($"    vec3 rgb = ({albedo}) * (EvalSH(N) + diffuseL) + specularL * ({spec}) + ({emis});");
        sb.AppendLine($"    FragColor = vec4(rgb, {alpha});");
        return sb.ToString();
    }
}

/// <summary>A code-defined shader graph. Build nodes with <see cref="SG"/>, pick a master, call <see cref="Compile"/>.</summary>
public sealed class ShaderGraph
{
    public string Name { get; }
    public SGMaster Master { get; }

    public ShaderGraph(string name, SGMaster master) { Name = name; Master = master; }

    /// <summary>Generates GLSL 3.30 fragment source (the vertex shader is the built-in mesh vertex shader).</summary>
    public string GenerateFragmentSource(out IReadOnlyList<ShaderPropertyDecl> properties)
    {
        var ctx = new SGContext();
        string main = Master.EmitMain(ctx);   // emits dependency temporaries into ctx.Body first
        var sb = new StringBuilder();
        sb.AppendLine("#version 330 core");
        sb.AppendLine("in vec3 vWorldPos; in vec3 vWorldNormal; in vec2 vUV; in vec4 vColor;");
        sb.AppendLine("uniform float uTime;");
        foreach (var u in ctx.UniformDeclarations) sb.AppendLine(u);
        sb.AppendLine("out vec4 FragColor;");
        if (Master.IsLit) sb.AppendLine(BuiltinShaders.LightingChunk);
        else sb.AppendLine("uniform vec3 uCameraPos;");
        sb.AppendLine("void main()");
        sb.AppendLine("{");
        sb.Append(ctx.Body);
        sb.Append(main);
        sb.AppendLine("}");
        properties = ctx.Properties;
        return sb.ToString();
    }

    public ShaderProgram Compile()
    {
        string frag = GenerateFragmentSource(out var props);
        return new ShaderProgram(Name, BuiltinShaders.MeshVertex, frag, props) { UsesLighting = Master.IsLit };
    }
}

/// <summary>Fluent factory for graph nodes.</summary>
public static class SG
{
    // constants & properties
    public static SGNode Float(float v) => new SGFloat(v);
    public static SGNode Vec2(float x, float y) => new SGVectorConst(x, y);
    public static SGNode Vec3(float x, float y, float z) => new SGVectorConst(x, y, z);
    public static SGNode Vec4(float x, float y, float z, float w) => new SGVectorConst(x, y, z, w);
    public static SGNode Rgb(Color c) => new SGVectorConst(c.R, c.G, c.B);
    public static SGNode Rgba(Color c) => new SGVectorConst(c.R, c.G, c.B, c.A);

    public static SGNode FloatProperty(string name, float def) => new SGProperty(name, SGType.Float, ShaderPropertyType.Float, def);
    public static SGNode ColorProperty(string name, Color def) => new SGProperty(name, SGType.Vec4, ShaderPropertyType.Color, def);
    public static SGNode Vector3Property(string name, Vector3 def) => new SGProperty(name, SGType.Vec3, ShaderPropertyType.Vector3, def);

    // inputs
    public static SGNode UV => new SGInput(SGInputKind.UV);
    public static SGNode WorldPosition => new SGInput(SGInputKind.WorldPosition);
    public static SGNode WorldNormal => new SGInput(SGInputKind.WorldNormal);
    public static SGNode ViewDirection => new SGInput(SGInputKind.ViewDirection);
    public static SGNode VertexColor => new SGInput(SGInputKind.VertexColor);
    public static SGNode Time => new SGInput(SGInputKind.Time);

    public static SGNode Sample(string textureProperty, SGNode? uv = null) => new SGSampleTexture(textureProperty, uv ?? UV);

    // math
    public static SGNode Add(SGNode a, SGNode b) => new SGBinary('+', a, b);
    public static SGNode Sub(SGNode a, SGNode b) => new SGBinary('-', a, b);
    public static SGNode Mul(SGNode a, SGNode b) => new SGBinary('*', a, b);
    public static SGNode Div(SGNode a, SGNode b) => new SGBinary('/', a, b);

    static SGNode Fn(string name, params SGNode[] args) => new SGFunc(name, null, null, args);

    public static SGNode Lerp(SGNode a, SGNode b, SGNode t)
    {
        var res = (SGType)Math.Max((int)a.Type, (int)b.Type);
        return new SGFunc("mix", res, new[] { res, res, SGType.Float }, a, b, t);
    }
    public static SGNode Dot(SGNode a, SGNode b) => new SGFunc("dot", SGType.Float, null, a, b);
    public static SGNode Length(SGNode a) => new SGFunc("length", SGType.Float, null, a);
    public static SGNode Normalize(SGNode a) => Fn("normalize", a);
    public static SGNode Saturate(SGNode a) =>
        new SGFunc("clamp", a.Type, new[] { a.Type, SGType.Float, SGType.Float }, a, Float(0f), Float(1f));
    public static SGNode Pow(SGNode a, SGNode b) => Fn("pow", a, b);
    public static SGNode Sin(SGNode a) => Fn("sin", a);
    public static SGNode Cos(SGNode a) => Fn("cos", a);
    public static SGNode Abs(SGNode a) => Fn("abs", a);
    public static SGNode Floor(SGNode a) => Fn("floor", a);
    public static SGNode Frac(SGNode a) => Fn("fract", a);
    public static SGNode Min(SGNode a, SGNode b) => Fn("min", a, b);
    public static SGNode Max(SGNode a, SGNode b) => Fn("max", a, b);
    public static SGNode Step(SGNode edge, SGNode x) => Fn("step", edge, x);
    public static SGNode SmoothStep(SGNode e0, SGNode e1, SGNode x) => Fn("smoothstep", e0, e1, x);
    public static SGNode OneMinus(SGNode a) => Sub(Float(1f), a);

    public static SGNode Swizzle(SGNode n, string mask) => new SGSwizzle(n, mask);
    public static SGNode Combine(params SGNode[] parts) => new SGCombine(parts);

    /// <summary>pow(1 - saturate(dot(N, V)), power)</summary>
    public static SGNode Fresnel(SGNode? power = null) =>
        Pow(OneMinus(Saturate(Dot(WorldNormal, ViewDirection))), power ?? Float(5f));

    // masters
    public static ShaderGraph Unlit(string name, SGNode color, SGNode? alpha = null) => new(name, new SGUnlitMaster(color, alpha));
    public static ShaderGraph Lit(string name, SGNode albedo, SGNode? emission = null, SGNode? alpha = null, SGNode? shininess = null, SGNode? specular = null) =>
        new(name, new SGLitMaster(albedo, emission, alpha, shininess, specular));
}
