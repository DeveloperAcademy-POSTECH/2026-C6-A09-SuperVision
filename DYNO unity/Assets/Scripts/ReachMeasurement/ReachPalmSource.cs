using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;

// Separate from the climbing follower: existing climbing scenes keep IndexTip behavior.
public sealed class ReachPalmSource : MonoBehaviour
{
    public Transform trackingSpace;
    public bool rightHand = true;
    public event Action<Vector3, Vector3, double, bool> Observed;
    public string Status { get; private set; } = "Waiting for hand tracking";
    readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();
    XRHandSubsystem subsystem;
    double lastUpdate;
    bool valid;
    Vector3 simulated;
    public string UnavailableReason { get; private set; } = "unknownUnavailable";
    public string QualityReason => valid && Time.realtimeSinceStartupAsDouble - lastUpdate >= 0.25 ? "staleObservation" : valid ? "valid" : UnavailableReason;
    public bool IsValid => valid && Time.realtimeSinceStartupAsDouble - lastUpdate < 0.25;
    public bool IsSimulated {
        get {
#if UNITY_EDITOR
            return true;
#else
            return false;
#endif
        }
    }
    void Start() {
        var head = Camera.main;
        simulated = head != null ? head.transform.position + head.transform.forward * 0.45f - Vector3.up * 0.15f : new Vector3(0, 1.2f, 0.45f);
    }
    void Update() {
#if UNITY_EDITOR
        var keys = Keyboard.current;
        Vector3 move = Vector3.zero;
        if (keys != null) {
            if (keys.aKey.isPressed) move.x -= 1;
            if (keys.dKey.isPressed) move.x += 1;
            if (keys.qKey.isPressed) move.y -= 1;
            if (keys.eKey.isPressed) move.y += 1;
            if (keys.wKey.isPressed) move.z += 1;
            if (keys.sKey.isPressed) move.z -= 1;
        }
        simulated += move * (0.25f * Time.unscaledDeltaTime);
        bool tracked = keys == null || !keys.tKey.isPressed;
        Status = tracked ? "EDITOR simulated hand" : "EDITOR simulated loss";
        Publish(simulated - Vector3.up * 0.04f, simulated + Vector3.up * 0.04f, tracked);
#else
        if (subsystem == null || !subsystem.running) {
            Unsubscribe();
            subsystems.Clear();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var item in subsystems) if (item.running) { subsystem = item; break; }
            if (subsystem != null) subsystem.updatedHands += OnHands;
            else { valid = false; UnavailableReason = "providerUnavailable"; Status = "Hand subsystem not running"; }
        }
        if (!IsValid) { if (valid) UnavailableReason = "staleObservation"; valid = false; Status = "Waiting for fresh wrist and middle knuckle"; }
#endif
    }
    void OnHands(XRHandSubsystem source, XRHandSubsystem.UpdateSuccessFlags flags, XRHandSubsystem.UpdateType type) {
        if (type != XRHandSubsystem.UpdateType.Dynamic) return;
        var required = rightHand ? XRHandSubsystem.UpdateSuccessFlags.RightHandJoints : XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints;
        var hand = rightHand ? source.rightHand : source.leftHand;
        Pose wrist = default, knuckle = default;
        bool ok = (flags & required) != 0 && hand.isTracked && trackingSpace != null
            && hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out wrist)
            && hand.GetJoint(XRHandJointID.MiddleProximal).TryGetPose(out knuckle);
        Status = ok ? "Wrist and middle knuckle tracked" : "Hand or required joints unavailable";
        Publish(ok ? trackingSpace.TransformPoint(wrist.position) : Vector3.zero,
            ok ? trackingSpace.TransformPoint(knuckle.position) : Vector3.zero, ok);
    }
    void Publish(Vector3 wrist, Vector3 knuckle, bool tracked) {
        lastUpdate = Time.realtimeSinceStartupAsDouble;
        valid = tracked && Finite(wrist) && Finite(knuckle);
        UnavailableReason = valid ? "valid" : tracked ? "invalidCoordinates" : IsSimulated ? "simulatedUnavailable" : trackingSpace == null ? "trackingSpaceUnavailable" : "handOrRequiredJointUnavailable";
        Observed?.Invoke(wrist, knuckle, lastUpdate, valid);
    }
    public void SelectHand(bool useRight) { rightHand = useRight; valid = false; UnavailableReason = "handSelectionChanged"; }
    public static bool Finite(Vector3 p) => !float.IsNaN(p.x) && !float.IsInfinity(p.x) && !float.IsNaN(p.y) && !float.IsInfinity(p.y) && !float.IsNaN(p.z) && !float.IsInfinity(p.z);
    void Unsubscribe() { if (subsystem != null) subsystem.updatedHands -= OnHands; subsystem = null; }
    void OnDisable() { Unsubscribe(); valid = false; UnavailableReason = "sourceDisabled"; }
}
