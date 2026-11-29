# Rendering

## Data model (`Aphelion.Rendering`)
`Mesh` (indexed triangles, CCW front; primitives: Quad, Plane, Cube, Sphere, Cylinder), `Texture2D` (CPU RGBA8; checker/solid helpers; image file loading arrives in 0.0.2), `Sprite` (texture region + pivot + pixels-per-unit; `SliceGrid`), `ShaderProgram` (GLSL 3.30 source + property declarations), `Material` (shader + properties + blend/cull/z state), `Camera`, `Light`, `MeshRenderer`, `SpriteRenderer`, `LodGroup`, `LightProbeGroup`, `ReflectionProbe`, `ParticleSystem`.

## Built-in shaders (`BuiltinShaders`)
- **Unlit** – `uColor * uMainTex * vertexColor`.
- **Lit** – Blinn-Phong with up to 8 lights (directional/point/spot), SH L2 ambient (from light probes or a constant), optional baked vertex lighting (`uUseVertexBake = 1`), `uEmission`, `uShininess`, `uSpecular`.
- **Sprite** – textured, tinted, alpha-discard.
Create materials with `Material.CreateLit(color)` / `CreateUnlit(color)`.

## Matrix convention for shader authors
System.Numerics matrices are uploaded **without transposing**; in GLSL write `M * v`. Uniform contract for lit shaders: `uModel, uViewProj, uCameraPos, uTime, uLightCount, uLightPosType[8], uLightColorRange[8], uLightDirSpot[8], uLightExtra[8], uAmbientSH[9]`.

## Render pipeline (backend side)
`RenderSystem` produces a `RenderFrame`: opaque meshes (sorted by queue), then sprites back-to-front with alpha blending. Lights flagged `LightMode.Baked` are excluded (already in vertex/probe data). LOD is resolved before the frame is built. Particles are emitted as sprites.

## LOD
```csharp
var lod = entity.AddComponent<LodGroup>();
lod.Levels.Add(new LodLevel(0.5f, highMesh));   // use while screen height >= 50 %
lod.Levels.Add(new LodLevel(0.2f, midMesh));
lod.Levels.Add(new LodLevel(0.05f, lowMesh));
lod.CullBelow = 0.01f; lod.Hysteresis = 0.02f;  // no flicker at the boundaries
```
Screen-relative height = object height / visible height at its distance (perspective) or / ortho height (orthographic). `ForcedLevel` overrides; `DistanceBias` scales distance.

## Not yet in the GL backend
Shadow maps, reflection-probe sampling in shaders, render textures, post-processing, text rendering, image loading, instancing. The data for these exists; backend support is on the roadmap.
