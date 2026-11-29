# ShaderGraph (code-only)

Build a node graph with `SG`, choose a master (`SG.Lit` / `SG.Unlit`), call `Compile()` to get a `ShaderProgram` (GLSL 3.30) whose properties become `Material` properties.

```csharp
using Aphelion.Rendering.ShaderGraphs;

var tint    = SG.ColorProperty("uTint", Color.White);
var rim     = SG.Fresnel(SG.Float(3f));                      // pow(1 - saturate(dot(N, V)), 3)
var albedo  = SG.Lerp(SG.Swizzle(tint, "rgb"), SG.Rgb(Color.Red), rim);
var glow    = SG.Mul(rim, SG.Rgb(new Color(0.2f, 0.6f, 1f)));
var shader  = SG.Lit("RimLight", albedo, emission: glow).Compile();

var mat = new Material(shader);
mat.SetColor("uTint", Color.Green);
```
Nodes: constants (`Float, Vec2/3/4, Rgb, Rgba`), properties (`FloatProperty, ColorProperty, Vector3Property`), inputs (`UV, WorldPosition, WorldNormal, ViewDirection, VertexColor, Time`), `Sample(texture, uv)`, math (`Add Sub Mul Div Lerp Dot Length Normalize Saturate Pow Sin Cos Abs Floor Frac Min Max Step SmoothStep OneMinus`), `Swizzle`, `Combine`, `Fresnel`. Types promote automatically (float→vecN broadcast, vec3↔vec4 conversion). `graph.GenerateFragmentSource(out props)` returns the GLSL for inspection.
Masters: `SG.Lit(albedo, emission, alpha, shininess, specular)` uses the full lighting chunk; `SG.Unlit(color, alpha)`.
