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
double RC_ReachRecognitionClock(ReachFlow *flow, double dt);
int RC_ReachFinishManually(ReachFlow *flow);
int RC_ReachFinishCheck(ReachFlow *flow, double dt, double duration);
int RC_ReachBeginTravel(ReachFlow *flow, double duration, int directionFinished);
double RC_ReachGuideClock(ReachFlow *flow, double now, int active);
float RC_ReachReturnRadius(void);
int RC_ReachObserveSweepReturn(ReachFlow *flow, float distance, double returnLegStart);
void RC_ReachClearDeparture(ReachFlow *flow);
int RC_ReachNeedsReminder(ReachFlow *flow, double duration);
#ifdef __cplusplus
}
#endif
