#include "aphelion_rt.h"

#include <algorithm>
#include <cmath>
#include <cstring>
#include <thread>
#include <vector>
#include <mutex>

namespace {

struct Tri {
    float v0[3];
    float e1[3];
    float e2[3];
    int32_t mesh;
    int32_t index;
};

struct Node {
    float mn[3];
    float mx[3];
    int32_t left;   // inner: index of left child (right = left + 1). leaf: first triangle.
    int32_t count;  // 0 for inner nodes
    int32_t axis;
    int32_t pad;
};

inline void sub(const float* a, const float* b, float* o) { o[0] = a[0]-b[0]; o[1] = a[1]-b[1]; o[2] = a[2]-b[2]; }
inline void cross(const float* a, const float* b, float* o) {
    o[0] = a[1]*b[2] - a[2]*b[1];
    o[1] = a[2]*b[0] - a[0]*b[2];
    o[2] = a[0]*b[1] - a[1]*b[0];
}
inline float dot(const float* a, const float* b) { return a[0]*b[0] + a[1]*b[1] + a[2]*b[2]; }

struct Aabb {
    float mn[3] = { 1e30f, 1e30f, 1e30f };
    float mx[3] = {-1e30f,-1e30f,-1e30f };
    void grow(const float* p) { for (int i = 0; i < 3; ++i) { mn[i] = std::min(mn[i], p[i]); mx[i] = std::max(mx[i], p[i]); } }
    void grow(const Aabb& b) { for (int i = 0; i < 3; ++i) { mn[i] = std::min(mn[i], b.mn[i]); mx[i] = std::max(mx[i], b.mx[i]); } }
    float area() const {
        float dx = mx[0]-mn[0], dy = mx[1]-mn[1], dz = mx[2]-mn[2];
        if (dx < 0) return 0.f;
        return 2.f * (dx*dy + dy*dz + dz*dx);
    }
};

} // namespace

struct ArScene {
    std::vector<Tri> tris;
    std::vector<Node> nodes;
    bool dirty = true;
    std::mutex buildMutex;

    void triBounds(const Tri& t, Aabb& b) const {
        float p1[3] = { t.v0[0]+t.e1[0], t.v0[1]+t.e1[1], t.v0[2]+t.e1[2] };
        float p2[3] = { t.v0[0]+t.e2[0], t.v0[1]+t.e2[1], t.v0[2]+t.e2[2] };
        b.grow(t.v0); b.grow(p1); b.grow(p2);
    }

    void build() {
        nodes.clear();
        const int n = (int)tris.size();
        dirty = false;
        if (n == 0) return;

        std::vector<int> idx(n);
        std::vector<float> cent(n * 3);
        std::vector<Aabb> bounds(n);
        for (int i = 0; i < n; ++i) {
            idx[i] = i;
            triBounds(tris[i], bounds[i]);
            for (int a = 0; a < 3; ++a) cent[i*3+a] = 0.5f * (bounds[i].mn[a] + bounds[i].mx[a]);
        }
        nodes.reserve(2 * n);
        nodes.push_back(Node{});
        buildRec(0, 0, n, idx, cent, bounds);

        std::vector<Tri> sorted(n);
        for (int i = 0; i < n; ++i) sorted[i] = tris[idx[i]];
        tris.swap(sorted);
    }

