#import "../DYNO unity/Assets/Plugins/Native/ReachUnityHandSnapshot.mm"
#include <cassert>
#include <cstdio>

int main() {
    ReachWristReference right, left;
    simd_float3 wrist = {0.01f, 0, 0}, palm = {0.05f, 0, 0}, estimate = {};
    auto transform = matrix_identity_float4x4;
    assert(!right.update(10,10,true,wrist,nullptr,transform,estimate));
    assert(!right.update(10,10,true,wrist,&palm,transform,estimate));
    transform.columns[0] = {0, 1, 0, 0};
    transform.columns[1] = {-1, 0, 0, 0};
    transform.columns[3] = {1, 2, 3, 1};
    simd_float3 movedWrist = {0.02f, 0, 0};
    assert(right.update(11,11,true,movedWrist,nullptr,transform,estimate));
    assert(simd_distance(estimate, (simd_float3){1,2.06f,3}) < 0.0001f);
    simd_float3 pip = movedWrist + (simd_float3){0.1f,0,0}, dip = pip + (simd_float3){0.025f,0,0};
    assert(defaultReachPalm(movedWrist, pip, dip, transform, estimate));
    assert(simd_distance(estimate, (simd_float3){1,2.06f,3}) < 0.0001f);
    assert(!defaultReachPalm(movedWrist, pip, pip + (simd_float3){0,0.025f,0}, transform, estimate));
    assert(!defaultReachPalm(movedWrist, movedWrist, dip, transform, estimate));
    assert(!defaultReachPalm(movedWrist, pip, (simd_float3){NAN,0,0}, transform, estimate));
    assert(!left.update(11,11,true,movedWrist,nullptr,transform,estimate));
    assert(!right.update(11.1,11.1,false,wrist,nullptr,transform,estimate));
    assert(!right.update(11.1,11.4,true,wrist,nullptr,transform,estimate));
    assert(!right.update(10.99,11.1,true,wrist,nullptr,transform,estimate));
    // Repeated polls of an earlier optical frame cannot prolong calibration.
    assert(!right.update(10,13.99,true,wrist,&palm,transform,estimate));
    assert(right.update(14,14,true,wrist,nullptr,transform,estimate));
    assert(!right.update(14.001,14.001,true,wrist,nullptr,transform,estimate));
    simd_float3 implausible = {0.45f,0,0};
    assert(!right.update(15,15,true,wrist,&implausible,transform,estimate));
    assert(!right.update(15.1,15.1,true,wrist,nullptr,transform,estimate));
    assert(!right.update(16,16,true,wrist,&palm,transform,estimate));
    right = {}; // the same reset applied on provider/skeleton/hand loss
    assert(!right.update(16.1,16.1,true,wrist,nullptr,transform,estimate));
    puts("PASS: calibrated native wrist translation and rotation, fresh visible wrist, separate hands, expiry and resets");
}
