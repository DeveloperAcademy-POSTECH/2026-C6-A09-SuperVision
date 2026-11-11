#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Hands.ProviderImplementation;

// Explicit editor fixture: never registered by application startup or included in a player.
public sealed class ReplayHandProvider : XRHandSubsystemProvider
{
    public const string Id = "DYNO-Synthetic-Hand-Replay";
    public static readonly Pose[][] Poses = { new Pose[XRHandJointID.EndMarker.ToIndex()], new Pose[XRHandJointID.EndMarker.ToIndex()] };
    public static readonly bool[] Tracked = { false, false };
    public static int MissingJoint = -1;
    public override void Start() { }
    public override void Stop() { }
    public override void Destroy() { }

    public static XRHandSubsystem Create()
    {
        var active = new List<XRHandSubsystem>(); SubsystemManager.GetSubsystems(active);
        if (active.Exists(s => s.running))
            throw new System.InvalidOperationException("Stop the real XR Hands provider before running the synthetic replay.");
        var descriptors = new List<XRHandSubsystemDescriptor>();
        SubsystemManager.GetSubsystemDescriptors(descriptors);
        var descriptor = descriptors.Find(d => d.id == Id);
        if (descriptor == null)
        {
            XRHandSubsystemDescriptor.Register(new XRHandSubsystemDescriptor.Cinfo { id = Id, providerType = typeof(ReplayHandProvider) });
            descriptors.Clear(); SubsystemManager.GetSubsystemDescriptors(descriptors);
            descriptor = descriptors.Find(d => d.id == Id);
        }
        Tracked[0] = Tracked[1] = false; MissingJoint = -1;
        return descriptor.Create();
    }

    public override void GetHandLayout(NativeArray<bool> layout)
    {
        for (int i = 0; i < layout.Length; i++) layout[i] = true;
    }

    public override XRHandSubsystem.UpdateSuccessFlags TryUpdateHands(XRHandSubsystem.UpdateType type,
        ref Pose leftRoot, NativeArray<XRHandJoint> left, ref Pose rightRoot, NativeArray<XRHandJoint> right)
    {
        var flags = XRHandSubsystem.UpdateSuccessFlags.None;
        for (int h = 0; h < 2; h++)
        {
            var joints = h == 0 ? left : right;
            for (int i = 0; i < joints.Length; i++)
                joints[i] = XRHandProviderUtility.CreateJoint(h == 0 ? Handedness.Left : Handedness.Right,
                    Tracked[h] && i != MissingJoint ? XRHandJointTrackingState.Pose : XRHandJointTrackingState.None,
                    XRHandJointIDUtility.FromIndex(i), Poses[h][i]);
            if (h == 0) leftRoot = Poses[h][XRHandJointID.Wrist.ToIndex()];
            else rightRoot = Poses[h][XRHandJointID.Wrist.ToIndex()];
            if (Tracked[h]) flags |= h == 0
                ? XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints | XRHandSubsystem.UpdateSuccessFlags.LeftHandRootPose
                : XRHandSubsystem.UpdateSuccessFlags.RightHandJoints | XRHandSubsystem.UpdateSuccessFlags.RightHandRootPose;
        }
        return flags;
    }
}
#endif
