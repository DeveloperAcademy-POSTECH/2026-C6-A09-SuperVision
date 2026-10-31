#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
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

    // Layout data only. Adapted from the local experiment's SeededClimbCourse;
    // no ledges, grip offsets, wall mesh, measurement or hand-order rules.
    // Metres in the fixed initial-head/yaw game frame: +X right, +Y up, +Z forward.
    public sealed class SeededClimbLayout
    {
        readonly Pose[] holds;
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
