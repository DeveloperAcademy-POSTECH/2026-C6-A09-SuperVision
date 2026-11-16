#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    static class CrossHoldPlacement
    {
        public const float LedgeReserve=.15f;
        public const int JumpSlot=5;
        public static int Select(FloatingDemoCourse route) => route.HasRopeArrival &&
            route.Count>JumpSlot+2 && route.HandFor(JumpSlot)<0 && !route.Purple(JumpSlot) &&
            route.GoalHeight-route[JumpSlot].position.y>=1.35f ? JumpSlot : -1;

        // Cross jumps may pass intermediate stones; only the stage end is a ceiling.
        public static float Ceiling(FloatingDemoCourse route) => route.GoalHeight-LedgeReserve;
    }
}
#endif
