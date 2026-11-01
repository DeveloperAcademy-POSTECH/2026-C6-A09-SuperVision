#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.XR.Hands;
using SuperVision.CourseStart;
using SuperVision.VirtualGloves;
public static class VirtualGloveChecks
{
    sealed class OffsetMapping : IGlovePoseMapping
    {
        public void Map(int hand, IReadOnlyGlovePose source, GlovePose target)
        {
            target.Reset(source.Tracked, source.Timestamp);
            for (int i = 0; i < GlovePose.JointCount; i++)
                if (source.TryGetJoint(i, out var pose)) { pose.position += Vector3.right; target.SetJoint(i, pose); }
        }
    }
    public static void Verify(PlaceholderCourseView view)
    {
        var presenter = view.Gloves;
        Check(presenter != null && !presenter.IsVisible(0) && !presenter.IsVisible(1), "No tracked data must not show bind-pose hands");
        var rigs = presenter.GetComponentsInChildren<VirtualGloveRig>();
        Check(rigs.Length == 2, "Exactly two gloves per game");
        var pose = new GlovePose(); double now = Time.realtimeSinceStartupAsDouble;
        pose.Reset(true, now);
        var driver = rigs[0].GetComponentInChildren<XRHandSkeletonDriver>();
        foreach (var bone in driver.jointTransformReferences)
            if (bone.jointTransform != null && bone.xrHandJointID != XRHandJointID.Palm)
                pose.SetJoint(bone.xrHandJointID.ToIndex(), new Pose(bone.jointTransform.position + new Vector3(.03f,.05f,.08f), bone.jointTransform.rotation));
        pose.TryGetJoint(XRHandJointID.Wrist.ToIndex(), out var original);
        presenter.SubmitSimulatedPose(0, pose);
        Check(presenter.IsVisible(0) && !presenter.IsVisible(1), "Palm unavailable supported; hands independent");
        foreach (var bone in driver.jointTransformReferences)
            if (pose.TryGetJoint(bone.xrHandJointID.ToIndex(), out var expected))
            {
                Check(Vector3.Distance(bone.jointTransform.position, expected.position) < .00001f, "1:1 world position");
                Check(Quaternion.Angle(bone.jointTransform.rotation, expected.rotation) < .01f, "1:1 joint rotation");
            }
        Check(rigs[0].GetComponentsInChildren<Collider>().Length == 0, "Display must not add colliders");
        foreach (var behaviour in rigs[0].GetComponentsInChildren<MonoBehaviour>())
            if (behaviour != rigs[0]) Check(!behaviour.enabled, "Sample auto drivers disabled");
        presenter.SetMapping(new OffsetMapping()); presenter.SubmitSimulatedPose(0, pose);
        pose.TryGetJoint(XRHandJointID.Wrist.ToIndex(), out var unchanged);
        Check(unchanged.position == original.position, "Display mapping cannot overwrite raw source");
        Check(Vector3.Distance(driver.rootTransform.position, original.position + Vector3.right) < .00001f, "Replaceable display transform");
        presenter.SetMapping(null); presenter.SubmitSimulatedPose(0, pose);
        var scenery = view.ClimbRun.transform.Find("Climb moving scenery");
        var before = driver.rootTransform.position; var saved = scenery.localPosition;
        scenery.localPosition += Vector3.down * 2;
        Check(driver.rootTransform.position == before, "Scenery motion cannot move glove"); scenery.localPosition = saved;
        rigs[0].Apply(pose, now + .2); Check(!presenter.IsVisible(0), "Stale samples hidden");
        presenter.SubmitSimulatedPose(0, pose); Check(presenter.IsVisible(0), "Fresh recovery restores hand");
        pose.Reset(false, now); presenter.SubmitSimulatedPose(0, pose); Check(!presenter.IsVisible(0), "Loss hides only affected hand");
        pose.Reset(true, now); pose.SetJoint(0, new Pose(new Vector3(float.NaN,0,0), Quaternion.identity));
        presenter.SubmitSimulatedPose(0, pose); Check(!presenter.IsVisible(0), "Invalid/incomplete pose hidden");
        Debug.Log("VIRTUAL_GLOVE_CHECKS_PASSED identity/world/palm/mapping/raw-isolation/stale/loss/recovery/scenery");
    }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
#endif
