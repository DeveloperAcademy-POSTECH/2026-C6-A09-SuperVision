#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace SuperVision.VirtualGloves
{
    // Visual-only retargeting for the project's XR Hands-compatible skeletons.
    // Does not change sensor poses, interaction joints, weights, or bind poses.
    internal sealed class StableGlovePose
    {
        readonly JointToTransformReference[] bones;
        readonly Vector3[] positions;
        readonly Quaternion[] rotations;
        readonly Pose[] samples;
        readonly bool[] validSamples;
        readonly Transform wrist;
        readonly Vector3 wristScale;
        readonly int wristIndex;
        readonly int[] sizeJoints = { XRHandJointID.IndexProximal.ToIndex(),
            XRHandJointID.MiddleProximal.ToIndex(), XRHandJointID.RingProximal.ToIndex() };
        readonly float referenceSpan;
        double lastSample = double.NegativeInfinity;
        float meanSize = 1, visualSize = 1, targetSize = 1;
        int sizeSamples;
        public bool SizeCalibrated { get; private set; }
        public float VisualSize => visualSize;

        public StableGlovePose(JointToTransformReference[] sortedBones)
        {
            bones = sortedBones;
            wristIndex = Array.FindIndex(bones, b => b.xrHandJointID == XRHandJointID.Wrist);
            if (wristIndex < 0) throw new InvalidOperationException("Glove wrist mapping missing");
            wrist = bones[wristIndex].jointTransform;
            wristScale = wrist.localScale;
            positions = new Vector3[bones.Length];
            rotations = new Quaternion[bones.Length];
            samples = new Pose[bones.Length];
            validSamples = new bool[bones.Length];
            float span = 0;
            for (int i = 0; i < bones.Length; i++)
            {
                var t = bones[i].jointTransform;
                if (t != wrist && !t.IsChildOf(wrist))
                    throw new InvalidOperationException("Glove bones must descend from the wrist");
                positions[i] = t.localPosition;
                rotations[i] = t.localRotation;
            }
            // Shift the visual finger roots across the palm in the authored rest pose.
            // The direction is derived from the rig, so it mirrors naturally for both hands.
            int index = Array.FindIndex(bones, b => b.xrHandJointID == XRHandJointID.IndexProximal);
            int middle = Array.FindIndex(bones, b => b.xrHandJointID == XRHandJointID.MiddleProximal);
            int ring = Array.FindIndex(bones, b => b.xrHandJointID == XRHandJointID.RingProximal);
            int little = Array.FindIndex(bones, b => b.xrHandJointID == XRHandJointID.LittleProximal);
            if (index < 0 || middle < 0 || ring < 0 || little < 0)
                throw new InvalidOperationException("Glove finger mapping missing");
            Vector3 across = (bones[index].jointTransform.position - bones[little].jointTransform.position).normalized;
            if (across.sqrMagnitude < .99f) throw new InvalidOperationException("Glove finger layout is degenerate");
            ShiftRoot(index, -across * .003f);
            ShiftRoot(little, -across * .003f);
            foreach (int id in sizeJoints)
            {
                int i = Array.FindIndex(bones, b => b.xrHandJointID.ToIndex() == id);
                if (i < 0) throw new InvalidOperationException("Glove palm-size joint missing");
                span += Vector3.Distance(wrist.position, bones[i].jointTransform.position);
            }
            referenceSpan = span;
            if (span < .001f) throw new InvalidOperationException("Glove rest skeleton is degenerate");
        }

        void ShiftRoot(int index, Vector3 worldOffset)
        {
            var parent = bones[index].jointTransform.parent;
            positions[index] += parent.InverseTransformVector(worldOffset);
        }

        public bool Apply(IReadOnlyGlovePose pose, double now)
        {
            if (pose == null || !pose.Tracked || double.IsNaN(now) ||
                double.IsInfinity(now) || !(now >= pose.Timestamp && now - pose.Timestamp <= .15)) return false;
            // Match the current climbing visibility contract. Missing optional joints use
            // authored local rotations instead of hiding an otherwise tracked hand.
            if (!pose.TryGetJoint(XRHandJointID.Wrist.ToIndex(), out _) ||
                !pose.TryGetJoint(XRHandJointID.MiddleDistal.ToIndex(), out _)) return false;
            for (int i = 0; i < bones.Length; i++)
            {
                validSamples[i] = false;
                if (bones[i].xrHandJointID == XRHandJointID.Palm) continue;
                if (!pose.TryGetJoint(bones[i].xrHandJointID.ToIndex(), out samples[i])) continue;
                var p = samples[i]; float q = Quaternion.Dot(p.rotation, p.rotation);
                if (!Finite(p.position.x) || !Finite(p.position.y) || !Finite(p.position.z) ||
                    !Finite(q) || q < .0001f) return false;
                samples[i].rotation = p.rotation.normalized;
                validSamples[i] = true;
            }
            if (pose.Timestamp > lastSample)
            {
                double dt = double.IsNegativeInfinity(lastSample) ? 0 : pose.Timestamp - lastSample;
                lastSample = pose.Timestamp;
                if (!SizeCalibrated)
                {
                    if (dt > .15) sizeSamples = 0;
                    float span = 0;
                    bool completeSize = true;
                    foreach (int id in sizeJoints)
                    {
                        if (!pose.TryGetJoint(id, out var p)) { completeSize = false; break; }
                        span += Vector3.Distance(samples[wristIndex].position, p.position);
                    }
                    float ratio = span / referenceSpan;
                    // Ignore implausible tracking; bound the visual adjustment deliberately.
                    if (completeSize && ratio >= .5f && ratio <= 1.7f)
                    {
                        if (sizeSamples == 0 || Mathf.Abs(ratio - meanSize) > meanSize * .03f)
                        { sizeSamples = 1; meanSize = ratio; }
                        else { sizeSamples++; meanSize += (ratio - meanSize) / sizeSamples; }
                        if (sizeSamples >= 24)
                        { targetSize = Mathf.Clamp(meanSize, .8f, 1.2f); SizeCalibrated = true; }
                    }
                    else sizeSamples = 0;
                }
                visualSize = Mathf.Lerp(visualSize, targetSize, 1 - Mathf.Exp(-8 * (float)Math.Min(dt, .05)));
            }
            wrist.localScale = wristScale * visualSize;
            wrist.SetPositionAndRotation(samples[wristIndex].position, samples[wristIndex].rotation);
            for (int i = 0; i < bones.Length; i++)
            {
                if (i == wristIndex) continue;
                var t = bones[i].jointTransform;
                t.localPosition = positions[i]; // Preserve authored segment lengths.
                if (!validSamples[i]) t.localRotation = rotations[i];
                else t.rotation = samples[i].rotation;
            }
            return true;
        }
        static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
    }
}
#endif
