#if UNITY_EDITOR
using System;
using System.Reflection;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ReachMeasurementVerification
{
    const string Key = "ReachMeasurement.VerifyPlay";
    static double entered;
    public static void VerifyPlayBatch() {
        ReachMeasurementSetup.OpenPreview();
        SessionState.SetBool(Key, true);
        EditorApplication.isPlaying = true;
    }
    [InitializeOnLoadMethod]
    static void Initialize() {
        if (!SessionState.GetBool(Key, false)) return;
        entered = EditorApplication.timeSinceStartup;
        EditorApplication.update += Tick;
    }
    static void Tick() {
        if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup - entered < 2) return;
        EditorApplication.update -= Tick;
        SessionState.SetBool(Key, false);
        try {
            var p = UnityEngine.Object.FindFirstObjectByType<ReachMeasurementPreview>();
            if (p == null) throw new Exception("Preview missing");
            p.ClearRecording();
            var publish = typeof(ReachPalmSource).GetMethod("Publish", BindingFlags.Instance | BindingFlags.NonPublic);
            double now = Time.realtimeSinceStartupAsDouble;
            var center = p.head.position + p.head.forward * 0.4f;
            var observe = typeof(ReachMeasurementPreview).GetMethod("OnObservation", BindingFlags.Instance | BindingFlags.NonPublic);
            publish.Invoke(p.source, new object[] { center - Vector3.up * 0.04f, center + Vector3.up * 0.04f, true });
            Action<double, Vector3, bool> submit = (time, c, valid) => observe.Invoke(p,
                new object[] { c - Vector3.up * 0.04f, c + Vector3.up * 0.04f, time, valid });
            submit(now, center, true);
            p.StartRecording();
            Check(p.Recording, "Recording did not start");
            submit(now + 0.04, center, true);
            submit(now + 0.08, center + Vector3.right * 0.01f, true);
            Check(p.SampleCount == 2, "Accepted samples wrong");
            submit(now + 0.12, center, false);
            Check(p.SampleCount == 2, "Invalid sample recorded");
            submit(now + 0.16, center + Vector3.right * 0.015f, true);
            var lines = p.GetComponentsInChildren<LineRenderer>().Where(l => l.name.StartsWith("Observed trajectory")).ToArray();
            Check(lines.Length == 2, "Tracking gap was bridged");
            submit(now + 0.20, center + Vector3.right, true);
            Check(p.SampleCount == 3, "Teleport outlier recorded");
            p.StopRecording();
            submit(now + 0.24, center, true);
            Check(p.SampleCount == 3, "Stopped recording accepted sample");
            bool selected = p.source.rightHand;
            p.SelectHand(!selected);
            Check(p.source.rightHand == selected, "Hand changed without clearing recording");
            p.ClearRecording();
            Check(p.SampleCount == 0 && !p.origin.IsCaptured, "Clear did not reset recording/reference");
            p.SelectHand(!selected);
            Check(p.source.rightHand != selected, "Hand selection failed after clear");
            VerifyFollower();
            Debug.Log("[ReachMeasurement] PLAY VERIFIED: start, samples, gap splitting, outlier rejection, stop, hand lock, clear.");
            EditorApplication.Exit(0);
        } catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void VerifyFollower() {
        var go = new GameObject("Follower midpoint check");
        go.transform.localScale = Vector3.one * 0.02f;
        var follower = go.AddComponent<HandPoseFollower>();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(HandPoseFollower);
        type.GetField("trackingPoint", flags).SetValue(follower, HandPoseFollower.TrackingPoint.PalmMidpoint);
        type.GetMethod("SetTracking", flags).Invoke(follower, new object[] { true });
        var wrist = new Vector3(1, 1.2f, 2);
        var knuckle = new Vector3(1.04f, 1.28f, 2.02f);
        type.GetMethod("ShowMarkers", flags).Invoke(follower, new object[] { wrist, knuckle });
        var midpoint = (Transform)type.GetField("palmMarker", flags).GetValue(follower);
        Check(Vector3.Distance(midpoint.position, (wrist + knuckle) * 0.5f) < 0.00001f, "Follower midpoint incorrect");
        Check(Mathf.Abs(midpoint.lossyScale.x - 0.022f) < 0.00001f, "Marker inherited small hand scale");
        type.GetMethod("OnHandsUpdated", flags).Invoke(follower, new object[] {
            null, UnityEngine.XR.Hands.XRHandSubsystem.UpdateSuccessFlags.None,
            UnityEngine.XR.Hands.XRHandSubsystem.UpdateType.Dynamic });
        Check(!follower.IsTracked && !midpoint.gameObject.activeInHierarchy, "Lost joints still usable/visible");
        type.GetMethod("SetTracking", flags).Invoke(follower, new object[] { true });
        follower.SelectHand(false);
        Check(!follower.IsTracked, "Hand change kept previous tracking");
        type.GetMethod("SetTracking", flags).Invoke(follower, new object[] { true });
        follower.enabled = false;
        Check(!follower.IsTracked && !midpoint.gameObject.activeInHierarchy, "Disabled follower kept markers/tracking");
        UnityEngine.Object.Destroy(go);
        Debug.Log("[HandFollower] VERIFIED: midpoint, marker scale, joint loss invalidation, hand switch, disable.");
    }
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
}
#endif
