#include <TargetConditionals.h>
#import <simd/simd.h>
#include <cmath>

static bool finiteReachPoint(simd_float3 p) {
    return std::isfinite(p.x) && std::isfinite(p.y) && std::isfinite(p.z);
}

// The offset is relative to the actual wrist joint, in the ARKit hand anchor's
// local axes. Anchor translation/rotation between observations is applied only
// when publishing a new point, never cached as a world-space displacement.
struct ReachWristReference {
    simd_float3 offset = {};
    double calibratedAt = -INFINITY;
    double lastSeen = -INFINITY;

    bool update(double time, double now, bool wristTracked, simd_float3 localWrist,
                const simd_float3 *opticalPalm, simd_float4x4 world, simd_float3 &estimate) {
        if (!std::isfinite(time) || time > now || now-time >= 0.15 || time < lastSeen) return false;
        lastSeen = time;
        if (!wristTracked || !finiteReachPoint(localWrist)) return false;
        if (opticalPalm) {
            const simd_float3 measuredOffset = *opticalPalm - localWrist;
            const float length = simd_length(measuredOffset);
            if (std::isfinite(length) && length >= 0.01f && length <= 0.13f) {
                offset = measuredOffset;
                calibratedAt = time;
            } else {
                calibratedAt = -INFINITY;
            }
            return false;
        }
        if (time - calibratedAt > 4.0) return false;
        estimate = simd_mul(world, simd_make_float4(localWrist + offset, 1)).xyz;
        return finiteReachPoint(estimate);
    }
};

// Use the default length only if two tracked segments of the middle finger
// agree on its direction. A curled finger or a wrist alone supplies no axis.
static bool defaultReachPalm(simd_float3 wrist, simd_float3 pip, simd_float3 dip,
                             simd_float4x4 world, simd_float3 &estimate) {
    const simd_float3 axis = pip - wrist, finger = dip - pip;
    const float span = simd_length(axis), segment = simd_length(finger);
    if (!(span >= 0.06f && span <= 0.22f && segment >= 0.01f && segment <= 0.06f)) return false;
    const simd_float3 direction = axis / span;
    if (!(simd_dot(direction, finger / segment) >= 0.94f)) return false;
    constexpr float defaultPalmDistanceMeters = 0.04f;
    estimate = simd_mul(world, simd_make_float4(wrist + defaultPalmDistanceMeters * direction, 1)).xyz;
    return finiteReachPoint(estimate);
}

#if TARGET_OS_VISION
#import <ARKit/ARKit.h>
#import <QuartzCore/QuartzCore.h>
#include <cstring>

// Capture the original native anchor/skeleton/joint validity together. XR Hands Pose
// includes estimated occluded joints on visionOS and cannot represent this contract.
static void readReachHand(ar_hand_anchor_t anchor, int *flags, float *positions, int *knuckleCount, float *palm, double timestamp, double now, ReachWristReference *reference, int *fallbackValid, bool allowDefault) {
    flags[0]=ar_trackable_anchor_is_tracked(anchor);
    if(!flags[0]) { if(reference) *reference = {}; return; }
    ar_hand_skeleton_t skeleton=ar_hand_anchor_get_hand_skeleton(anchor);
    flags[1]=skeleton!=nil;
    if(!skeleton) { if(reference) *reference = {}; return; }
    const ar_hand_skeleton_joint_name_t names[] = {
        ar_hand_skeleton_joint_name_wrist,
        ar_hand_skeleton_joint_name_middle_finger_knuckle,
        ar_hand_skeleton_joint_name_index_finger_knuckle,
        ar_hand_skeleton_joint_name_ring_finger_knuckle
    };
    const simd_float4x4 world = ar_anchor_get_origin_from_anchor_transform(anchor);
    simd_float3 localSum = {}, localWrist = {};
    for (int j=0; j<4; ++j) {
        ar_skeleton_joint_t joint = ar_hand_skeleton_get_joint_named(skeleton,names[j]);
        if (!joint || !ar_skeleton_joint_is_tracked(joint)) continue;
        const simd_float3 local = ar_skeleton_joint_get_anchor_from_joint_transform(joint).columns[3].xyz;
        simd_float3 point = simd_mul(world, simd_make_float4(local, 1)).xyz;
        if (!finiteReachPoint(local) || !finiteReachPoint(point)) continue;
        if (j<2) {
            flags[2+j]=1;
            for (int axis=0;axis<3;axis++) positions[j*3+axis]=point[axis];
        }
        if (j==0) localWrist = local;
        else { localSum += local; ++*knuckleCount; }
    }
    const bool optical = *knuckleCount >= (fallbackValid ? 1 : 2);
    const simd_float3 localPalm = optical ? 0.5f * localSum / (float)*knuckleCount : simd_float3{};
    simd_float3 center = {};
    bool fallback = reference && reference->update(timestamp, now, flags[2], localWrist,
                                                    optical ? &localPalm : nullptr, world, center);
    if (optical) center = simd_mul(world, simd_make_float4(localPalm, 1)).xyz;
    int referenceKind = fallback ? 1 : 0;
    if (allowDefault && !optical && !fallback && flags[2] && now >= timestamp && now - timestamp < 0.15 &&
        reference && timestamp == reference->lastSeen) {
        auto pip = ar_hand_skeleton_get_joint_named(skeleton, ar_hand_skeleton_joint_name_middle_finger_intermediate_base);
        auto dip = ar_hand_skeleton_get_joint_named(skeleton, ar_hand_skeleton_joint_name_middle_finger_intermediate_tip);
        if (pip && dip && ar_skeleton_joint_is_tracked(pip) && ar_skeleton_joint_is_tracked(dip) &&
            defaultReachPalm(localWrist, ar_skeleton_joint_get_anchor_from_joint_transform(pip).columns[3].xyz,
                             ar_skeleton_joint_get_anchor_from_joint_transform(dip).columns[3].xyz, world, center))
            referenceKind = 2;
    }
    if ((!optical && !referenceKind) || !finiteReachPoint(center)) return;
    if (fallbackValid) *fallbackValid = referenceKind;
    for (int axis=0;axis<3;axis++) palm[axis]=center[axis];
}

