#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SuperVision.CourseStart;

/// <summary>Opens the editable, XR-free forest scene and keeps it in player builds.</summary>
public static class ForestEnvironmentSceneSetup
{
    public static EditorBuildSettingsScene[] MainAndForestScenes => new[]
    {
        new EditorBuildSettingsScene(ReachMeasurementSetup.ScenePath, true),
        new EditorBuildSettingsScene(ForestEnvironmentScene.Path, true)
    };

    public static bool IsMeasurementWithForest(string[] paths) =>
        paths.Contains(ReachMeasurementSetup.ScenePath) &&
        paths.All(path => path == ReachMeasurementSetup.ScenePath || path == ForestEnvironmentScene.Path);

    [MenuItem("Tools/SuperVision/Environment/Open Editable Forest Climb Scene")]
    public static void OpenEditableScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(ForestEnvironmentScene.Path, OpenSceneMode.Single);
        UnpackAnchor(scene);
        EditorSceneManager.SaveScene(scene);
        EnsureInBuildSettings();
        Debug.Log("[Forest] Opened editable scene: " + ForestEnvironmentScene.Path);
    }

    public static void EnsureInBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.All(scene => scene.path != ForestEnvironmentScene.Path))
        {
            scenes.Add(new EditorBuildSettingsScene(ForestEnvironmentScene.Path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }
    }

    static void UnpackAnchor(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.GetComponent<ForestClimbEnvironment>() == null ||
                !PrefabUtility.IsPartOfPrefabInstance(root)) continue;
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            break;
        }
    }
}
#endif
