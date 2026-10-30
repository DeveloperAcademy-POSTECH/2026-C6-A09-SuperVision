#include <TargetConditionals.h>
#if TARGET_OS_VISION
#import <ARKit/ARKit.h>
#import <simd/simd.h>
#include <cmath>

// AR Foundation 3.2's plane pose is the anchor pose, but its size is the rotated
// ARKit extent's size. Preserve ReachMeasure's exact anchorFromExtent rectangle,
// rather than silently treating that size as centred/axis-aligned at the anchor.
// The anchor belongs to Unity's existing ARKit session; no second session is created.
extern "C" __attribute__((visibility("default")))
int RC_ReachPlaneExtent(void *pointer, float *matrix, float *width, float *height) {
    if (!pointer || !matrix || !width || !height) return 0;
    ar_plane_anchor_t anchor = (__bridge ar_plane_anchor_t)pointer;
    ar_plane_geometry_t geometry = ar_plane_anchor_get_geometry(anchor);
    if (!geometry) return 0;
    ar_plane_extent_t extent = ar_plane_geometry_get_plane_extent(geometry);
    if (!extent) return 0;
    *width = ar_plane_extent_get_width(extent);
    *height = ar_plane_extent_get_height(extent);
    if (!std::isfinite(*width) || !std::isfinite(*height) || *width <= 0 || *height <= 0) return 0;
    simd_float4x4 transform = ar_plane_extent_get_plane_anchor_from_plane_extent_transform(extent);
    for (int column=0; column<4; ++column) for (int row=0; row<4; ++row) {
        float value = transform.columns[column][row];
        if (!std::isfinite(value)) return 0;
        matrix[column*4+row] = value;
    }
    return 1;
}
#endif
