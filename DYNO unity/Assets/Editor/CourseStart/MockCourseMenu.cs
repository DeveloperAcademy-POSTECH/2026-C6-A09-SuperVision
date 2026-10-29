using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;

public static class MockCourseMenu
{
    [MenuItem("Tools/SuperVision/Open Mock Course Start")]
    public static void Open()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Preview Camera").AddComponent<Camera>();
        camera.transform.position = new Vector3(0,1,-1); camera.transform.rotation=Quaternion.identity;
        var light = new GameObject("Light").AddComponent<Light>(); light.type=LightType.Directional;light.transform.rotation=Quaternion.Euler(40,-30,0);
        var game = new GameObject("Mock Course Start"); game.AddComponent<MockCourseStart>(); Selection.activeGameObject=game;
    }
}
