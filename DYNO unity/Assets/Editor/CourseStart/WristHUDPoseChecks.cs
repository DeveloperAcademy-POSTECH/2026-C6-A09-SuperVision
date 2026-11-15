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
                    var palm = -head.transform.forward;
                    bool Pose(Vector3 w, Vector3 f, Vector3 b) => WristPauseHUD.WatchPose(w, f, b, head.transform, hand, false);
                    Check(Pose(wrist, forward, palm), "Both hands accept palm-facing pose in rotated world frames");
                    Check(!Pose(wrist, forward, -palm), "Back toward viewer must not activate");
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
                        // Independent anatomical fixture: palm-facing pose has
                        // thumb-side knuckles above little-side knuckles for both hands.
                        var thumb = rotation * head.transform.up;
                        var offset = WristPauseHUD.WristPosition(wrist, rolledForward, palm, hand) - wrist;
                        Check(Mathf.Abs(Vector3.Dot(offset, thumb) - .065f) < .0001f, "Capsule clears wrist on anatomical thumb side after roll");
                        Check(Mathf.Abs(Vector3.Dot(offset, rolledForward) + .04f) < .0001f, "Capsule sits toward forearm, not fingers");
                        Check(Mathf.Abs(Vector3.Dot(offset, palm) - .015f) < .0001f, "Capsule lifted off palm side of wrist");
                    }
                    foreach (float tilt in new[] { 20f, 70f }) {
                        var rotation = Quaternion.AngleAxis(tilt, head.transform.right);
                        var orientation = WristPauseHUD.WristRotation(forward, rotation * palm, head.transform.forward, hand);
                        float angle = Vector3.Angle(orientation * Vector3.forward, head.transform.forward);
                        Check(Mathf.Abs(angle - Mathf.Min(tilt, 50)) < .05f, "Wrist tilt follows naturally with 50 degree readability limit");
                    }
                    foreach (float size in new[] { .6f, 1f, 1.4f }) {
                        var middle = wrist + forward * (.08f * size);
                        // Palm facing viewer, fingers inward: index is above little.
                        var index = wrist + forward * (.075f * size) + head.transform.up * (.025f * size);
                        var little = wrist + forward * (.075f * size) - head.transform.up * (.025f * size);
                        bool Joints(Vector3 i, Vector3 l) => WristPauseHUD.WatchJoints(hand, wrist, middle, i, l, head.transform, false);
                        Check(Joints(index, little), "Anatomical palm-facing metre-scale joints must pass");
                        Check(!Joints(little, index), "Back-facing joint geometry rejected");
                        Check(!WristPauseHUD.WatchJoints(hand, wrist, middle, little, index, head.transform, true), "Back-facing geometry also rejected while retaining HUD");
                        Check(!Joints(index, index), "Coincident side joints rejected");
                    }
                }
            }
            VerifyRenderedGlove(Check);
            VerifyDirectTouch(Check);
            Debug.Log("WRIST_HUD_POSE_CHECKS_PASSED assertions=" + checks);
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
            check(Near(0, 0, .01f) == 0, "Finger behind capsule has no contact highlight");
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
