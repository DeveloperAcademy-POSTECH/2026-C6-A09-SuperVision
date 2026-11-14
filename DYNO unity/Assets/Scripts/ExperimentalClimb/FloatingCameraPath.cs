#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    // Like the maker, vertical progress comes from the accepted pull and steers toward
    // the acquired face's entry. Jump height is supplied by the motor on the next pull.
    public sealed class FloatingCameraPath
    {
        readonly FloatingDemoCourse course;
        readonly Vector2 origin;
        public float X { get; private set; }

        public FloatingCameraPath(FloatingDemoCourse course)
        {
            this.course = course;
            origin = course.Faces[0].PathStart;
        }

        public void Reset() => X = 0;

        public void Advance(int hold, float before, float after)
        {
            float rise = after - before;
            if (rise <= 0) return;
            var face = course.FaceFor(hold);
            Vector2 entry = face.PathStart - origin;
            float remaining = entry.y - before;
            if (remaining > 0)
            {
                float transition = Mathf.Min(rise, remaining);
                X = Mathf.Lerp(X, entry.x, transition / remaining);
            }
            else
            {
                // A jump or a long pull may pass the entry height. Resume smoothly
                // toward whichever face is actually held, including a skipped first grip.
                X = Mathf.MoveTowards(X, entry.x, rise);
            }
        }
    }
}
#endif
