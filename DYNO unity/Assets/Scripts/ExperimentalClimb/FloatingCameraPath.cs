#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    // Accepted vertical pull advances laterally at the authored connection slope.
    public sealed class FloatingCameraPath
    {
        readonly FloatingDemoCourse course;
        readonly Vector2 origin;
        public float X { get; private set; }

        public FloatingCameraPath(FloatingDemoCourse course)
        {
            this.course = course;
            origin = course.Faces[0].PathStart;
            Reset();
        }

        FloatingClimbFace activeFace;
        float lateralPerRise;

        public void Reset()
        {
            X = 0;
            activeFace = course.Faces[0];
            lateralPerRise = 0;
        }

        public void Advance(int hold, float before, float after)
        {
            float rise = after - before;
            if (rise <= 0) return;
            var face = course.FaceFor(hold);
            if (face != activeFace)
            {
                var earlier = face.First > activeFace.First ? activeFace : face;
                var later = face.First > activeFace.First ? face : activeFace;
                Vector2 connection = later.PathStart - earlier.PathEnd;
                // Keep the authored connection slope even after over-pulling or jumping.
                // A zero-height connection uses a finite 1:1 recovery rather than a snap.
                lateralPerRise = Mathf.Abs(connection.y) > .00001f
                    ? Mathf.Abs(connection.x / connection.y) : 1f;
                activeFace = face;
            }
            float targetX = face.PathStart.x - origin.x;
            X = Mathf.MoveTowards(X, targetX, rise * lateralPerRise);
        }
    }
}
#endif
