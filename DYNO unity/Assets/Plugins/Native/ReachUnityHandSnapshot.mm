#include <TargetConditionals.h>
#if TARGET_OS_VISION
#import <ARKit/ARKit.h>
#import <simd/simd.h>
#import <QuartzCore/QuartzCore.h>
#include <cmath>
#include <cstring>

// Capture the original native anchor/skeleton/joint validity together. XR Hands Pose
// includes estimated occluded joints on visionOS and cannot represent this contract.
static void readReachHand(ar_hand_anchor_t anchor, int *flags, float *positions, int *knuckleCount, float *palm) {
    flags[0]=ar_trackable_anchor_is_tracked(anchor);
    if(!flags[0]) return;
    ar_hand_skeleton_t skeleton=ar_hand_anchor_get_hand_skeleton(anchor);
    flags[1]=skeleton!=nil;
    if(!skeleton) return;
    const ar_hand_skeleton_joint_name_t names[] = {
        ar_hand_skeleton_joint_name_wrist,
        ar_hand_skeleton_joint_name_middle_finger_knuckle,
        ar_hand_skeleton_joint_name_index_finger_knuckle,
        ar_hand_skeleton_joint_name_ring_finger_knuckle
    };
    const simd_float4x4 world = ar_anchor_get_origin_from_anchor_transform(anchor);
    simd_float3 sum = {0,0,0};
    for (int j=0; j<4; ++j) {
        ar_skeleton_joint_t joint = ar_hand_skeleton_get_joint_named(skeleton,names[j]);
        if (!joint || !ar_skeleton_joint_is_tracked(joint)) continue;
        simd_float3 point = simd_mul(world,ar_skeleton_joint_get_anchor_from_joint_transform(joint)).columns[3].xyz;
        if (!std::isfinite(point.x) || !std::isfinite(point.y) || !std::isfinite(point.z)) continue;
        if (j<2) {
            flags[2+j]=1;
            for (int axis=0;axis<3;axis++) positions[j*3+axis]=point[axis];
        }
        if (j>0) { sum += point; ++*knuckleCount; }
    }
    // The tracked hand anchor is the wrist base. Its position alone is insufficient.
    if (*knuckleCount<2) return;
    simd_float3 center = 0.5f * (world.columns[3].xyz + sum / (float)*knuckleCount);
    if (!std::isfinite(center.x) || !std::isfinite(center.y) || !std::isfinite(center.z)) { *knuckleCount=0; return; }
    for (int axis=0;axis<3;axis++) palm[axis]=center[axis];
}
extern "C" __attribute__((visibility("default")))
int RC_ReachProviderState(void *pointer) {
    if(!pointer) return -1;
    return (int)ar_data_provider_get_state((__bridge ar_data_provider_t)pointer);
}
extern "C" __attribute__((visibility("default")))
int RC_ReachReadPalms(void *pointer,int *flags,float *positions,double *sourceTimes) {
    if(!flags||!positions||!sourceTimes) return 0;
    std::memset(flags,0,sizeof(int)*10); std::memset(positions,0,sizeof(float)*20);
    if(!pointer) return 0;
    ar_hand_tracking_provider_t provider=(__bridge ar_hand_tracking_provider_t)pointer;
    if(ar_data_provider_get_state((__bridge ar_data_provider_t)pointer)!=ar_data_provider_state_running) return 0;
    ar_hand_anchor_t left=ar_hand_anchor_create(),right=ar_hand_anchor_create();
    // Latest observed anchors, without requesting a future predicted pose.
    if(!ar_hand_tracking_provider_get_latest_anchors(provider,left,right)) return 0;
    readReachHand(left,flags,positions,flags+8,positions+14);
    readReachHand(right,flags+4,positions+6,flags+9,positions+17);
    double now=CACurrentMediaTime();
    sourceTimes[0]=ar_hand_anchor_get_timestamp(left); sourceTimes[1]=ar_hand_anchor_get_timestamp(right);
    double ages[2]={now-sourceTimes[0],now-sourceTimes[1]};
    for(int hand=0;hand<2;hand++) positions[12+hand]=std::isfinite(ages[hand])&&ages[hand]>=-0.01 ? (float)fmax(0,ages[hand]) : 1000000;
    return 1;
}
#endif
