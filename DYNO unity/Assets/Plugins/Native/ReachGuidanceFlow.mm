// Synchronous UnityFramework rules for recognizing, recording and completing an arm sweep.
#include "ReachGuidanceFlow.h"
#include <cmath>
#include <limits>
#include <algorithm>
#define RC_EXPORT extern "C" __attribute__((visibility("default")))

enum class Phase { Placement, Recognized, Traveling, Completion, Advanced };
struct ReachFlow {
    Phase phase = Phase::Placement;
    bool holding = false, departed = false;
    double checkElapsed = 0, completionElapsed = 0;
    double since = 0, lastSample = -std::numeric_limits<double>::infinity();
    float x = 0, y = 0, z = 0;
    double elapsed = 0, previousTick = 0;
    bool advancing = false;
};

RC_EXPORT ReachFlow *RC_ReachCreateFlow() { return new ReachFlow(); }
RC_EXPORT void RC_ReachDestroyFlow(ReachFlow *flow) { delete flow; }
RC_EXPORT void RC_ReachResetFlow(ReachFlow *flow) { *flow = ReachFlow(); }
RC_EXPORT void RC_ReachBreakHold(ReachFlow *flow) { flow->holding = false; }
RC_EXPORT void RC_ReachRestFlow(ReachFlow *flow) {
    flow->holding = false;
    flow->departed = false;
    flow->advancing = false;
}

RC_EXPORT int RC_ReachObserveHold(ReachFlow *flow, double sample, float x, float y, float z) {
    if (flow->phase != Phase::Placement || sample <= flow->lastSample) return 0;
    const float dx = x - flow->x, dy = y - flow->y, dz = z - flow->z;
    if (!flow->holding || sample - flow->lastSample > 0.15 || dx*dx + dy*dy + dz*dz > 0.18f*0.18f) {
        flow->holding = true;
        flow->since = sample;
        flow->x = x; flow->y = y; flow->z = z;
    }
    flow->lastSample = sample;
    if (sample - flow->since < 1.0) return 0;
    flow->phase = Phase::Recognized;
    return 1;
}

static float dot(RCReachPoint a, RCReachPoint b) { return a.x*b.x + a.y*b.y + a.z*b.z; }
static float length(RCReachPoint p) { return std::sqrt(dot(p,p)); }

RC_EXPORT int RC_ReachPointsToward(RCReachPoint reach, RCReachPoint toward) {
    const float distance = length(reach), guide = length(toward);
    return distance >= 0.22f && guide > 0.01f && dot(reach, toward)/guide >= std::max(0.15f, distance*0.40f);
}
RC_EXPORT int RC_ReachSweeping(RCReachPoint displacement, RCReachPoint toward, double interval) {
    const float distance = length(displacement), guide = length(toward);
    return interval > 0 && interval <= 0.15 && distance > 0.015f && distance > 0.65f*interval &&
           guide > 0.02f && dot(displacement, toward) < 0.25f*distance*guide;
}

static double trackedInterval(double dt) { return std::min(0.06, std::max(0., dt)); }
RC_EXPORT double RC_ReachRecognitionClock(ReachFlow *flow, double dt) {
    if (flow->phase == Phase::Recognized) flow->checkElapsed += trackedInterval(dt);
    return flow->checkElapsed;
}
RC_EXPORT int RC_ReachFinishManually(ReachFlow *flow) {
    if (flow->phase != Phase::Traveling) return 0;
    flow->phase = Phase::Completion;
    return 1;
}
// Return a completion signal once the check has been visible for the requested time.
RC_EXPORT int RC_ReachFinishCheck(ReachFlow *flow, double dt, double duration) {
    if (flow->phase != Phase::Completion) return 0;
    flow->completionElapsed += trackedInterval(dt);
    if (flow->completionElapsed < duration) return 0;
    flow->phase = Phase::Advanced;
    return 1;
}

// Opening/approach and confirmation timers advance only while the head is tracked.
// The direction cue must finish before motion and measurement can start together.
RC_EXPORT int RC_ReachBeginTravel(ReachFlow *flow, double checkDuration, int directionFinished) {
    if (flow->phase != Phase::Recognized || flow->checkElapsed < checkDuration || !directionFinished) return 0;
    flow->phase = Phase::Traveling;
    return 1;
}

RC_EXPORT double RC_ReachGuideClock(ReachFlow *flow, double now, int active) {
    const double delta = now - flow->previousTick;
    if (active && flow->phase == Phase::Traveling && flow->advancing && delta >= 0 && delta <= 0.25) flow->elapsed += delta;
    flow->previousTick = now;
    flow->advancing = active && flow->phase == Phase::Traveling;
    return flow->elapsed;
}
RC_EXPORT float RC_ReachReturnRadius() { return 0.10f; }

RC_EXPORT int RC_ReachObserveSweepReturn(ReachFlow *flow, float distance, double returnLegStart) {
    if (flow->phase != Phase::Traveling || !std::isfinite(distance)) return 0;
    if (distance > RC_ReachReturnRadius() + 0.000001f) flow->departed = true;
    else if (flow->departed && flow->elapsed >= returnLegStart) flow->phase = Phase::Completion;
    return flow->phase == Phase::Completion;
}
RC_EXPORT void RC_ReachClearDeparture(ReachFlow *flow) { flow->departed = false; }
RC_EXPORT int RC_ReachNeedsReminder(ReachFlow *flow, double duration) {
    return flow->phase == Phase::Traveling && flow->elapsed >= duration + 3.0;
}