    void buildRec(int ni, int begin, int end, std::vector<int>& idx, const std::vector<float>& cent, const std::vector<Aabb>& bounds) {
        Aabb nb, cb;
        for (int i = begin; i < end; ++i) {
            nb.grow(bounds[idx[i]]);
            cb.grow(&cent[idx[i]*3]);
        }
        const int count = end - begin;
        std::memcpy(nodes[ni].mn, nb.mn, sizeof nb.mn);
        std::memcpy(nodes[ni].mx, nb.mx, sizeof nb.mx);

        auto makeLeaf = [&]() { nodes[ni].left = begin; nodes[ni].count = count; nodes[ni].axis = 0; };
        if (count <= 2) { makeLeaf(); return; }

        // Binned SAH
        int axis = 0;
        float ext[3] = { cb.mx[0]-cb.mn[0], cb.mx[1]-cb.mn[1], cb.mx[2]-cb.mn[2] };
        if (ext[1] > ext[axis]) axis = 1;
        if (ext[2] > ext[axis]) axis = 2;
        if (ext[axis] < 1e-9f) { makeLeaf(); return; }  // all centroids coincide

        const int BINS = 16;
        Aabb binB[BINS]; int binC[BINS] = {0};
        const float scale = BINS / ext[axis];
        for (int i = begin; i < end; ++i) {
            int b = std::min(BINS - 1, (int)((cent[idx[i]*3+axis] - cb.mn[axis]) * scale));
            binC[b]++; binB[b].grow(bounds[idx[i]]);
        }
        float leftArea[BINS-1], rightArea[BINS-1]; int leftCnt[BINS-1], rightCnt[BINS-1];
        Aabb acc; int cnt = 0;
        for (int i = 0; i < BINS-1; ++i) { acc.grow(binB[i]); cnt += binC[i]; leftCnt[i] = cnt; leftArea[i] = acc.area(); }
        acc = Aabb(); cnt = 0;
        for (int i = BINS-1; i > 0; --i) { acc.grow(binB[i]); cnt += binC[i]; rightCnt[i-1] = cnt; rightArea[i-1] = acc.area(); }
        int bestSplit = -1; float bestCost = 1e30f;
        for (int i = 0; i < BINS-1; ++i) {
            if (leftCnt[i] == 0 || rightCnt[i] == 0) continue;
            float cost = leftCnt[i] * leftArea[i] + rightCnt[i] * rightArea[i];
            if (cost < bestCost) { bestCost = cost; bestSplit = i; }
        }
        int mid;
        if (bestSplit < 0) {
            mid = (begin + end) / 2;
            std::nth_element(idx.begin()+begin, idx.begin()+mid, idx.begin()+end,
                [&](int a, int b){ return cent[a*3+axis] < cent[b*3+axis]; });
        } else {
            auto it = std::partition(idx.begin()+begin, idx.begin()+end, [&](int a) {
                int b = std::min(BINS - 1, (int)((cent[a*3+axis] - cb.mn[axis]) * scale));
                return b <= bestSplit;
            });
            mid = (int)(it - idx.begin());
            if (mid == begin || mid == end) {
                mid = (begin + end) / 2;
                std::nth_element(idx.begin()+begin, idx.begin()+mid, idx.begin()+end,
                    [&](int a, int b){ return cent[a*3+axis] < cent[b*3+axis]; });
            }
        }
        int l = (int)nodes.size();
        nodes.push_back(Node{}); nodes.push_back(Node{});
        nodes[ni].left = l; nodes[ni].count = 0; nodes[ni].axis = axis;
        buildRec(l,     begin, mid, idx, cent, bounds);
        buildRec(l + 1, mid,   end, idx, cent, bounds);
    }

    void ensureBuilt() {
        if (!dirty) return;
        std::lock_guard<std::mutex> lock(buildMutex);
        if (dirty) build();
    }

    // Möller–Trumbore, two-sided.
    static inline bool hitTri(const Tri& t, const float* o, const float* d, float tMin, float tMax, float& tOut, float& uOut, float& vOut) {
        float p[3]; cross(d, t.e2, p);
        float det = dot(t.e1, p);
        if (std::fabs(det) < 1e-12f) return false;
        float inv = 1.0f / det;
        float s[3]; sub(o, t.v0, s);
        float u = dot(s, p) * inv;
        if (u < 0.f || u > 1.f) return false;
        float q[3]; cross(s, t.e1, q);
        float v = dot(d, q) * inv;
        if (v < 0.f || u + v > 1.f) return false;
        float tt = dot(t.e2, q) * inv;
        if (tt < tMin || tt > tMax) return false;
        tOut = tt; uOut = u; vOut = v;
        return true;
    }

    bool intersect(const float* o, const float* d, float tMin, float tMax, ArHit* hit, bool anyHit) const {
        if (nodes.empty()) return false;
        float inv[3];
        for (int i = 0; i < 3; ++i) inv[i] = std::fabs(d[i]) < 1e-20f ? 1e20f : 1.0f / d[i];
        const int dirNeg[3] = { d[0] < 0, d[1] < 0, d[2] < 0 };

        int stack[64]; int sp = 0; int ni = 0;
        float bestT = tMax; int bestTri = -1; float bu = 0, bv = 0;

        for (;;) {
            const Node& n = nodes[ni];
            // slab test
            float t0 = tMin, t1 = bestT;
            for (int a = 0; a < 3 && t0 <= t1; ++a) {
                float ta = (n.mn[a] - o[a]) * inv[a], tb = (n.mx[a] - o[a]) * inv[a];
                if (ta > tb) std::swap(ta, tb);
                t0 = std::max(t0, ta); t1 = std::min(t1, tb);
            }
            if (t0 <= t1) {
                if (n.count > 0) {
                    for (int i = 0; i < n.count; ++i) {
                        float t, u, v;
                        if (hitTri(tris[n.left + i], o, d, tMin, bestT, t, u, v)) {
                            bestT = t; bestTri = n.left + i; bu = u; bv = v;
                            if (anyHit) goto done;
                        }
                    }
                } else {
                    if (dirNeg[n.axis]) { stack[sp++] = n.left; ni = n.left + 1; }
                    else                { stack[sp++] = n.left + 1; ni = n.left; }
                    continue;
                }
            }
            if (sp == 0) break;
            ni = stack[--sp];
        }
    done:
        if (bestTri < 0) return false;
        if (hit) {
            const Tri& t = tris[bestTri];
            hit->t = bestT; hit->u = bu; hit->v = bv;
            hit->meshId = t.mesh; hit->triangle = t.index;
            float nrm[3]; cross(t.e1, t.e2, nrm);
            float l = std::sqrt(dot(nrm, nrm));
            if (l > 0) { nrm[0] /= l; nrm[1] /= l; nrm[2] /= l; }
            if (dot(nrm, d) > 0) { nrm[0] = -nrm[0]; nrm[1] = -nrm[1]; nrm[2] = -nrm[2]; }
            hit->nx = nrm[0]; hit->ny = nrm[1]; hit->nz = nrm[2];
        }
        return true;
    }
};

