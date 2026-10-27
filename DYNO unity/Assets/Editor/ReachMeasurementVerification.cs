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
            Debug.Log("[ReachMeasurement] PLAY VERIFIED: start, samples, gap splitting, outlier rejection, stop, hand lock, clear.");
            EditorApplication.Exit(0);
        } catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
}
#endif
