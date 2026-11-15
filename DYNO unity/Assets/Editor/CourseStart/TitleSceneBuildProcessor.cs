#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using SuperVision.CourseStart;

// Add the title's game dependencies to the build copy, without modifying the measurement scene.
public sealed class TitleSceneBuildProcessor : IProcessSceneWithReport
{
    public int callbackOrder => 100;
    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || report.summary.platform != BuildTarget.VisionOS ||
            scene.path != ReachMeasurementSetup.ScenePath) return;
        Configure(scene);
    }

    public static void Configure(Scene scene)
    {
        foreach (var existingRoot in scene.GetRootGameObjects())
            if (existingRoot.GetComponentInChildren<DevelopmentCourseController>(true) != null) return;
        var root = new GameObject("Development launcher course");
        var view = root.AddComponent<PlaceholderCourseView>();
        view.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        if (view.material == null) throw new InvalidOperationException("Preview material missing");
        view.holdPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        if (view.holdPrefab == null) throw new InvalidOperationException("Team hold prefab missing");
        view.timePickupPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Pickups/TimePickup.prefab");
        view.scorePickupPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Pickups/ScorePickup.prefab");
        view.environmentSceneName = ForestEnvironmentScene.Name;
        view.cliffStyle.summitRock = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ThirdParty/KenneyNature/rock_largeA.fbx");
        GloveEditorAssets.Configure(view);
        var controller = root.AddComponent<DevelopmentCourseController>();
        controller.syntheticInput = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Scenes/LauncherSyntheticWorkspace.json");
        controller.courseView = view;
        if (controller.syntheticInput == null || view.cliffStyle.summitRock == null)
            throw new InvalidOperationException("Title game assets missing; cannot export a working game entry");
        SceneManager.MoveGameObjectToScene(root, scene);
    }
}
#endif
