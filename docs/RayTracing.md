# Ray Tracing

## API (`Aphelion.RayTracing`)
```csharp
using var rt = RayTracerFactory.Create();          // native if libaphelion_rt is found, else managed
rt.AddMesh(mesh, transform.WorldMatrix, meshId: 0);
rt.Build();
if (rt.Raycast(new Ray3(origin, dir), 100f, out RayHit hit)) { hit.Point; hit.Normal; hit.T; hit.MeshId; hit.Triangle; }
bool blocked = rt.Occluded(shadowRay, distance);   // any-hit, early out
rt.RaycastBatch(rays, hits, 1000f);                // multithreaded in the native tracer
```
`RayHit.Normal` is the geometric normal facing the ray. Barycentrics (`U`,`V`) allow interpolating vertex data.

## Native library
`native/aphelion_rt`: C++17, binned-SAH BVH, Möller–Trumbore, `std::thread` batches, plain C ABI (`aphelion_rt.h`). Build with `./build.sh` (runs its self-test: BVH vs brute force on 2000 random rays) or CMake. The loader looks in `$APHELION_NATIVE`, the app folder, and `native/aphelion_rt/build` of a checkout.
GPU hardware ray tracing (DXR/Vulkan RT) is a future backend feature; today ray tracing is a CPU service used for baking, picking and queries.
