#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    // XY positions use the course axes. All grips on this face share its mounting depth.
    public sealed class FloatingClimbFace
    {
        readonly Vector2[] grips;
        public CliffFacet Mount { get; }
        public Rect HoldArea { get; }
        public string RockResource { get; }
        public int First => Mount.First;
        public int Count => grips.Length;
        public float Depth => Mount.Center.z;
        public Vector2 PathStart => new Vector2(HoldArea.center.x, grips[0].y);
        public Vector2 PathEnd => new Vector2(HoldArea.center.x, grips[Count - 1].y);

        internal FloatingClimbFace(Pose[] layout, int first, int count, string rockResource)
        {
            RockResource = rockResource;
            grips = new Vector2[count];
            Vector2 min = layout[first].position;
            Vector2 max = min;
            for (int i = 0; i < count; i++)
            {
                Vector2 xy = layout[first + i].position;
                grips[i] = xy;
                min = Vector2.Min(min, xy);
                max = Vector2.Max(max, xy);
            }

            float margin = ExperimentalClimbRun.HoldVisualSize * .5f;
            HoldArea = Rect.MinMaxRect(min.x - margin, min.y - margin, max.x + margin, max.y + margin);
            Mount = new CliffFacet(first, count, layout[first].position, Vector2.zero,
                layout[first].position.y - .09f, layout[first + count - 1].position.y + .07f);
        }

        public Pose HoldPose(int localIndex)
        {
            Vector2 xy = grips[localIndex];
            return new Pose(new Vector3(xy.x, xy.y, Depth), Mount.Rotation);
        }
    }
}
#endif
