# Lighting & Baking

## Lights
`Light` with `LightType` Directional / Point / Spot / Area, `Color`, `Intensity`, `Range`, `SpotAngle` + `InnerSpotAngle` (full-cone degrees), `Mode` (Realtime / Baked / Mixed), `CastShadows`. Helpers: `Light.CreateDirectional/CreatePoint/CreateSpot`. Realtime lights are limited to 8 per frame. Area lights are baked (center sample) and drawn as point lights in realtime. Shadow maps are data-only in 0.0.1 (baked lighting does cast ray-traced shadows).

## Units
Direct light = `radiance * N·L * attenuation` (no 1/π), matching the lit shader. Diffuse ambient/indirect = mean cosine-weighted incoming radiance. So a surface with albedo 1 under constant sky color `c` ends up at `c`.

## Light probes
```csharp
var probes = entity.AddComponent<LightProbeGroup>();
probes.FillGrid(new Vector3(-5,0,-5), new Vector3(5,3,5), 5, 3, 5);
LightBaker.BakeProbes(scene, probes, new BakeSettings { ProbeSamples = 1024, Bounces = 1 });
```
Each probe stores L2 spherical harmonics. At runtime `RenderSystem` samples the group per object (inverse-distance weighting over the 4 nearest probes; tetrahedral interpolation is planned) and passes cosine-convolved SH to the shader.

## Vertex lighting bake
`LightBaker.BakeVertexLighting(scene, meshRenderer, settings)` writes direct + indirect light into `Mesh.Colors`. Set `material.SetFloat("uUseVertexBake", 1)` on the Lit material. (UV-unwrapped lightmap atlases are planned for 0.0.3.)

## Reflection probes
```csharp
var rp = entity.AddComponent<ReflectionProbe>(); rp.Resolution = 64; rp.BoxSize = new Vector3(10,5,10);
LightBaker.BakeReflectionProbe(scene, rp);
Color c = rp.Sample(worldPos, reflectDir);   // box-projected lookup
```

## BakeSettings
`ProbeSamples, VertexSamples, Bounces, SkyColor, SkyIntensity, IncludeRealtimeLights, StaticOnly (only MeshRenderer.IsStatic), MaxDistance, Seed, PreferNative`. Baking uses `material.Color` as the surface albedo (textures are ignored for now). Mark scene geometry `IsStatic = true` before baking. Bakes run on the calling thread; use the native tracer for speed.