static void normalize3(const float* in, float* out) {
    float l = std::sqrt(in[0]*in[0] + in[1]*in[1] + in[2]*in[2]);
    if (l < 1e-20f) { out[0] = 0; out[1] = 0; out[2] = 1; return; }
    out[0] = in[0]/l; out[1] = in[1]/l; out[2] = in[2]/l;
}

static void setMiss(ArHit* h) { std::memset(h, 0, sizeof(ArHit)); h->meshId = -1; h->triangle = -1; }

// ---------------------------------------------------------------- C API

AR_API const char* ar_version(void) { return "0.0.1"; }

AR_API ArScene* ar_scene_create(void) { return new ArScene(); }
AR_API void ar_scene_destroy(ArScene* s) { delete s; }

AR_API void ar_scene_clear(ArScene* s) { if (!s) return; s->tris.clear(); s->nodes.clear(); s->dirty = true; }
AR_API void ar_scene_build(ArScene* s) { if (!s) return; s->dirty = true; s->ensureBuilt(); }
AR_API int  ar_scene_triangle_count(const ArScene* s) { return s ? (int)s->tris.size() : 0; }

AR_API int ar_scene_add_mesh(ArScene* s, const float* verts, int vcount, const int32_t* indices, int icount,
                             const float* world, int32_t meshId) {
    if (!s || !verts || !indices || vcount <= 0 || icount < 3) return -1;
    static const float I[16] = {1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1};
    const float* m = world ? world : I;

    std::vector<float> w((size_t)vcount * 3);
    for (int i = 0; i < vcount; ++i) {
        float x = verts[i*3], y = verts[i*3+1], z = verts[i*3+2];
        w[i*3+0] = x*m[0] + y*m[4] + z*m[8]  + m[12];
        w[i*3+1] = x*m[1] + y*m[5] + z*m[9]  + m[13];
        w[i*3+2] = x*m[2] + y*m[6] + z*m[10] + m[14];
    }
    int added = 0;
    for (int t = 0; t + 2 < icount; t += 3) {
        int a = indices[t], b = indices[t+1], c = indices[t+2];
        if (a < 0 || b < 0 || c < 0 || a >= vcount || b >= vcount || c >= vcount) return -1;
        Tri tri;
        std::memcpy(tri.v0, &w[a*3], sizeof tri.v0);
        for (int k = 0; k < 3; ++k) { tri.e1[k] = w[b*3+k] - w[a*3+k]; tri.e2[k] = w[c*3+k] - w[a*3+k]; }
        tri.mesh = meshId; tri.index = t / 3;
        s->tris.push_back(tri);
        ++added;
    }
    s->dirty = true;
    return added;
}

AR_API int ar_trace(ArScene* s, const float* origin, const float* dir, float tMin, float tMax, ArHit* hit) {
    if (!s || !origin || !dir) { if (hit) setMiss(hit); return 0; }
    s->ensureBuilt();
    float d[3]; normalize3(dir, d);
    bool h = s->intersect(origin, d, tMin, tMax, hit, false);
    if (!h && hit) setMiss(hit);
    return h ? 1 : 0;
}

AR_API int ar_occluded(ArScene* s, const float* origin, const float* dir, float tMin, float tMax) {
    if (!s || !origin || !dir) return 0;
    s->ensureBuilt();
    float d[3]; normalize3(dir, d);
    return s->intersect(origin, d, tMin, tMax, nullptr, true) ? 1 : 0;
}

AR_API int ar_trace_batch(ArScene* s, const float* rays, int count, float tMin, float tMax, ArHit* hits, int threads) {
    if (!s || !rays || !hits || count <= 0) return 0;
    s->ensureBuilt();
    if (threads <= 0) threads = (int)std::max(1u, std::thread::hardware_concurrency());
    threads = std::min(threads, std::max(1, count / 256));

    std::vector<int> hitCounts(threads, 0);
    auto work = [&](int begin, int end, int slot) {
        int c = 0;
        for (int i = begin; i < end; ++i) {
            float d[3]; normalize3(rays + i*6 + 3, d);
            if (s->intersect(rays + i*6, d, tMin, tMax, &hits[i], false)) ++c; else setMiss(&hits[i]);
        }
        hitCounts[slot] = c;
    };
    if (threads == 1) { work(0, count, 0); return hitCounts[0]; }

    std::vector<std::thread> pool;
    int chunk = (count + threads - 1) / threads;
    for (int t = 0; t < threads; ++t) {
        int b = t * chunk, e = std::min(count, b + chunk);
        if (b >= e) break;
        pool.emplace_back(work, b, e, t);
    }
    for (auto& th : pool) th.join();
    int total = 0; for (int c : hitCounts) total += c;
    return total;
}
