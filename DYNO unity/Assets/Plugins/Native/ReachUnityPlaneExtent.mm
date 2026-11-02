#include <TargetConditionals.h>
#if TARGET_OS_VISION
#import <ARKit/ARKit.h>
#import <simd/simd.h>
#include <cmath>
#include <cstdint>
#include <cstring>

// Unity's plane.nativePtr is borrowed from its update callback, not retained
// for a later MonoBehaviour.Update. Never bridge that pointer into an ObjC object.
// Copy anchors from Unity's live provider and keep the collection alive while
// reading both the anchor pose and its rotated extent from the same snapshot.
extern "C" __attribute__((visibility("default")))
int RC_ReachCopyPlaneExtent(void *pointer, uint64_t idLow, uint64_t idHigh,
                           float *matrix, float *width, float *height) {
    if (!matrix || !width || !height) return 0;
    std::memset(matrix, 0, sizeof(float)*16); *width=0; *height=0;
    if (!pointer) return 0;
    if (@available(visionOS 2.0, *)) {
        ar_plane_detection_provider_t provider = (__bridge ar_plane_detection_provider_t)pointer;
        if (ar_data_provider_get_state(provider) != ar_data_provider_state_running) return 0;
        ar_plane_anchors_t anchors = ar_plane_detection_provider_copy_all_plane_anchors(provider);
        if (!anchors) return 0;
        __block int found = 0;
        ar_plane_anchors_enumerate_anchors(anchors, ^bool(ar_plane_anchor_t anchor) {
            uuid_t identifier; ar_anchor_get_identifier(anchor, identifier);
            uint64_t words[2]; std::memcpy(words, identifier, sizeof(words));
            // Matches Unity VisionOS_UUID's two sequential UInt64 fields.
            if (words[0] != idLow || words[1] != idHigh) return true;
            ar_plane_geometry_t geometry = ar_plane_anchor_get_geometry(anchor);
            if (!geometry) return false;
            ar_plane_extent_t extent = ar_plane_geometry_get_plane_extent(geometry);
            if (!extent) return false;
            float w=ar_plane_extent_get_width(extent), h=ar_plane_extent_get_height(extent);
            if (!std::isfinite(w) || !std::isfinite(h) || w<=0 || h<=0) return false;
            simd_float4x4 transform = simd_mul(ar_anchor_get_origin_from_anchor_transform(anchor),
                ar_plane_extent_get_plane_anchor_from_plane_extent_transform(extent));
            for (int c=0;c<4;++c) for (int r=0;r<4;++r)
                if (!std::isfinite(transform.columns[c][r])) return false;
            for (int c=0;c<4;++c) for (int r=0;r<4;++r) matrix[c*4+r]=transform.columns[c][r];
            *width=w; *height=h; found=1;
            return false;
        });
#if !__has_feature(objc_arc)
        ar_release(anchors);
#endif
        return found;
    }
    return 0;
}
#endif
