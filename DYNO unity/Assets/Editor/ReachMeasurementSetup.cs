#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class ReachMeasurementSetup
{
    public const string ScenePath = "Assets/Scenes/ReachMeasurement_Preview.unity";
    [MenuItem("Tools/SuperVision/Measurement/Open Preview")]
    public static void OpenPreview() {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!System.IO.File.Exists(ScenePath))
            throw new InvalidOperationException("ReachMeasurement_Preview.unity is required and is missing from Assets/Scenes.");
        var scene = EditorSceneManager.OpenScene(ScenePath);
        ConfigurePresentation(scene);
        EditorSceneManager.SaveScene(scene);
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
    public static void VerifyBatch() {
        OpenPreview();
        var bridge = UnityEngine.Object.FindFirstObjectByType<ReachUnityPlatformBridge>();
        if (bridge == null || Camera.main == null)
            throw new InvalidOperationException("Measurement bridge or head camera is missing.");
        Debug.Log("[ReachMeasurement] VERIFIED: measurement bridge and head camera.");
    }
}
#endif
