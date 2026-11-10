#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Motion and contact are different points in the same fixed, metre-based game frame.
    public struct ClimbHandFrame
    {
        public Vector3 wrist, contact, measurementPalm;
        public bool measurementPalmKnown, wristKnown;
        public bool tracked, gripKnown, squeezed;
        public double sourceTime;
    }
    public struct ClimbMotion
    {
        public bool valid;
        public Vector3 delta;
        public float downSpeed;
    }
    // FastPull retains its legacy numeric value; valid speed alone no longer releases a grip.
    public enum ClimbRelease { None, Relaxed, FastPull, TrackingLost, Discontinuity, Paused, SupportChanged, ExcessSlack }
    public interface IClimbContacts
    {
        int Count { get; }
        float Height(int hold);
        float Distance(int hold, Vector3 gameContact);
    }
    // Replace this provider when the teammate's refined grip implementation is ready.
    // It does not own movement or course completion.
    public interface IClimbGripProvider
    {
        int Held(int hand);
        ClimbRelease LastRelease(int hand);
        void Step(int hand, ClimbHandFrame frame, ClimbMotion motion, IClimbContacts contacts);
        void Release(int hand, ClimbRelease cause);
        void Suspend();
    }
    [System.Serializable]
    public sealed class ClimbPrototypeSettings
    {
        public bool autoGrab = true;
        public float contactPadding = .025f, exitMargin = .035f, maximumGripSlack = .18f;
        public float minimumPullSpeed = .008f;
        public float discontinuitySpeed = 2.5f, maximumStep = .15f, maximumGap = .12f;
        public float stableSeconds = .05f, minimumDownFraction = .65f;
        public void Validate()
        {
            float[] values = { contactPadding,exitMargin,maximumGripSlack,minimumPullSpeed,discontinuitySpeed,maximumStep,maximumGap,stableSeconds,minimumDownFraction };
            foreach(float v in values) if(float.IsNaN(v)||float.IsInfinity(v)||v<0) throw new System.ArgumentException("Invalid prototype settings");
            if(discontinuitySpeed<=minimumPullSpeed || maximumGripSlack<=contactPadding || maximumGap<=0 || maximumStep<=0 || minimumDownFraction>1)
                throw new System.ArgumentException("Invalid prototype thresholds");
        }
    }
}
#endif
