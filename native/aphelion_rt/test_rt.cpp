// Self-test for aphelion_rt: BVH vs brute force, transforms, batch/threads, occlusion.
#include "aphelion_rt.h"
#include <cstdio>
#include <cstdlib>
#include <cmath>
#include <vector>
#include <random>

static int failures = 0;
#define CHECK(c) do { if (!(c)) { std::printf("FAIL line %d: %s\n", __LINE__, #c); ++failures; } } while (0)

static void cubeMesh(std::vector<float>& v, std::vector<int>& i) {
    float p[8][3] = {{-1,-1,-1},{1,-1,-1},{1,1,-1},{-1,1,-1},{-1,-1,1},{1,-1,1},{1,1,1},{-1,1,1}};
    for (auto& q : p) { v.push_back(q[0]); v.push_back(q[1]); v.push_back(q[2]); }
    int f[12][3] = {{0,1,2},{0,2,3},{4,6,5},{4,7,6},{0,4,5},{0,5,1},{3,2,6},{3,6,7},{0,3,7},{0,7,4},{1,5,6},{1,6,2}};
    for (auto& t : f) { i.push_back(t[0]); i.push_back(t[1]); i.push_back(t[2]); }
}

int main() {
    std::printf("aphelion_rt %s\n", ar_version());
    ArScene* s = ar_scene_create();

    std::vector<float> v; std::vector<int> idx; cubeMesh(v, idx);
    // translate by (0,0,10) using row-major System.Numerics layout (translation in row 4)
    float world[16] = {1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,10,1};
    CHECK(ar_scene_add_mesh(s, v.data(), 8, idx.data(), 36, world, 7) == 12);
    ar_scene_build(s);
    CHECK(ar_scene_triangle_count(s) == 12);

    float o[3] = {0,0,0}, d[3] = {0,0,1};
    ArHit h;
    CHECK(ar_trace(s, o, d, 0.f, 1000.f, &h) == 1);
    CHECK(std::fabs(h.t - 9.0f) < 1e-4f);          // front face at z = 9
    CHECK(h.meshId == 7);
    CHECK(std::fabs(h.nz + 1.0f) < 1e-4f);         // normal faces the ray (towards -z)
    float d2[3] = {0,1,0};
    CHECK(ar_trace(s, o, d2, 0.f, 1000.f, &h) == 0);
    CHECK(h.meshId == -1);
    CHECK(ar_occluded(s, o, d, 0.f, 1000.f) == 1);
    CHECK(ar_occluded(s, o, d, 0.f, 5.f) == 0);    // tMax before the cube

    // Random soup: BVH vs brute force
    ArScene* r = ar_scene_create();
    std::mt19937 rng(1234);
    std::uniform_real_distribution<float> U(-20.f, 20.f), S(-1.5f, 1.5f);
    const int N = 3000;
    std::vector<float> sv; std::vector<int> si;
    for (int i = 0; i < N; ++i) {
        float c[3] = {U(rng), U(rng), U(rng)};
        for (int k = 0; k < 3; ++k) { sv.push_back(c[0]+S(rng)); sv.push_back(c[1]+S(rng)); sv.push_back(c[2]+S(rng)); si.push_back(i*3+k); }
    }
    ar_scene_add_mesh(r, sv.data(), N*3, si.data(), N*3, nullptr, 1);
    ar_scene_build(r);

    const int R = 2000;
    std::vector<float> rays(R * 6);
    for (int i = 0; i < R; ++i) {
        rays[i*6+0] = U(rng); rays[i*6+1] = U(rng); rays[i*6+2] = U(rng);
        rays[i*6+3] = S(rng); rays[i*6+4] = S(rng); rays[i*6+5] = S(rng);
    }
    std::vector<ArHit> hits(R);
    int nh = ar_trace_batch(r, rays.data(), R, 0.f, 1e9f, hits.data(), 4);

    int mismatches = 0, brHits = 0;
    for (int i = 0; i < R; ++i) {
        const float* ro = &rays[i*6]; float rd[3] = {rays[i*6+3], rays[i*6+4], rays[i*6+5]};
        float l = std::sqrt(rd[0]*rd[0]+rd[1]*rd[1]+rd[2]*rd[2]); for (auto& x : rd) x /= l;
        float best = 1e30f; int bestT = -1;
        for (int t = 0; t < N; ++t) {
            const float* a = &sv[(t*3+0)*3]; const float* b = &sv[(t*3+1)*3]; const float* c = &sv[(t*3+2)*3];
            float e1[3] = {b[0]-a[0], b[1]-a[1], b[2]-a[2]}, e2[3] = {c[0]-a[0], c[1]-a[1], c[2]-a[2]};
            float p[3] = {rd[1]*e2[2]-rd[2]*e2[1], rd[2]*e2[0]-rd[0]*e2[2], rd[0]*e2[1]-rd[1]*e2[0]};
            float det = e1[0]*p[0]+e1[1]*p[1]+e1[2]*p[2];
            if (std::fabs(det) < 1e-12f) continue;
            float inv = 1.f/det; float sx[3] = {ro[0]-a[0], ro[1]-a[1], ro[2]-a[2]};
            float u = (sx[0]*p[0]+sx[1]*p[1]+sx[2]*p[2])*inv; if (u<0||u>1) continue;
            float q[3] = {sx[1]*e1[2]-sx[2]*e1[1], sx[2]*e1[0]-sx[0]*e1[2], sx[0]*e1[1]-sx[1]*e1[0]};
            float vv = (rd[0]*q[0]+rd[1]*q[1]+rd[2]*q[2])*inv; if (vv<0||u+vv>1) continue;
            float tt = (e2[0]*q[0]+e2[1]*q[1]+e2[2]*q[2])*inv; if (tt<0||tt>=best) continue;
            best = tt; bestT = t;
        }
        if (bestT >= 0) ++brHits;
        bool bvhHit = hits[i].meshId >= 0;
        if ((bestT >= 0) != bvhHit) ++mismatches;
        else if (bvhHit && (std::fabs(hits[i].t - best) > 1e-3f * std::max(1.f, best) || hits[i].triangle != bestT)) ++mismatches;
    }
    std::printf("soup: %d tris, %d rays, bvh hits %d, brute hits %d, mismatches %d\n", N, R, nh, brHits, mismatches);
    CHECK(mismatches == 0);
    CHECK(nh == brHits);

    ar_scene_destroy(r);
    ar_scene_destroy(s);
    if (failures == 0) std::printf("ALL NATIVE TESTS PASSED\n");
    return failures ? 1 : 0;
}
