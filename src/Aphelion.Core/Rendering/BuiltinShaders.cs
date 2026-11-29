using Aphelion.Mathematics;

namespace Aphelion.Rendering;

/// <summary>
/// Built-in shaders. Uniform contract the backend must fill:
/// uModel, uViewProj, uCameraPos, uLightCount, uLightPosType[], uLightColorRange[], uLightDirSpot[], uLightExtra[], uAmbientSH[9].
/// </summary>
public static class BuiltinShaders
{
    public const int MaxLights = 8;

    public const string MeshVertex = """
#version 330 core
layout(location = 0) in vec3 aPosition;
layout(location = 1) in vec3 aNormal;
layout(location = 2) in vec2 aUV;
layout(location = 3) in vec4 aColor;
uniform mat4 uModel;
uniform mat4 uViewProj;
out vec3 vWorldPos;
out vec3 vWorldNormal;
out vec2 vUV;
out vec4 vColor;
void main()
{
    vec4 wp = uModel * vec4(aPosition, 1.0);
    vWorldPos = wp.xyz;
    vWorldNormal = mat3(uModel) * aNormal; // assumes uniform scale
    vUV = aUV;
    vColor = aColor;
    gl_Position = uViewProj * wp;
}
""";

    /// <summary>Shared lighting functions (SH ambient + directional/point/spot, Blinn-Phong).</summary>
    public const string LightingChunk = """
#define MAX_LIGHTS 8
uniform int  uLightCount;
uniform vec4 uLightPosType[MAX_LIGHTS];   // xyz = position (or direction TO light for directional), w = type 0 dir / 1 point / 2 spot
uniform vec4 uLightColorRange[MAX_LIGHTS];// rgb = color * intensity, w = range
uniform vec4 uLightDirSpot[MAX_LIGHTS];   // xyz = direction the light points, w = cos(outer)
uniform vec4 uLightExtra[MAX_LIGHTS];     // x = cos(inner)
uniform vec3 uAmbientSH[9];               // cosine-convolved L2 SH (already divided by pi)
uniform vec3 uCameraPos;

vec3 EvalSH(vec3 n)
{
    return uAmbientSH[0] * 0.282095
         + uAmbientSH[1] * (0.488603 * n.y)
         + uAmbientSH[2] * (0.488603 * n.z)
         + uAmbientSH[3] * (0.488603 * n.x)
         + uAmbientSH[4] * (1.092548 * n.x * n.y)
         + uAmbientSH[5] * (1.092548 * n.y * n.z)
         + uAmbientSH[6] * (0.315392 * (3.0 * n.z * n.z - 1.0))
         + uAmbientSH[7] * (1.092548 * n.x * n.z)
         + uAmbientSH[8] * (0.546274 * (n.x * n.x - n.y * n.y));
}

void AccumulateLights(vec3 N, vec3 V, vec3 P, float shininess, out vec3 diffuse, out vec3 specular)
{
    diffuse = vec3(0.0); specular = vec3(0.0);
    for (int i = 0; i < uLightCount && i < MAX_LIGHTS; ++i)
    {
        vec3 L; float atten = 1.0;
        int type = int(uLightPosType[i].w + 0.5);
        if (type == 0) { L = normalize(uLightPosType[i].xyz); }
        else
        {
            vec3 d = uLightPosType[i].xyz - P;
            float dist = length(d);
            L = d / max(dist, 1e-4);
            float range = uLightColorRange[i].w;
            float x = clamp(1.0 - pow(dist / range, 4.0), 0.0, 1.0);
            atten = x * x / (dist * dist + 1.0);
            if (type == 2)
            {
                float cd = dot(-L, normalize(uLightDirSpot[i].xyz));
                atten *= smoothstep(uLightDirSpot[i].w, uLightExtra[i].x, cd);
            }
        }
        float ndl = max(dot(N, L), 0.0);
        vec3 radiance = uLightColorRange[i].rgb * atten;
        diffuse += radiance * ndl;
        vec3 H = normalize(L + V);
        specular += radiance * pow(max(dot(N, H), 0.0), shininess) * step(0.0, ndl) * ndl;
    }
}
""";

    public const string UnlitFragment = """
#version 330 core
in vec3 vWorldPos; in vec3 vWorldNormal; in vec2 vUV; in vec4 vColor;
uniform vec4 uColor;
uniform sampler2D uMainTex;
out vec4 FragColor;
void main()
{
    FragColor = uColor * texture(uMainTex, vUV) * vColor;
}
""";

    public static string LitFragment => """
#version 330 core
in vec3 vWorldPos; in vec3 vWorldNormal; in vec2 vUV; in vec4 vColor;
uniform vec4 uColor;
uniform vec3 uEmission;
uniform float uShininess;
uniform float uSpecular;
uniform float uUseVertexBake; // 1 = vertex color holds baked lighting (replaces SH ambient)
uniform sampler2D uMainTex;
out vec4 FragColor;
""" + "\n" + LightingChunk + """

void main()
{
    vec3 N = normalize(vWorldNormal);
    vec3 V = normalize(uCameraPos - vWorldPos);
    vec4 base = uColor * texture(uMainTex, vUV);
    vec3 diffuse, specular;
    AccumulateLights(N, V, vWorldPos, uShininess, diffuse, specular);
    vec3 ambient = mix(EvalSH(N), vColor.rgb, uUseVertexBake);
    vec3 rgb = base.rgb * (ambient + diffuse) + specular * uSpecular + uEmission;
    FragColor = vec4(rgb, base.a);
}
""";

    public const string SpriteVertex = """
#version 330 core
layout(location = 0) in vec3 aPosition;
layout(location = 2) in vec2 aUV;
layout(location = 3) in vec4 aColor;
uniform mat4 uViewProj;
out vec2 vUV;
out vec4 vColor;
void main()
{
    vUV = aUV; vColor = aColor;
    gl_Position = uViewProj * vec4(aPosition, 1.0);
}
""";

    public const string SpriteFragment = """
#version 330 core
in vec2 vUV; in vec4 vColor;
uniform sampler2D uMainTex;
out vec4 FragColor;
void main()
{
    vec4 c = texture(uMainTex, vUV) * vColor;
    if (c.a < 0.004) discard;
    FragColor = c;
}
""";

    public static ShaderProgram Unlit { get; } = new("Aphelion/Unlit", MeshVertex, UnlitFragment, new[]
    {
        new ShaderPropertyDecl("uColor", ShaderPropertyType.Color, Color.White),
        new ShaderPropertyDecl("uMainTex", ShaderPropertyType.Texture2D),
    });

    public static ShaderProgram Lit { get; } = new("Aphelion/Lit", MeshVertex, LitFragment, new[]
    {
        new ShaderPropertyDecl("uColor", ShaderPropertyType.Color, Color.White),
        new ShaderPropertyDecl("uEmission", ShaderPropertyType.Vector3, System.Numerics.Vector3.Zero),
        new ShaderPropertyDecl("uShininess", ShaderPropertyType.Float, 32f),
        new ShaderPropertyDecl("uSpecular", ShaderPropertyType.Float, 0.5f),
        new ShaderPropertyDecl("uUseVertexBake", ShaderPropertyType.Float, 0f),
        new ShaderPropertyDecl("uMainTex", ShaderPropertyType.Texture2D),
    }) { UsesLighting = true };

    public static ShaderProgram Sprite { get; } = new("Aphelion/Sprite", SpriteVertex, SpriteFragment, new[]
    {
        new ShaderPropertyDecl("uMainTex", ShaderPropertyType.Texture2D),
    });
}
