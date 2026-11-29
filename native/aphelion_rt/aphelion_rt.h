// Aphelion RT - native ray tracing kernel for Aphelion Core.
// Plain C ABI so it can be consumed through P/Invoke (C#) or any other FFI.
#pragma once
#include <stdint.h>

#if defined(_WIN32)
  #define AR_API extern "C" __declspec(dllexport)
#else
  #define AR_API extern "C" __attribute__((visibility("default")))
#endif

#define AR_VERSION_MAJOR 0
#define AR_VERSION_MINOR 0
#define AR_VERSION_PATCH 1

// 32 bytes, blittable. Keep layout in sync with Aphelion.RayTracing.NativeHit.
struct ArHit {
    float t;            // distance along the (normalized) ray direction
    float u, v;         // barycentric coords of vertices 1 and 2 (w0 = 1-u-v)
    int32_t meshId;     // id passed to ar_scene_add_mesh, or -1 for a miss
    int32_t triangle;   // triangle index inside that mesh (indexCount/3 based)
    float nx, ny, nz;   // geometric normal, flipped to face the ray origin
};

struct ArScene;

AR_API const char* ar_version(void);
AR_API ArScene*    ar_scene_create(void);
AR_API void        ar_scene_destroy(ArScene* scene);

// vertices: xyz floats; indices: 3 per triangle;
// world: 16 floats in System.Numerics Matrix4x4 memory order (row-major, row-vector convention: p' = p * M).
// Pass NULL for identity. Returns number of triangles added, or -1 on error.
AR_API int ar_scene_add_mesh(ArScene* scene, const float* vertices, int vertexCount,
                             const int32_t* indices, int indexCount, const float* world, int32_t meshId);

AR_API void ar_scene_clear(ArScene* scene);
AR_API void ar_scene_build(ArScene* scene);
AR_API int  ar_scene_triangle_count(const ArScene* scene);

// Single ray. origin/dir are float[3]; dir need not be normalized (it is normalized internally).
// Returns 1 on hit (hit filled), 0 on miss. The scene is built lazily if needed.
AR_API int ar_trace(ArScene* scene, const float* origin, const float* dir, float tMin, float tMax, ArHit* hit);
AR_API int ar_occluded(ArScene* scene, const float* origin, const float* dir, float tMin, float tMax);

// rays: 6 floats per ray (origin xyz, dir xyz). hits: one ArHit per ray (meshId = -1 on miss).
// threads <= 0 => hardware concurrency. Returns the number of rays that hit.
AR_API int ar_trace_batch(ArScene* scene, const float* rays, int rayCount, float tMin, float tMax,
                          ArHit* hits, int threads);