extern "C" __attribute__((visibility("default")))
int RC_ReachProviderState(void *pointer) {
    if(!pointer) return -1;
    return (int)ar_data_provider_get_state((__bridge ar_data_provider_t)pointer);
}
// These entry points are polled only by the Unity measurement bridge on its main thread.
// Clear state on control/scene teardown and whenever ARKit changes providers.
static ReachWristReference wristReferences[2];
static void *calibrationProvider = nullptr;

extern "C" __attribute__((visibility("default")))
void RC_ReachResetWristReferences() {
    wristReferences[0] = {}; wristReferences[1] = {}; calibrationProvider = nullptr;
}

static int readReachPalms(void *pointer,int *flags,float *positions,double *sourceTimes,int *fallbackValid, bool allowDefault = false) {
    if(!flags||!positions||!sourceTimes) return 0;
    std::memset(flags,0,sizeof(int)*10); std::memset(positions,0,sizeof(float)*20);
    if (fallbackValid) {
        fallbackValid[0] = fallbackValid[1] = 0;
        if (calibrationProvider != pointer) { RC_ReachResetWristReferences(); calibrationProvider = pointer; }
    }
    if(!pointer) return 0;
    ar_hand_tracking_provider_t provider=(__bridge ar_hand_tracking_provider_t)pointer;
    ar_hand_anchor_t left=ar_hand_anchor_create(),right=ar_hand_anchor_create();
    if(ar_data_provider_get_state((__bridge ar_data_provider_t)pointer)!=ar_data_provider_state_running ||
       !ar_hand_tracking_provider_get_latest_anchors(provider,left,right)) {
        if(fallbackValid) RC_ReachResetWristReferences();
        return 0;
    }
    const double now=CACurrentMediaTime();
    sourceTimes[0]=ar_hand_anchor_get_timestamp(left); sourceTimes[1]=ar_hand_anchor_get_timestamp(right);
    readReachHand(left,flags,positions,flags+8,positions+14,sourceTimes[0],now,
                  fallbackValid ? &wristReferences[0] : nullptr, fallbackValid, allowDefault);
    readReachHand(right,flags+4,positions+6,flags+9,positions+17,sourceTimes[1],now,
                  fallbackValid ? &wristReferences[1] : nullptr, fallbackValid ? fallbackValid+1 : nullptr, allowDefault);
    for(int hand=0;hand<2;hand++) {
        const double age=now-sourceTimes[hand];
        positions[12+hand]=std::isfinite(age)&&age>=-0.01 ? (float)fmax(0,age) : 1000000;
    }
    return 1;
}
// Preserve the original ABI and strict direct palms for older callers.
extern "C" __attribute__((visibility("default")))
int RC_ReachReadPalms(void *pointer,int *flags,float *positions,double *sourceTimes) {
    return readReachPalms(pointer,flags,positions,sourceTimes,nullptr);
}
extern "C" __attribute__((visibility("default")))
int RC_ReachReadPalmsWithWristReference(void *pointer,int *flags,float *positions,double *sourceTimes,int *fallbackValid) {
    return readReachPalms(pointer,flags,positions,sourceTimes,fallbackValid);
}
extern "C" __attribute__((visibility("default")))
int RC_ReachReadPalmsForComparison(void *pointer,int *flags,float *positions,double *sourceTimes,int *referenceKind) {
    return readReachPalms(pointer,flags,positions,sourceTimes,referenceKind,true);
}
#endif
