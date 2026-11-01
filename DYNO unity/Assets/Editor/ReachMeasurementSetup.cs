#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class ReachMeasurementSetup
{
    public const string ScenePath = "Assets/Scenes/ReachMeasurement_Preview.unity";
    [MenuItem("Tools/SuperVision/Measurement/Open Step 1 Preview")]
    public static void OpenPreview() {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (System.IO.File.Exists(ScenePath)) {
            var existing = EditorSceneManager.OpenScene(ScenePath);
            ConfigurePresentation(existing);
            EditorSceneManager.SaveScene(existing);
            return;
        }
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Level_Fade.unity", OpenSceneMode.Single);
        // Reuse the known XR rig and render settings, but never modify the source scene.
        foreach (var root in scene.GetRootGameObjects()) {
            if (root.name != "XR Origin (VR)" && root.name != "AR Session" && root.name != "XR Interaction Manager"
                && root.name != "Directional Light" && root.name != "Global Volume") UnityEngine.Object.DestroyImmediate(root);
        }
        foreach (var follower in UnityEngine.Object.FindObjectsByType<HandPoseFollower>(FindObjectsSortMode.None))
            UnityEngine.Object.DestroyImmediate(follower.gameObject);
        foreach (var probe in UnityEngine.Object.FindObjectsByType<SwiftUIWindowProbe>(FindObjectsSortMode.None))
            UnityEngine.Object.DestroyImmediate(probe);
        // Measurement rig belongs only to this scene, with no duplicate persistent XR roots.
        foreach (var persist in UnityEngine.Object.FindObjectsByType<PersistentXRRoot>(FindObjectsSortMode.None))
            UnityEngine.Object.DestroyImmediate(persist);
        var head = Camera.main;
        if (head == null || head.transform.parent == null) throw new InvalidOperationException("Source XR camera/Camera Offset missing");
        var go = new GameObject("Reach Measurement Step 1");
        var source = go.AddComponent<ReachPalmSource>();
        source.trackingSpace = head.transform.parent;
        var origin = new GameObject("Measurement Origin (fixed after Start)").AddComponent<MeasurementOrigin>();
        var preview = go.AddComponent<ReachMeasurementPreview>();
        preview.source = source; preview.origin = origin; preview.head = head.transform;
        const string materialPath = "Assets/MeasurementPreviewUnlit.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null) {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) throw new InvalidOperationException("URP Unlit shader not found");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, materialPath);
        }
        // Serialized reference keeps the shader included in device builds.
        preview.markerMaterial = material;
        ConfigurePresentation(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        Selection.activeGameObject = go;
        Debug.Log("[ReachMeasurement] Preview ready. Press Play, select controller, Space=start/stop, N=complete movement, WASDQE=hand, T=loss, Backspace=clear, Tab=hand.");
    }
    // Measurement-only authoring settings. Keep XR/AR roots, input and tracking untouched.
    static void ConfigurePresentation(Scene scene) {
        RenderSettings.skybox = null;
        RenderSettings.fog = false;
        foreach (var root in scene.GetRootGameObjects()) {
            foreach (var volume in root.GetComponentsInChildren<Volume>(true)) volume.enabled = false;
            foreach (var camera in root.GetComponentsInChildren<Camera>(true)) {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                var additional = camera.GetComponent<UniversalAdditionalCameraData>();
                if (additional != null) additional.renderPostProcessing = false;
            }
        }
    }
    // Run with -batchmode -executeMethod ReachMeasurementSetup.VerifyBatch -quit.
    public static void VerifyBatch() {
        OpenPreview();
        var preview = UnityEngine.Object.FindFirstObjectByType<ReachMeasurementPreview>();
        if (preview == null || preview.source.trackingSpace == null || preview.head == null) throw new Exception("Scene wiring failed");
        var head = preview.head;
        head.SetPositionAndRotation(new Vector3(2, 1.3f, -4), Quaternion.Euler(15, 53, 0));
        if (!preview.origin.Capture(head)) throw new Exception("Capture failed");
        var world = head.position + Vector3.up * 0.2f + Vector3.right * 0.3f;
        if (Vector3.Distance(preview.origin.ToWorld(preview.origin.ToMeasurement(world)), world) > 0.00001f) throw new Exception("Coordinate round trip failed");
        var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        if (preview.origin.ToMeasurement(head.position + forward * 0.4f).z > -0.399f) throw new Exception("Forward Z sign failed");
        var originPosition = preview.origin.transform.position;
        head.position += Vector3.one;
        if (preview.origin.transform.position != originPosition) throw new Exception("Origin moved with head");
        Debug.Log("[ReachMeasurement] VERIFIED: scene wiring, coordinate roundtrip, forward sign, frozen origin.");
        // Discard test-only camera and origin changes from the scene.
        EditorSceneManager.OpenScene(ScenePath);
    }
}

