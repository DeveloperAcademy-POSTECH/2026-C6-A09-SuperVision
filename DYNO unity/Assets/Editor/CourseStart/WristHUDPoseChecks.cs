#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.VirtualGloves;
using UnityEngine.XR.Hands;

public static class WristHUDPoseChecks
{
    [MenuItem("Tools/SuperVision/Verify Wrist HUD Pose %#&w")]
    public static void Run()
    {
        var head = new GameObject("Wrist HUD test head");
        int checks = 0;
        void Check(bool condition, string reason) { if (!condition) throw new Exception(reason); checks++; }
        try {
            foreach (string name in new[] { "WristHUD", "WristHUDInk" }) {
                var shader = Resources.Load<Shader>(name);
                Check(shader != null && shader.isSupported, name + " shader is available on current graphics device");
                var material = new Material(shader);
                try {
                    Check(material.SetPass(0), name + " render pass compiles");
                    Check(!ShaderUtil.ShaderHasError(shader), name + " shader has no compiler errors");
                } finally { UnityEngine.Object.DestroyImmediate(material); }
            }
            foreach (float yaw in new[] { 0f, 70f, 180f }) {
                head.transform.SetPositionAndRotation(new Vector3(2, 1.6f, -3), Quaternion.Euler(0, yaw, 0));
                for (int hand = 0; hand < 2; hand++) {
                    var wrist = head.transform.TransformPoint(new Vector3(hand == 0 ? -.18f : .18f, -.21f, .55f));
                    var forward = head.transform.right * (hand == 0 ? 1 : -1);
                    var palm = head.transform.forward;
                    bool Pose(Vector3 w, Vector3 f, Vector3 b) => WristPauseHUD.WatchPose(w, f, b, head.transform, hand, false);
                    Check(Pose(wrist, forward, palm), "Both hands accept back-facing pose in rotated world frames");
                    Check(!Pose(wrist, forward, -palm), "Palm toward viewer must not activate");
                    Check(!Pose(wrist, -forward, palm), "Outward fingers must not activate");
                    Check(!Pose(wrist, head.transform.up, palm), "Upward climbing reach must not activate");
                    Check(!Pose(head.transform.position + head.transform.forward * .1f, forward, palm), "Too close");
                    Check(!Pose(head.transform.position + head.transform.forward, forward, palm), "Too far");
                    Check(!Pose(wrist, Vector3.zero, palm), "Missing finger direction");
                    foreach (float roll in new[] { -30f, 0f, 30f }) {
                        var rotation = Quaternion.AngleAxis(roll, head.transform.forward);
                        var expectedRight = rotation * head.transform.right;
                        var orientation = WristPauseHUD.WristRotation(rotation * forward, palm, head.transform.forward, hand);
                        Check(Vector3.Dot(orientation * Vector3.right, expectedRight) > .999f, "Capsule roll follows either wrist without mirroring text");
                        var rolledForward = rotation * forward;
                        // Independent back-facing fixture: little-finger side is above
                        // the thumb side when the fingers point inward.
                        var thumb = rotation * -head.transform.up;
                        var offset = WristPauseHUD.WristPosition(wrist, rolledForward, palm, hand) - wrist;
                        Check(Mathf.Abs(Vector3.Dot(offset, thumb) + .065f) < .0001f, "Capsule clears wrist on anatomical little-finger side after roll");
                        Check(Mathf.Abs(Vector3.Dot(offset, rolledForward) + .04f) < .0001f, "Capsule sits toward forearm, not fingers");
                        Check(Mathf.Abs(Vector3.Dot(offset, palm) + .015f) < .0001f, "Capsule lifted off back side of wrist");
                    }
                    foreach (float tilt in new[] { 20f, 70f }) {
                        var rotation = Quaternion.AngleAxis(tilt, head.transform.right);
                        var orientation = WristPauseHUD.WristRotation(forward, rotation * palm, head.transform.forward, hand);
                        float angle = Vector3.Angle(orientation * Vector3.forward, head.transform.forward);
                        Check(Mathf.Abs(angle - Mathf.Min(tilt, 50)) < .05f, "Wrist tilt follows naturally with 50 degree readability limit");
                    }
                    foreach (float size in new[] { .6f, 1f, 1.4f }) {
                        var middle = wrist + forward * (.08f * size);
                        // Back facing viewer, fingers inward: index is below little.
                        var index = wrist + forward * (.075f * size) - head.transform.up * (.025f * size);
                        var little = wrist + forward * (.075f * size) + head.transform.up * (.025f * size);
                        bool Joints(Vector3 i, Vector3 l) => WristPauseHUD.WatchJoints(hand, wrist, middle, i, l, head.transform, false);
                        Check(Joints(index, little), "Anatomical back-facing metre-scale joints must pass");
                        Check(!Joints(little, index), "Palm-facing joint geometry rejected");
                        Check(!WristPauseHUD.WatchJoints(hand, wrist, middle, little, index, head.transform, true), "Palm-facing geometry also rejected while retaining HUD");
                        Check(!Joints(index, index), "Coincident side joints rejected");
                    }
                }
            }
            Check(WristPauseHUD.PinchContains(new Vector3(0, .021f, 0)), "Pinch accepts the expanded 8 mm edge allowance");
            Check(!WristPauseHUD.PinchContains(new Vector3(0, .023f, 0)), "Pinch outside expanded edge rejected");
            Check(!WristPauseHUD.PinchContains(new Vector3(.045f, .02f, 0)), "Pinch still respects rounded corners");
            VerifyRetentionAndRearm(Check);
            VerifyRenderedGlove(Check);
            VerifyDirectTouch(Check);
            Debug.Log("WRIST_HUD_POSE_CHECKS_PASSED assertions=" + checks);
        } finally { UnityEngine.Object.DestroyImmediate(head); }
    }
    static void VerifyRetentionAndRearm(Action<bool, string> check)
    {
        var head = new GameObject("Wrist HUD retention head");
        try {
            for (int hand = 0; hand < 2; hand++) {
                var wrist = new Vector3(0, 0, .5f);
                var inward = Vector3.right * (hand == 0 ? 1 : -1);
                foreach (float angle in new[] { 34f, 36f, 44f, 46f, 60f, 75f }) {
                    var palm = Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward;
                    check(WristPauseHUD.WatchPose(wrist, inward, palm, head.transform, hand, false) == (angle < 35f), "Back-facing acquisition requires a deliberate 35 degree watch pose");
                    check(WristPauseHUD.WatchPose(wrist, inward, palm, head.transform, hand, true) == (angle < 45f), "Back-facing retention ends at 45 degrees");
                    var fingers = Quaternion.AngleAxis(angle, Vector3.forward) * inward;
                    check(WristPauseHUD.WatchPose(wrist, fingers, Vector3.forward, head.transform, hand, false) == (angle < 35f), "Inward-finger acquisition also requires 35 degrees");
                    check(WristPauseHUD.WatchPose(wrist, fingers, Vector3.forward, head.transform, hand, true) == (angle < 45f), "Inward-finger retention ends at 45 degrees");
                }
            }
            var left = new WristPauseHUD.PauseRearm();
            var right = new WristPauseHUD.PauseRearm();
            check(!left.Waiting && !right.Waiting, "Initial game does not require a release");
            left.Block(); right.Block();
            left.Observe(true, true); right.Observe(true, true);
            check(left.Waiting && right.Waiting, "Holding call pose through pause/resume cannot reopen HUD");
            left.Observe(false, false);
            check(left.Waiting, "Tracking loss cannot count as leaving the call pose");
            left.Observe(true, false);
            check(!left.Waiting && right.Waiting, "Left hand rearms without requiring right-hand movement");
            left.Observe(true, true);
            check(!left.Waiting, "Returning to call pose after release stays eligible");
            right.Observe(true, false);
            check(!right.Waiting, "Right hand rearms independently after a tracked release");
            left.Block();
            check(left.Waiting, "Every new pause requires another release");
        } finally { UnityEngine.Object.DestroyImmediate(head); }
    }
    sealed class AffectedOffset : IGlovePoseMapping
    {
        public int hand;
        public readonly Vector3 offset = new Vector3(.12f, .07f, -.08f);
        public void Map(int h, IReadOnlyGlovePose source, GlovePose target)
        {
            target.Reset(source.Tracked, source.Timestamp);
            for (int j = 0; j < GlovePose.JointCount; j++)
                if (source.TryGetJoint(j, out var pose)) {
                    if (h == hand) pose.position += offset;
                    target.SetJoint(j, pose);
                }
        }
    }
    static void VerifyDirectTouch(Action<bool, string> check)
    {
        foreach (var rotation in new[] { Quaternion.identity, Quaternion.Euler(23, 70, -30), Quaternion.Euler(-30, 180, 25) }) {
            var center = new Vector3(.2f, 1.1f, -.4f);
            Vector3 Point(float x, float y, float z) => center + rotation * new Vector3(x, y, z);
            float Near(float x, float y, float z) => WristPauseHUD.TouchProximity(Point(x, y, z), center, rotation);
            check(Near(0, 0, -.07f) == 0, "Distant fingertip has no contact highlight");
            check(Near(0, 0, -.02f) > Near(0, 0, -.04f), "Highlight increases toward capsule front");
            check(Near(0, 0, .01f) == 0, "Finger beyond contact volume has no highlight");
            check(Near(0, 0, .004f) > 0, "Guidance remains visible inside the contact depth");
            check(Near(.06f, .04f, -.01f) == 0, "Finger outside rounded outline has no contact highlight");
            var touch = new WristPauseHUD.DirectTouchState();
            check(!touch.Step(Point(0, 0, -.03f), center, rotation, 1), "Initial fingertip sample cannot click");
            check(touch.Step(Point(0, 0, 0), center, rotation, 1.016), "Front contact pauses without pinch or dwell");
            check(!touch.Step(Point(0, 0, .002f), center, rotation, 1.032), "Holding contact does not repeat");
            check(!touch.Step(Point(0, 0, -.03f), center, rotation, 1.048), "Withdrawal does not click");
            check(touch.Step(Point(0, 0, .02f), center, rotation, 1.064), "Swept fast press is not missed between frames");
            touch = default;
            touch.Step(Point(0, 0, .03f), center, rotation, 2);
            check(!touch.Step(Point(0, 0, -.03f), center, rotation, 2.016), "Back-to-front approach rejected");
            touch = default;
            touch.Step(Point(.04f, .02f, -.03f), center, rotation, 3);
            check(!touch.Step(Point(.04f, .02f, 0), center, rotation, 3.016), "Outside rounded corner rejected");
            touch = default;
            touch.Step(Point(0, 0, 0), center, rotation, 4);
            check(!touch.Step(Point(0, 0, .002f), center, rotation, 4.016), "HUD appearing around fingertip does not click");
            touch = default;
            touch.Step(Point(0, 0, -.03f), center, rotation, 5);
            check(!touch.Step(Point(0, 0, 0), center, rotation, 5.2), "Stale tracking gap cannot produce touch");
            touch = default;
            touch.Step(Point(0, 0, -.3f), center, rotation, 6);
            check(!touch.Step(Point(0, 0, 0), center, rotation, 6.016), "Large tracking discontinuity rejected");
            touch = default;
            touch.Step(Point(0, 0, -.016f), center, rotation, 6.1);
            check(touch.Step(Point(0, 0, -.009f), center, rotation, 6.116), "Close front approach enters volume without 18 mm run-up");
            touch = default;
            touch.Step(Point(0, .03f, -.002f), center, rotation, 6.2);
            check(touch.Step(Point(0, .019f, -.002f), center, rotation, 6.216), "Side entry inside enlarged contact edge accepted");
            check(!touch.Step(Point(0, .018f, -.002f), center, rotation, 6.232), "Contact jitter does not repeat");
            check(!touch.Step(Point(0, .03f, -.002f), center, rotation, 6.248), "Side withdrawal rearms without clicking");
            check(touch.Step(Point(0, .019f, -.002f), center, rotation, 6.264), "A fresh side press after release is accepted");
            touch = default;
            touch.Step(Point(-.07f, 0, -.002f), center, rotation, 6.3);
            check(touch.Step(Point(.07f, 0, -.002f), center, rotation, 6.316), "Swept lateral contact crossing whole capsule is not skipped");
            touch = default;
            touch.Step(Point(0, .03f, .02f), center, rotation, 6.4);
            check(!touch.Step(Point(0, 0, 0), center, rotation, 6.416), "Diagonal rear entry rejected");
            touch = default;
            touch.Step(Point(0, 0, -.014f), center, rotation, 6.5);
            check(!touch.Step(Point(0, 0, -.009f), center, rotation, 6.516), "Initial near-overlap requires release hysteresis before activation");
            touch = default;
            var stationary = Point(0, 0, -.03f);
            touch.Step(stationary, center, rotation, 7);
            check(!touch.Step(stationary, center + rotation * new Vector3(0, 0, -.03f), rotation, 7.016), "Capsule moving onto stationary finger cannot click");
        }
    }
    static void VerifyRenderedGlove(Action<bool, string> check)
    {
        var root = new GameObject("Wrist HUD rendered glove fixture");
        try {
            var presenter = root.AddComponent<VirtualGlovePresenter>();
            presenter.Initialize(
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Hand/DYNO Left Glove Tracking.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Hand/DYNO Right Glove Tracking.prefab"),
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/VirtualGlove.mat"));
            var rigs = root.GetComponentsInChildren<VirtualGloveRig>();
            var samples = new[] { new GlovePose(), new GlovePose() };
            var baseline = new Vector3[2];
            for (int h = 0; h < 2; h++) {
                samples[h].Reset(true, Time.realtimeSinceStartupAsDouble);
                foreach (var bone in rigs[h].GetComponentInChildren<XRHandSkeletonDriver>(true).jointTransformReferences)
                    if (bone.jointTransform != null && bone.xrHandJointID != XRHandJointID.Palm)
                        samples[h].SetJoint(bone.xrHandJointID.ToIndex(), new Pose(bone.jointTransform.position, bone.jointTransform.rotation));
                presenter.SubmitSimulatedPose(h, samples[h]);
                check(WristPauseHUD.TryGetRenderedFrame(presenter, h, out var w, out var f, out var p), "Visible authored glove supplies HUD frame");
                baseline[h] = WristPauseHUD.WristPosition(w, f, p, h);
            }
            var mapping = new AffectedOffset(); presenter.SetMapping(mapping);
            for (int affected = 0; affected < 2; affected++) {
                mapping.hand = affected;
                for (int h = 0; h < 2; h++) {
                    samples[h].TryGetJoint(XRHandJointID.Wrist.ToIndex(), out var raw);
                    presenter.SubmitSimulatedPose(h, samples[h]);
                    check(WristPauseHUD.TryGetRenderedFrame(presenter, h, out var w, out var f, out var p), "Mapped glove supplies HUD frame");
                    var expectedOffset = h == affected ? mapping.offset : Vector3.zero;
                    check(Vector3.Distance(w, raw.position + expectedOffset) < .00001f, "HUD wrist matches rendered affected/healthy glove");
                    check(Vector3.Distance(WristPauseHUD.WristPosition(w, f, p, h), baseline[h] + expectedOffset) < .0001f, "Capsule receives display offset exactly once");
                    samples[h].TryGetJoint(XRHandJointID.Wrist.ToIndex(), out var unchanged);
                    check(unchanged.position == raw.position, "HUD never changes patient sensor sample");
                }
            }
            presenter.SetPresentationEnabled(false);
            for (int h = 0; h < 2; h++)
                check(!WristPauseHUD.TryGetRenderedFrame(presenter, h, out _, out _, out _), "Suppressed glove has no HUD frame");
        } finally { UnityEngine.Object.DestroyImmediate(root); }
    }
}
#endif
