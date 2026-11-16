#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    static class CrossHoldPlacement
    {
        public const float LedgeReserve=.15f;
        const float LayoutClearance=1.35f;

        public static int Select(FloatingDemoCourse route)
        {
            if (!route.MainCourse) return -1;
            var candidates=new List<int>();
            for (int i=2;i<route.Count-2;i++)
            {
                if (route.HandFor(i)>=0 || route.Purple(i)) continue;
                float ceiling=Mathf.Min(route.GoalHeight,route.FacetFor(i).Top);
                if (ceiling-route[i].position.y>=LayoutClearance) candidates.Add(i);
            }
            return candidates.Count==0 ? -1 : candidates[(route.Seed+route.StartMetres*31)%candidates.Count];
        }

        public static float Ceiling(FloatingDemoCourse route,int hold) =>
            Mathf.Min(route.GoalHeight,route.FacetFor(hold).Top)-LedgeReserve;
    }
}
#endif