[CustomEditor(typeof(ReachMeasurementPreview))]
public sealed class ReachMeasurementPreviewInspector : Editor
{
    ReachMeasurementPreview.Report summarySnapshot;
    void DrawRange(ReachObservedRange.Range range, string title) {
        EditorGUILayout.LabelField(title, range.status + " / " + range.usableCount + " points");
        EditorGUILayout.HelpBox(range.note, MessageType.None);
        if (!range.hasBounds) return;
        foreach (var axis in range.axes) EditorGUILayout.LabelField(axis.name.ToUpperInvariant() + " (m)",
            "min " + axis.minimum.ToString("F3") + " / max " + axis.maximum.ToString("F3") + " / width " + axis.width.ToString("F3"));
    }
    public override void OnInspectorGUI() {
        using (new EditorGUI.DisabledScope(Application.isPlaying)) DrawDefaultInspector();
        var preview = (ReachMeasurementPreview)target;
        EditorGUILayout.HelpBox("Observed round-trip completion with manual fallback. Editor input is simulated. Observed-point bounds available on request. No obstacle/clinical ROM/candidate calculation.", MessageType.Info);
        if (!Application.isPlaying) return;
        EditorGUILayout.LabelField("Status", preview.Status);
        EditorGUILayout.LabelField("Tracking", preview.source.Status);
        EditorGUILayout.LabelField("Samples", preview.SampleCount.ToString());
        if (preview.useThreeMovementFlow) {
            EditorGUILayout.LabelField("Phase", preview.Flow.State.ToString());
            EditorGUILayout.LabelField("Movement", (preview.Flow.MovementIndex + 1) + "/3 " + preview.MovementTitle);
            EditorGUILayout.HelpBox(preview.MovementGuidance, MessageType.None);
            if (preview.Flow.State == ReachMovementFlow.Phase.Recognizing || preview.Flow.State == ReachMovementFlow.Phase.Preparing)
                EditorGUILayout.LabelField("Seconds remaining", Math.Ceiling(preview.Flow.Remaining).ToString());
            if (preview.Flow.State == ReachMovementFlow.Phase.Measuring) {
                if (GUILayout.Button(preview.IsPaused ? "같은 동작 재개 (P)" : "잠시 쉬기 (P)")) {
                    if (preview.IsPaused) preview.ResumeMeasurement(); else preview.PauseMeasurement();
                }
                EditorGUILayout.LabelField("Recording", preview.IsPaused ? "휴식 중 / 기록 제외" : "측정 중");
                EditorGUILayout.LabelField("Observed gaps", preview.CurrentGapCount + " / " + preview.CurrentMissingSeconds.ToString("F2") + "s");
                EditorGUILayout.LabelField("User rest", preview.CurrentRestSeconds.ToString("F2") + "s");
                using (new EditorGUI.DisabledScope(preview.IsPaused))
                    if (GUILayout.Button("이 동작 마치기 / 다음 (N)")) preview.CompleteCurrentMovement();
            }
        }
        EditorGUILayout.LabelField("Mode", preview.source.IsSimulated ? "SIMULATED" : "DEVICE");
        if (GUILayout.Button("Left hand")) preview.SelectHand(false);
        if (GUILayout.Button("Right hand")) preview.SelectHand(true);
        if (GUILayout.Button("Start / freeze head reference")) preview.StartRecording();
        if (GUILayout.Button("Stop")) preview.StopRecording();
        if (GUILayout.Button("Clear / recalibrate")) preview.ClearRecording();
        if (GUILayout.Button("관찰된 손의 도달 범위 요약 갱신")) summarySnapshot = preview.BuildMeasurementData();
        if (!preview.origin.IsCaptured && summarySnapshot != null && summarySnapshot.samples.Count > 0) summarySnapshot = null;
        if (summarySnapshot != null) {
            EditorGUILayout.LabelField("관찰된 손의 도달 범위", summarySnapshot.isFinalized ? "종료 기록 스냅샷" : "진행 중 부분 기록");
            EditorGUILayout.HelpBox("수동 갱신 스냅샷: " + summarySnapshot.samples.Count + "점 (현재 " + preview.SampleCount +
                "점). 실제 관찰점의 축별 범위이며 내부 전체 도달 공간/임상 ROM이 아닙니다. 주변 공간 검사: 미실시.", MessageType.Info);
            DrawRange(summarySnapshot.rangeSummary.overall, "전체");
            foreach (var range in summarySnapshot.rangeSummary.perMovement) DrawRange(range, range.movementId);
        }
        Repaint();
    }
}
#endif
