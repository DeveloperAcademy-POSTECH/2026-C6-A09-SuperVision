#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    [Serializable]
    public sealed class ClimbLayoutSettings
    {
        public int steps = 30;
        public float minimumRise = .14f, maximumRise = .22f;
        public float sideSpan = .17f, centerStep = .075f, centerBound = .38f;
        public float depth = .50f, depthJitter = .15f, crossoverChance = .24f;
        public float startHeight = -.25f;

        public void Validate()
        {
            foreach (float v in new[] { minimumRise, maximumRise, sideSpan, centerStep,
                centerBound, depth, depthJitter, crossoverChance, startHeight })
                if (float.IsNaN(v) || float.IsInfinity(v)) throw new ArgumentException("Non-finite course setting");
            if (steps < 2 || steps > 200 || minimumRise < .13f || maximumRise < minimumRise ||
                sideSpan < .1f || centerStep < 0 || centerStep > .1f || centerBound < 0 ||
                centerBound + sideSpan * 1.15f > .6f || depthJitter < 0 || depthJitter > .15f ||
                depth <= depthJitter || crossoverChance < 0 || crossoverChance > 1)
                throw new ArgumentException("Invalid experimental course settings");
        }
    }

    public sealed class CliffFacet
    {
        public readonly int First, Count;
        public readonly Vector3 Center;
        public readonly Vector2 Slope;
        public readonly float Bottom, Top;
        public CliffFacet(int first,int count,Vector3 center,Vector2 slope,float bottom,float top)
        { First=first;Count=count;Center=center;Slope=slope;Bottom=bottom;Top=top; }
        public float Depth(float x,float y)=>Center.z+Slope.x*(x-Center.x)+Slope.y*(y-Center.y);
        // The holder's +Z points into the rock; its front faces the player.
        public Vector3 Inward=>new Vector3(-Slope.x,-Slope.y,1).normalized;
        public Quaternion Rotation=>Quaternion.LookRotation(Inward,Vector3.up);
    }

    // Layout data only. Adapted from the local experiment's SeededClimbCourse;
    // no ledges, grip offsets, wall mesh, measurement or hand-order rules.
    // Metres in the fixed initial-head/yaw game frame: +X right, +Y up, +Z forward.
    public sealed class SeededClimbLayout : IClimbLayout
    {
        readonly Pose[] holds;
        public List<CliffFacet> Facets {get;} = new List<CliffFacet>();
        readonly int[] facetIndices;
        public CliffFacet FacetFor(int hold) => Facets[facetIndices[hold]];
        public int Seed { get; }
        public int Count => holds.Length;
        public Pose this[int index] => holds[index];
        public Bounds Bounds { get; }
        public float GoalHeight { get; }

        public SeededClimbLayout(int seed, ClimbLayoutSettings settings = null)
        {
            var s = settings ?? new ClimbLayoutSettings();
            s.Validate(); Seed = seed;
            var rng = new System.Random(seed);
            holds = new Pose[s.steps + 2];
            holds[0] = Placement(new Vector3(-s.sideSpan, s.startHeight, s.depth));
            holds[1] = Placement(new Vector3(s.sideSpan, s.startHeight, s.depth));
            float center = 0, y = s.startHeight;
            for (int n = 0; n < s.steps; n++)
            {
                center = Mathf.Clamp(center + Between(rng, -s.centerStep, s.centerStep), -s.centerBound, s.centerBound);
                y += Between(rng, s.minimumRise, s.maximumRise);
                float side = n % 2 == 0 ? -1 : 1;
                if (rng.NextDouble() < s.crossoverChance) side = -side;
                holds[n + 2] = Placement(new Vector3(
                    center + side * Between(rng, s.sideSpan * .65f, s.sideSpan * 1.15f), y,
                    s.depth + Between(rng, -s.depthJitter, s.depthJitter)));
            }
            facetIndices = new int[holds.Length];
            // Preserve the old XY/reach pattern; depth and orientation now share a rock plane.
            for(int first=0; first<holds.Length;) {
                int remaining=holds.Length-first;
                int count=first==0?2:remaining<=3?remaining:remaining==4?2:rng.Next(2,4);
                var facetCenter=Vector3.zero;
                for(int i=first;i<first+count;i++)facetCenter+=holds[i].position;
                facetCenter/=count;
                float angle=Between(rng,6,12)*Mathf.Deg2Rad;
                float azimuth=Between(rng,0,Mathf.PI*2);
                var slope=new Vector2(Mathf.Cos(azimuth),Mathf.Sin(azimuth))*Mathf.Tan(angle);
                float excursion=0;
                for(int i=first;i<first+count;i++) {
                    var d=holds[i].position-facetCenter;
                    excursion=Mathf.Max(excursion,Mathf.Abs(slope.x*d.x+slope.y*d.y));
                }
                if(excursion>s.depthJitter && excursion>0)slope*=s.depthJitter/excursion;
                excursion=Mathf.Min(excursion,s.depthJitter);
                facetCenter.z=Mathf.Clamp(facetCenter.z,s.depth-s.depthJitter+excursion,s.depth+s.depthJitter-excursion);
                var facet=new CliffFacet(first,count,facetCenter,slope,
                    holds[first].position.y-.065f,holds[first+count-1].position.y+.065f);
                for(int i=first;i<first+count;i++) {
                    var pos=holds[i].position;pos.z=facet.Depth(pos.x,pos.y);
                    holds[i]=new Pose(pos,facet.Rotation);facetIndices[i]=Facets.Count;
                }
                Facets.Add(facet);first+=count;
            }
            var bounds = new Bounds(holds[0].position, Vector3.zero);
            foreach (var hold in holds) bounds.Encapsulate(hold.position);
            Bounds = bounds;
            // Finish when the final normal hold has been pulled to the starting row.
            // startHeight is an experimental target, not a measured comfortable hand position.
            GoalHeight = holds[Count - 1].position.y - s.startHeight;
        }

        static Pose Placement(Vector3 position) => new Pose(position, Quaternion.identity);
        static float Between(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);
    }
}
#endif
