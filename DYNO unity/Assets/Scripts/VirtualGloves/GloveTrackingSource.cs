#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace SuperVision.VirtualGloves
{
    // Observes the existing subsystem. Does not start/stop tracking or own an ARKit session.
    public sealed class GloveTrackingSource : MonoBehaviour
    {
        readonly List<XRHandSubsystem> systems = new List<XRHandSubsystem>();
        readonly GlovePose[] frames = { new GlovePose(), new GlovePose() };
        XRHandSubsystem source;
        // An immersive-space hand provider can be replaced while the former provider
        // still reports running.  Do not remain subscribed to that quiet provider.
        const double SourceSilenceSeconds = .5;
        double lastCaptureTime = double.NegativeInfinity;
        public event Action<int, IReadOnlyGlovePose> Updated;
        void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (source != null && source.running && now - lastCaptureTime <= SourceSilenceSeconds) return;
            Detach(); systems.Clear(); SubsystemManager.GetSubsystems(systems);
            foreach (var candidate in systems)
                if (candidate.running) { source = candidate; source.updatedHands += Capture; lastCaptureTime = now; break; }
        }
        void Capture(XRHandSubsystem subsystem, XRHandSubsystem.UpdateSuccessFlags flags, XRHandSubsystem.UpdateType type)
        {
            if (subsystem != source) return;
            lastCaptureTime = Time.realtimeSinceStartupAsDouble;
            // Render both Dynamic and BeforeRender updates; no Swift round-trip.
            var origin = Camera.main != null ? Camera.main.transform.parent : null;
            for (int h = 0; h < 2; h++)
            {
                var hand = h == 0 ? subsystem.leftHand : subsystem.rightHand;
                var updated = (flags & (h == 0 ? XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints : XRHandSubsystem.UpdateSuccessFlags.RightHandJoints)) != 0;
                // A render-only update may contain no new joints. Keep the last fresh
                // dynamic pose; explicit tracking loss and the rig timeout still hide it.
                if (!updated && hand.isTracked) continue;
                var frame = frames[h]; frame.Reset(updated && hand.isTracked, Time.realtimeSinceStartupAsDouble);
                if (frame.Tracked)
                    for (int i = 0; i < GlovePose.JointCount; i++)
                        if (hand.GetJoint(XRHandJointIDUtility.FromIndex(i)).TryGetPose(out var pose))
                        {
                            if (origin != null) pose = new Pose(origin.TransformPoint(pose.position), origin.rotation * pose.rotation);
                            frame.SetJoint(i, pose);
                        }
                Updated?.Invoke(h, frame);
            }
        }
        void Detach()
        {
            if (source != null) source.updatedHands -= Capture;
            source = null;
            lastCaptureTime = double.NegativeInfinity;
            for (int h = 0; h < 2; h++) { frames[h].Reset(false, Time.realtimeSinceStartupAsDouble); Updated?.Invoke(h, frames[h]); }
        }
        void OnDisable() => Detach();
    }
}
#endif
