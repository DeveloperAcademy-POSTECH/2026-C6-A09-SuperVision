#pragma once
#ifdef __cplusplus
extern "C" {
#endif
typedef struct ReachFlow ReachFlow;
typedef struct RCReachPoint { float x, y, z; } RCReachPoint;
ReachFlow *RC_ReachCreateFlow(void);
void RC_ReachDestroyFlow(ReachFlow *flow);
void RC_ReachResetFlow(ReachFlow *flow);
void RC_ReachBreakHold(ReachFlow *flow);
void RC_ReachRestFlow(ReachFlow *flow);
int RC_ReachObserveHold(ReachFlow *flow, double sample, float x, float y, float z);
int RC_ReachPointsToward(RCReachPoint reach, RCReachPoint toward);
int RC_ReachSweeping(RCReachPoint displacement, RCReachPoint toward, double interval);
double RC_ReachApproachClock(ReachFlow *flow, double dt, double duration);
double RC_ReachRecognitionClock(ReachFlow *flow, double dt);
int RC_ReachFinishManually(ReachFlow *flow);
int RC_ReachFinishCheck(ReachFlow *flow, int plane, double dt, double duration);
int RC_ReachBeginTravel(ReachFlow *flow, double duration, int directionFinished);
double RC_ReachGuideClock(ReachFlow *flow, double now, int active);
float RC_ReachReturnRadius(void);
int RC_ReachObserveReturn(ReachFlow *flow, float distance, double returnLegStart);
int RC_ReachNeedsReminder(ReachFlow *flow, double duration);
double RC_ReachLegSeconds(void);
double RC_ReachEndpointDwell(void);
RCReachPoint RC_ReachBallPoint(int stage, float side, float radius, double progress);
RCReachPoint RC_ReachApproachPoint(RCReachPoint from, RCReachPoint to, double progress);
#ifdef __cplusplus
}
#endif
