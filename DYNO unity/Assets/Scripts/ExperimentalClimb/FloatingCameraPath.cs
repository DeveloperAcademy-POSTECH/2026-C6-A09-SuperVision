#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    public sealed class FloatingCameraPath
    {
        // Initial headset trial values, in metres and lateral metres per vertical metre.
        public const float FaceHalfWidth = .14f;
        public const float ConnectionHalfWidth = .26f;
        public const float FreeFraction = .65f;
        public const float MaximumSidePerRise = .25f;
        const float RampRise = .25f;
        readonly FloatingDemoCourse course;
        readonly Vector2 origin;
        float sidePerRise;
        public float X { get; private set; }
        public int ActiveFace { get; private set; }

        public readonly struct Corridor
        {
            public readonly float Center, HalfWidth;
            public float FreeHalfWidth => HalfWidth * FreeFraction;
            public Corridor(float center, float halfWidth)
            {
                Center = center;
                HalfWidth = halfWidth;
            }
        }

        public FloatingCameraPath(FloatingDemoCourse course)
        {
            this.course = course;
            origin = course.Faces[0].PathStart;
        }

        // Course coordinates. Both rendering and movement use this definition.
        public Corridor Sample(int faceIndex, float height)
        {
            var face = course.Faces[faceIndex];
            if (faceIndex == 0 || height >= face.PathStart.y)
                return new Corridor(face.PathStart.x, FaceHalfWidth);
            var previous = course.Faces[faceIndex - 1];
            float t = Mathf.InverseLerp(previous.PathEnd.y, face.PathStart.y, height);
            float center = Mathf.Lerp(previous.PathEnd.x, face.PathStart.x, t);
            float width = Mathf.Lerp(FaceHalfWidth, ConnectionHalfWidth, Mathf.Sin(t * Mathf.PI));
            return new Corridor(center, width);
        }

        public void Reset()
        {
            X = 0;
            ActiveFace = 0;
            sidePerRise = 0;
        }

        public void Advance(int hold, float before, float after)
        {
            float rise = after - before;
            if (rise <= 0) return;
            var face = course.FaceFor(hold);
            for (int i = 0; i < course.Faces.Count; i++)
                if (course.Faces[i] == face) { ActiveFace = i; break; }

            // Integrate by ascent distance so sample rate and stroke segmentation do not
            // turn a large input sample into a sudden lateral correction.
            float remaining = rise;
            float height = before;
            while (remaining > 0)
            {
                float step = Mathf.Min(remaining, .002f);
                height += step;
                var band = Sample(ActiveFace, origin.y + height);
                float error = band.Center - origin.x - X;
                float excess = Mathf.Max(0, Mathf.Abs(error) - band.FreeHalfWidth);
                float blend = Mathf.SmoothStep(0, 1, excess / (band.HalfWidth - band.FreeHalfWidth));
                float desired = Mathf.Sign(error) * MaximumSidePerRise * blend;
                sidePerRise = Mathf.MoveTowards(sidePerRise, desired, step * MaximumSidePerRise / RampRise);
                float correction = Mathf.Min(excess, step * Mathf.Max(0, sidePerRise * Mathf.Sign(error)));
                X += Mathf.Sign(error) * correction;
                remaining -= step;
            }
        }
    }
}
#endif
