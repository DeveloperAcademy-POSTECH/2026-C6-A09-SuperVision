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
            p.useThreeMovementFlow = false;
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
            VerifyFlow(p, publish, observe, center);
            VerifyFollower();
            Debug.Log("[ReachMeasurement] PLAY VERIFIED: start, samples, gap splitting, outlier rejection, stop, hand lock, clear.");
            EditorApplication.Exit(0);
        } catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void VerifyFlow(ReachMeasurementPreview p, MethodInfo publish, MethodInfo observe, Vector3 center) {
        p.ClearRecording(); p.useThreeMovementFlow = true;
        publish.Invoke(p.source, new object[] { center, center, true });
        p.StartRecording();
        Check(p.Flow.State == ReachMovementFlow.Phase.Recognizing && !p.Recording, "Flow did not enter recognition");
        var tick = typeof(ReachMeasurementPreview).GetMethod("TickFlow", BindingFlags.Instance | BindingFlags.NonPublic);
        double time = Time.realtimeSinceStartupAsDouble;
        Action<bool> step = valid => { time += 0.05; tick.Invoke(p, new object[] { time, valid }); };
        Action<bool> sample = valid => observe.Invoke(p, new object[] { center, center, time + 0.001, valid });
        for (int i = 0; i < 25; i++) { step(true); sample(true); }
        Check(p.SampleCount == 0 && p.Flow.State == ReachMovementFlow.Phase.Recognizing, "Recognition recorded samples");
        step(false);
        for (int i = 0; i < 25; i++) step(true);
        Check(p.Flow.State == ReachMovementFlow.Phase.Recognizing, "Recognition did not reset on loss");
        for (int i = 0; i < 16; i++) step(true);
        Check(p.Flow.State == ReachMovementFlow.Phase.Preparing, "Recognition gate failed");
        p.CompleteCurrentMovement();
        Check(p.Flow.MovementIndex == 0 && p.Flow.State == ReachMovementFlow.Phase.Preparing, "Preparation allowed manual completion");
        for (int i = 0; i < 20; i++) { step(true); sample(true); }
        step(false);
        for (int i = 0; i < 20; i++) step(true);
        Check(p.Flow.State == ReachMovementFlow.Phase.Preparing && p.SampleCount == 0, "Preparation recorded or skipped loss reset");
        for (int i = 0; i < 40; i++) step(true);
        Check(p.Recording && p.Flow.MovementIndex == 0, "First movement did not start");
        sample(true);
        Check(p.SampleCount == 1, "Measuring sample missing");
        int before = p.SampleCount;
        for (int i = 0; i < 80; i++) { step(false); sample(false); }
        Check(p.Flow.State == ReachMovementFlow.Phase.Measuring && p.Flow.MovementIndex == 0 && p.SampleCount == before,
            "Loss advanced/rewound task or recorded invalid samples");
        bool hand = p.source.rightHand;
        p.SelectHand(!hand);
        Check(p.source.rightHand == hand, "Active task changed hand");
        step(true); sample(true);
        p.CompleteCurrentMovement();
        Check(!p.Recording && p.Flow.State == ReachMovementFlow.Phase.Preparing && p.Flow.MovementIndex == 1, "Manual next failed");
        for (int route = 1; route <= 2; route++) {
            before = p.SampleCount; sample(true);
            Check(p.SampleCount == before, "Transition recorded previous task");
            for (int i = 0; i < 60; i++) step(true);
            Check(p.Recording && p.Flow.MovementIndex == route, "Next preparation gate failed");
            sample(true); p.CompleteCurrentMovement();
        }
        Check(p.Flow.State == ReachMovementFlow.Phase.Completed && !p.Recording, "Final task did not complete session");
        var createReport = typeof(ReachMeasurementPreview).GetMethod("CreateReport", BindingFlags.Instance | BindingFlags.NonPublic);
        var report = (ReachMeasurementPreview.Report)createReport.Invoke(p, null);
        Check(report.schemaVersion == 2 && report.completed && report.movements.Count == 3, "Flow report missing summary");
        Check(report.samples.Select(s => s.movementId).Distinct().SequenceEqual(ReachMovementFlow.Ids), "Sample route IDs/order wrong");
        Check(report.movements.All(m => m.manuallyCompleted && m.sampleCount > 0), "Manual completion/counts missing");
        Check(report.samples.First(s => s.movementIndex == 1).segment != report.samples.First(s => s.movementIndex == 0).segment, "Task boundary bridged a line");
        string json = JsonUtility.ToJson(report);
        var decoded = JsonUtility.FromJson<ReachMeasurementPreview.Report>(json);
        Check(decoded.samples.Count == report.samples.Count && decoded.movements[2].movementId == "sagittalArc", "JSON roundtrip failed");
        before = p.SampleCount; sample(true);
        Check(p.SampleCount == before, "Completed session recorded sample");
        p.ClearRecording(); publish.Invoke(p.source, new object[] { center, center, true }); p.StartRecording();
        p.StopRecording();
        Check(p.Flow.State == ReachMovementFlow.Phase.Interrupted && !p.Recording, "Early stop not marked interrupted");
        p.StartRecording(); Check(p.Flow.State == ReachMovementFlow.Phase.Interrupted, "Interrupted session restarted without clear");
        p.ClearRecording();
        Check(p.CanSelectHand && p.Flow.State == ReachMovementFlow.Phase.Ready, "Clear did not unlock setup");
        Debug.Log("[ReachFlow] VERIFIED: recognition/preparation excluded, gates reset, loss retains task, manual order, task segments, JSON, interruption, reset.");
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
