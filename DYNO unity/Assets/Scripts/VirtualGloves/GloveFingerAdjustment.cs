#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using UnityEngine.XR.Hands;
namespace SuperVision.VirtualGloves
{
    // Designer V3 correction, owned by one rig and applied after each fresh base pose.
    internal sealed class GloveFingerAdjustment
    {
        Transform index, indexNext, middle, middleNext, ring, ringNext, little, littleNext;
        public GloveFingerAdjustment(JointToTransformReference[] bones)
        {
            foreach (var b in bones)
            {
                switch (b.xrHandJointID)
                {
                    case XRHandJointID.IndexProximal: index=b.jointTransform; break;
                    case XRHandJointID.IndexIntermediate: indexNext=b.jointTransform; break;
                    case XRHandJointID.MiddleProximal: middle=b.jointTransform; break;
                    case XRHandJointID.MiddleIntermediate: middleNext=b.jointTransform; break;
                    case XRHandJointID.RingProximal: ring=b.jointTransform; break;
                    case XRHandJointID.RingIntermediate: ringNext=b.jointTransform; break;
                    case XRHandJointID.LittleProximal: little=b.jointTransform; break;
                    case XRHandJointID.LittleIntermediate: littleNext=b.jointTransform; break;
                }
            }
        }
        public void Apply()
        {
            if (!index || !indexNext || !middle || !middleNext || !ring || !ringNext || !little || !littleNext) return;
            Vector3 forward = middleNext.position - middle.position;
            Vector3 across = little.position - index.position;
            Vector3 normal = Vector3.Cross(across, forward);
            if (normal.sqrMagnitude < 0.00000001f) return;
            normal.Normalize();
            forward = Vector3.ProjectOnPlane(forward, normal);
            if (forward.sqrMagnitude < 0.00000001f) return;
            Vector3 indexDir = Vector3.ProjectOnPlane(indexNext.position - index.position, normal);
            Vector3 ringDir = Vector3.ProjectOnPlane(ringNext.position - ring.position, normal);
            Vector3 littleDir = Vector3.ProjectOnPlane(littleNext.position - little.position, normal);
            if (indexDir.sqrMagnitude < 0.00000001f || ringDir.sqrMagnitude < 0.00000001f || littleDir.sqrMagnitude < 0.00000001f) return;
            float indexAngle = Vector3.SignedAngle(forward, indexDir, normal);
            float ringAngle = Vector3.SignedAngle(forward, ringDir, normal);
            float littleAngle = Vector3.SignedAngle(forward, littleDir, normal);
            float side = Mathf.Sign(Vector3.SignedAngle(forward, forward + across, normal));
            if (side == 0f) return;
            // Keep the live pose, reducing splay modestly (at most 6 degrees).
            float indexCorrection = Mathf.Clamp(-indexAngle * .30f, -6f, 6f);
            float ringCorrection = Mathf.Clamp(-ringAngle * .30f, -6f, 6f);
            float littleCorrection = Mathf.Clamp(-littleAngle * .25f, -6f, 6f);
            float adjustedRing = ringAngle + ringCorrection;
            float adjustedLittle = littleAngle + littleCorrection;
            // If ring and little point inward over each other, give the little finger
            // a little room, with a strict correction limit.
            if (side * (adjustedLittle - adjustedRing) < 11f)
                littleCorrection += side * Mathf.Min(12f, 11f - side * (adjustedLittle - adjustedRing));
            index.rotation = Quaternion.AngleAxis(indexCorrection, normal) * index.rotation;
            ring.rotation = Quaternion.AngleAxis(ringCorrection, normal) * ring.rotation;
            little.rotation = Quaternion.AngleAxis(littleCorrection, normal) * little.rotation;
        }
    }
}
#endif

