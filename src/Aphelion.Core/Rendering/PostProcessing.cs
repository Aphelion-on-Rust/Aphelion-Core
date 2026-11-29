using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

/// <summary>
/// Full-screen effects applied after the scene (world) is drawn and before the GUI overlay. Add materials to
/// <see cref="Camera.PostEffects"/>; they run in order. Each is a normal <see cref="Material"/>, so you can change its
/// properties (or tween them) at runtime: <c>vignette.SetFloat("uStrength", 0.8f)</c>.
/// Custom effects: build a <see cref="ShaderProgram"/> with <see cref="PostFx.FullscreenVertex"/> and a fragment shader
/// that reads <c>uMainTex</c> (the scene), <c>uResolution</c> and <c>uTime</c>.
/// </summary>
public static class PostFx
{
    public const string FullscreenVertex = """
#version 330 core
out vec2 vUV;
void main()
{
    vec2 p = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);
    vUV = p;
    gl_Position = vec4(p * 2.0 - 1.0, 0.0, 1.0);
}
""";

    public const string FragmentHeader = """
#version 330 core
in vec2 vUV;
out vec4 FragColor;
uniform sampler2D uMainTex;
uniform vec2 uResolution;
uniform float uTime;
""";

    static ShaderProgram Make(string name, string uniformsAndMain, params ShaderPropertyDecl[] props) =>
        new("PostFX/" + name, FullscreenVertex, FragmentHeader + "\n" + uniformsAndMain, props);

    static readonly ShaderProgram _grayscale = Make("Grayscale", """
uniform float uAmount;
void main()
{
    vec4 c = texture(uMainTex, vUV);
    float g = dot(c.rgb, vec3(0.299, 0.587, 0.114));
    FragColor = vec4(mix(c.rgb, vec3(g), uAmount), c.a);
}
""", new ShaderPropertyDecl("uAmount", ShaderPropertyType.Float, 1f));

    static readonly ShaderProgram _sepia = Make("Sepia", """
uniform float uAmount;
void main()
{
    vec4 c = texture(uMainTex, vUV);
    vec3 s = vec3(dot(c.rgb, vec3(0.393, 0.769, 0.189)), dot(c.rgb, vec3(0.349, 0.686, 0.168)), dot(c.rgb, vec3(0.272, 0.534, 0.131)));
    FragColor = vec4(mix(c.rgb, s, uAmount), c.a);
}
""", new ShaderPropertyDecl("uAmount", ShaderPropertyType.Float, 1f));

    static readonly ShaderProgram _vignette = Make("Vignette", """
uniform float uStrength;
uniform float uRadius;
uniform float uSoftness;
void main()
{
    vec4 c = texture(uMainTex, vUV);
    vec2 p = (vUV - 0.5) * vec2(uResolution.x / uResolution.y, 1.0);
    float v = 1.0 - smoothstep(uRadius, uRadius + uSoftness, length(p));
    FragColor = vec4(c.rgb * mix(1.0, v, uStrength), c.a);
}
""", new ShaderPropertyDecl("uStrength", ShaderPropertyType.Float, 0.5f),
     new ShaderPropertyDecl("uRadius", ShaderPropertyType.Float, 0.45f),
     new ShaderPropertyDecl("uSoftness", ShaderPropertyType.Float, 0.55f));

    static readonly ShaderProgram _pixelate = Make("Pixelate", """
uniform float uPixelSize;
void main()
{
    vec2 px = vec2(uPixelSize) / uResolution;
    vec2 uv = (floor(vUV / px) + 0.5) * px;
    FragColor = texture(uMainTex, uv);
}
""", new ShaderPropertyDecl("uPixelSize", ShaderPropertyType.Float, 4f));

    static readonly ShaderProgram _scanlines = Make("Scanlines", """
uniform float uIntensity;
uniform float uLineCount;
void main()
{
    vec4 c = texture(uMainTex, vUV);
    float s = 0.5 + 0.5 * sin(vUV.y * uLineCount * 3.14159265);
    c.rgb *= 1.0 - uIntensity * (1.0 - s);
    FragColor = c;
}
""", new ShaderPropertyDecl("uIntensity", ShaderPropertyType.Float, 0.25f),
     new ShaderPropertyDecl("uLineCount", ShaderPropertyType.Float, 240f));

