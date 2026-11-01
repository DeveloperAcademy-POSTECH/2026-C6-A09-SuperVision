#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using UnityEngine.XR.Hands;

namespace SuperVision.VirtualGloves
{
    // Unity world space, metres. Mapping receives a read-only view of sensor data.
    public interface IReadOnlyGlovePose
    {
        bool Tracked { get; }
        double Timestamp { get; }
        bool TryGetJoint(int index, out Pose pose);
    }

    public sealed class GlovePose : IReadOnlyGlovePose
    {
        public static readonly int JointCount = XRHandJointID.EndMarker.ToIndex();
        readonly Pose[] joints = new Pose[JointCount];
        readonly bool[] valid = new bool[JointCount];
        public bool Tracked { get; private set; }
        public double Timestamp { get; private set; }
        public void Reset(bool tracked, double timestamp)
        {
            Tracked = tracked; Timestamp = timestamp;
            System.Array.Clear(valid, 0, valid.Length);
        }
        public void SetJoint(int index, Pose pose)
        {
            if (index < 0 || index >= JointCount) return;
            float q = Quaternion.Dot(pose.rotation, pose.rotation);
            if (!Finite(pose.position.x) || !Finite(pose.position.y) || !Finite(pose.position.z) || !Finite(q) || q < .0001f) return;
            pose.rotation = pose.rotation.normalized;
            joints[index] = pose; valid[index] = true;
        }
        public bool TryGetJoint(int index, out Pose pose)
        {
            pose = default;
            if (index < 0 || index >= JointCount || !valid[index]) return false;
            pose = joints[index]; return true;
        }
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    public interface IGlovePoseMapping
    {
        // Future amplification belongs here. Never feed display poses back into raw tracking.
        void Map(int hand, IReadOnlyGlovePose source, GlovePose destination);
    }

    public sealed class IdentityGlovePoseMapping : IGlovePoseMapping
    {
        public void Map(int hand, IReadOnlyGlovePose source, GlovePose destination)
        {
            destination.Reset(source.Tracked, source.Timestamp);
            for (int i = 0; i < GlovePose.JointCount; i++)
                if (source.TryGetJoint(i, out var pose)) destination.SetJoint(i, pose);
        }
    }
}
#endif
