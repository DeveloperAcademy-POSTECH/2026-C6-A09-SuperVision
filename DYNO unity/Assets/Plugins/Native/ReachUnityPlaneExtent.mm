#include <TargetConditionals.h>
#include <array>
#include <map>
#include <mutex>
#include <cstdint>
#include <cmath>
#include <cstring>

// Only owned numeric values cross the ARKit callback boundary, never anchor pointers.
struct ReachPlaneValue { std::array<float,16> matrix{}; float width=0, height=0; };
class ReachPlaneCache {
    std::mutex mutex;
    uint64_t generation=0;
    std::map<std::array<uint64_t,2>,ReachPlaneValue> planes;
public:
    uint64_t begin() { std::lock_guard<std::mutex> guard(mutex); planes.clear(); return ++generation; }
    void update(uint64_t epoch, std::array<uint64_t,2> id, const ReachPlaneValue* value) {
        std::lock_guard<std::mutex> guard(mutex);
        if(epoch!=generation) return;
        if(value) planes[id]=*value; else planes.erase(id);
    }
    bool read(std::array<uint64_t,2> id, ReachPlaneValue& value) {
        std::lock_guard<std::mutex> guard(mutex);
        auto entry=planes.find(id); if(entry==planes.end()) return false;
        value=entry->second; return true;
    }
};

#if TARGET_OS_VISION && !defined(REACH_PLANE_CACHE_TEST)
#import <ARKit/ARKit.h>
#import <simd/simd.h>
static ReachPlaneCache reachPlaneCache;
extern "C" __attribute__((visibility("default")))
uint64_t RC_ReachPlaneCacheBegin() { return reachPlaneCache.begin(); }

// Called only from Unity's native plane callback, while its anchor is valid.
extern "C" __attribute__((visibility("default")))
void RC_ReachCapturePlane(void* pointer, int removed, uint64_t generation) {
    if(!pointer) return;
    ar_plane_anchor_t anchor=(__bridge ar_plane_anchor_t)pointer;
    uuid_t uuid; ar_anchor_get_identifier(anchor,uuid);
    std::array<uint64_t,2> id; static_assert(sizeof(id)==sizeof(uuid), "Unity UUID layout");
    std::memcpy(id.data(),uuid,sizeof(uuid)); // matches VisionOS_UUID.low/high byte layout
    if(removed) { reachPlaneCache.update(generation,id,nullptr); return; }
    ar_plane_geometry_t geometry=ar_plane_anchor_get_geometry(anchor);
    ar_plane_extent_t extent=geometry ? ar_plane_geometry_get_plane_extent(geometry) : nil;
    if(!extent) { reachPlaneCache.update(generation,id,nullptr); return; }
    ReachPlaneValue value;
    value.width=ar_plane_extent_get_width(extent); value.height=ar_plane_extent_get_height(extent);
    auto transform=ar_plane_extent_get_plane_anchor_from_plane_extent_transform(extent);
    bool valid=std::isfinite(value.width)&&std::isfinite(value.height)&&value.width>0&&value.height>0;
    for(int c=0;c<4;c++) for(int r=0;r<4;r++) {
        value.matrix[c*4+r]=transform.columns[c][r]; valid=valid&&std::isfinite(value.matrix[c*4+r]);
    }
    reachPlaneCache.update(generation,id,valid ? &value : nullptr);
}

// Update() passes TrackableId values, never ARPlane.nativePtr or an ObjC object.
extern "C" __attribute__((visibility("default")))
int RC_ReachPlaneExtent(uint64_t low, uint64_t high, float* matrix, float* width, float* height) {
    if(!matrix||!width||!height) return 0;
    ReachPlaneValue value;
    if(!reachPlaneCache.read({low,high},value)) return 0;
    std::memcpy(matrix,value.matrix.data(),sizeof(float)*16);
    *width=value.width; *height=value.height; return 1;
}
#endif