    static readonly ShaderProgram _colorAdjust = Make("ColorAdjust", """
uniform float uBrightness;
uniform float uContrast;
uniform float uSaturation;
void main()
{
    vec4 c = texture(uMainTex, vUV);
    vec3 rgb = c.rgb + uBrightness;
    rgb = (rgb - 0.5) * uContrast + 0.5;
    float g = dot(rgb, vec3(0.299, 0.587, 0.114));
    rgb = mix(vec3(g), rgb, uSaturation);
    FragColor = vec4(clamp(rgb, 0.0, 1.0), c.a);
}
""", new ShaderPropertyDecl("uBrightness", ShaderPropertyType.Float, 0f),
     new ShaderPropertyDecl("uContrast", ShaderPropertyType.Float, 1f),
     new ShaderPropertyDecl("uSaturation", ShaderPropertyType.Float, 1f));

    static readonly ShaderProgram _fade = Make("Fade", """
uniform vec4 uColor;
uniform float uAmount;
void main()
{
    vec4 c = texture(uMainTex, vUV);
    FragColor = vec4(mix(c.rgb, uColor.rgb, uAmount), c.a);
}
""", new ShaderPropertyDecl("uColor", ShaderPropertyType.Color, Color.Black),
     new ShaderPropertyDecl("uAmount", ShaderPropertyType.Float, 0f));

    static readonly ShaderProgram _bloom = Make("Bloom", """
uniform float uThreshold;
uniform float uIntensity;
uniform float uRadius;
void main()
{
    vec4 c = texture(uMainTex, vUV);
    vec3 glow = vec3(0.0);
    for (int i = -3; i <= 3; ++i)
        for (int j = -3; j <= 3; ++j)
        {
            vec3 s = texture(uMainTex, vUV + vec2(float(i), float(j)) * uRadius / uResolution).rgb;
            glow += max(s - vec3(uThreshold), vec3(0.0));
        }
    glow /= 49.0;
    FragColor = vec4(c.rgb + glow * uIntensity, c.a);
}
""", new ShaderPropertyDecl("uThreshold", ShaderPropertyType.Float, 0.7f),
     new ShaderPropertyDecl("uIntensity", ShaderPropertyType.Float, 2f),
     new ShaderPropertyDecl("uRadius", ShaderPropertyType.Float, 3f));

    public static Material Grayscale(float amount = 1f) { var m = new Material(_grayscale, "Grayscale"); m.SetFloat("uAmount", amount); return m; }
    public static Material Sepia(float amount = 1f) { var m = new Material(_sepia, "Sepia"); m.SetFloat("uAmount", amount); return m; }
    public static Material Vignette(float strength = 0.5f, float radius = 0.45f, float softness = 0.55f)
    { var m = new Material(_vignette, "Vignette"); m.SetFloat("uStrength", strength); m.SetFloat("uRadius", radius); m.SetFloat("uSoftness", softness); return m; }
    /// <summary>Retro look: every <paramref name="pixelSize"/> x <paramref name="pixelSize"/> screen pixels become one.</summary>
    public static Material Pixelate(float pixelSize = 4f) { var m = new Material(_pixelate, "Pixelate"); m.SetFloat("uPixelSize", pixelSize); return m; }
    public static Material Scanlines(float intensity = 0.25f, float lineCount = 240f)
    { var m = new Material(_scanlines, "Scanlines"); m.SetFloat("uIntensity", intensity); m.SetFloat("uLineCount", lineCount); return m; }
    public static Material ColorAdjust(float brightness = 0f, float contrast = 1f, float saturation = 1f)
    { var m = new Material(_colorAdjust, "ColorAdjust"); m.SetFloat("uBrightness", brightness); m.SetFloat("uContrast", contrast); m.SetFloat("uSaturation", saturation); return m; }
    /// <summary>Tween <c>"uAmount"</c> from 0 to 1 for a fade-out (or back for fade-in).</summary>
    public static Material Fade(Color color, float amount = 0f) { var m = new Material(_fade, "Fade"); m.SetColor("uColor", color); m.SetFloat("uAmount", amount); return m; }
    public static Material Bloom(float threshold = 0.7f, float intensity = 2f, float radius = 3f)
    { var m = new Material(_bloom, "Bloom"); m.SetFloat("uThreshold", threshold); m.SetFloat("uIntensity", intensity); m.SetFloat("uRadius", radius); return m; }
}
