#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using SuperVision.VirtualGloves;
using UnityEngine;
using UnityEngine.XR.Hands;

// Presentation-only adjustment; tracking data and grip calculations are unchanged.
[DefaultExecutionOrder(32000)]
public sealed class DYNOGloveFingerAdjustmentV3 : MonoBehaviour
{
    sealed class Hand
    {
        public VirtualGloveRig rig;
        public Transform index, indexNext, middle, middleNext, ring, ringNext, little, littleNext;
    }
    readonly List<Hand> hands = new List<Hand>(2);
    readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();
    XRHandSubsystem source;
    float nextSearch;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize()
    {
        var manager = new GameObject("DYNO Glove Visual Finger Adjustment V3");
        DontDestroyOnLoad(manager);
        manager.AddComponent<DYNOGloveFingerAdjustmentV3>();
    }

    void LateUpdate()
    {
        var previousV2 = FindFirstObjectByType<DYNOGloveFingerAdjustmentV2>();
        if (previousV2) Destroy(previousV2.gameObject);
        var previous = FindFirstObjectByType<DYNOGloveFingerAdjustment>();
        if (previous) Destroy(previous.gameObject);
        if (Time.unscaledTime >= nextSearch)
        {
            nextSearch = Time.unscaledTime + 0.5f;
            Refresh();
        }
        Apply(); // Runs after the presenter's LateUpdate.
    }

    void Refresh()
    {
        hands.RemoveAll(h => !h.rig);
        foreach (var rig in FindObjectsByType<VirtualGloveRig>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (hands.Exists(h => h.rig == rig)) continue;
            var driver = rig.GetComponentInChildren<XRHandSkeletonDriver>(true);
            if (!driver) continue;
            var h = new Hand { rig = rig };
            foreach (var b in driver.jointTransformReferences)
            {
                switch (b.xrHandJointID)
                {
                    case XRHandJointID.IndexProximal: h.index = b.jointTransform; break;
                    case XRHandJointID.IndexIntermediate: h.indexNext = b.jointTransform; break;
                    case XRHandJointID.MiddleProximal: h.middle = b.jointTransform; break;
                    case XRHandJointID.MiddleIntermediate: h.middleNext = b.jointTransform; break;
                    case XRHandJointID.RingProximal: h.ring = b.jointTransform; break;
                    case XRHandJointID.RingIntermediate: h.ringNext = b.jointTransform; break;
                    case XRHandJointID.LittleProximal: h.little = b.jointTransform; break;
                    case XRHandJointID.LittleIntermediate: h.littleNext = b.jointTransform; break;
                }
            }
            if (h.index && h.indexNext && h.middle && h.middleNext && h.ring && h.ringNext && h.little && h.littleNext) hands.Add(h);
        }
        if (source != null && source.running) return;
        if (source != null) source.updatedHands -= OnHandsUpdated;
        source = null;
        subsystems.Clear();
        SubsystemManager.GetSubsystems(subsystems);
        foreach (var candidate in subsystems)
            if (candidate.running) { source = candidate; source.updatedHands += OnHandsUpdated; break; }
    }

    void OnHandsUpdated(XRHandSubsystem subsystem, XRHandSubsystem.UpdateSuccessFlags flags, XRHandSubsystem.UpdateType type)
    {
        // The existing tracking subscriber has applied the newest before-render pose first.
        if (type == XRHandSubsystem.UpdateType.BeforeRender) Apply();
    }

    void Apply()
    {
        foreach (var h in hands)
        {
            if (!h.rig || !h.rig.Visible) continue;
            Vector3 forward = h.middleNext.position - h.middle.position;
            Vector3 across = h.little.position - h.index.position;
            Vector3 normal = Vector3.Cross(across, forward);
            if (normal.sqrMagnitude < 0.00000001f) continue;
            normal.Normalize();
            forward = Vector3.ProjectOnPlane(forward, normal);
            if (forward.sqrMagnitude < 0.00000001f) continue;
            Vector3 indexDir = Vector3.ProjectOnPlane(h.indexNext.position - h.index.position, normal);
            Vector3 ringDir = Vector3.ProjectOnPlane(h.ringNext.position - h.ring.position, normal);
            Vector3 littleDir = Vector3.ProjectOnPlane(h.littleNext.position - h.little.position, normal);
            if (indexDir.sqrMagnitude < 0.00000001f || ringDir.sqrMagnitude < 0.00000001f || littleDir.sqrMagnitude < 0.00000001f) continue;
            float indexAngle = Vector3.SignedAngle(forward, indexDir, normal);
            float ringAngle = Vector3.SignedAngle(forward, ringDir, normal);
            float littleAngle = Vector3.SignedAngle(forward, littleDir, normal);
            float side = Mathf.Sign(Vector3.SignedAngle(forward, forward + across, normal));
            if (side == 0f) continue;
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
            h.index.rotation = Quaternion.AngleAxis(indexCorrection, normal) * h.index.rotation;
            h.ring.rotation = Quaternion.AngleAxis(ringCorrection, normal) * h.ring.rotation;
            h.little.rotation = Quaternion.AngleAxis(littleCorrection, normal) * h.little.rotation;
        }
    }
    void OnDestroy() { if (source != null) source.updatedHands -= OnHandsUpdated; }
}
#endif
