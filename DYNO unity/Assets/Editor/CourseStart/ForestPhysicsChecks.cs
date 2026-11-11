#if UNITY_EDITOR
using System;
using System.Linq;
using SuperVision.Climbing;
using SuperVision.CourseStart;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public static class ForestPhysicsChecks
{
    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene(ForestEnvironmentScene.Path, OpenSceneMode.Single);
        var environment = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ForestClimbEnvironment>(true)).Single();
        var visuals = environment.transform.Find("Lv_Forest Environment");
        var original = visuals.GetComponentsInChildren<Collider>(true);
        Check(original.Length > 0, "Fixture has authored background collisions");
        var terrain = visuals.GetComponentInChildren<Terrain>(true);
        var point = terrain.transform.position + new Vector3(60, 0, 60);
        float height = terrain.SampleHeight(point);
        var renders = visuals.GetComponentsInChildren<MeshFilter>(true);
        var meshes = renders.Select(r => r.sharedMesh).ToArray();
        var positions = renders.Select(r => r.transform.position).ToArray();
        // Fixtures under an allowed decoration root ensure explicit interactions survive.
        var root = new GameObject("Physics preservation fixtures"); root.SetActive(false);
        root.transform.SetParent(visuals.Find("Left rear boulder"), false);
        var hold = Child(root, "Hold").AddComponent<ClimbingHold>();
        var holdCollider = hold.gameObject.AddComponent<BoxCollider>(); hold.ConfigureCustomGrabCollider(holdCollider);
        var interactable = Child(root, "XR interaction").AddComponent<XRSimpleInteractable>();
        var xrCollider = interactable.gameObject.AddComponent<BoxCollider>();
        var trigger = Child(root, "Trigger").AddComponent<BoxCollider>(); trigger.isTrigger = true;
        var body = Child(root, "Dynamic prop").AddComponent<Rigidbody>();
        var bodyCollider = body.gameObject.AddComponent<SphereCollider>();
        var unrelated = new GameObject("Unrelated scene physics").AddComponent<BoxCollider>();
        var unknown = Child(visuals.gameObject, "New unreviewed scenery").AddComponent<BoxCollider>();
        try
        {
            var processor = new ForestEnvironmentBuildProcessor();
            processor.OnProcessScene(scene, null); processor.OnProcessScene(scene, null);
            Check(original.All(c => c == null), "All audited authored scenery colliders removed");
            Check(holdCollider, "Hold grab collider preserved");
            Check(xrCollider, "XR interaction collider preserved");
            Check(trigger, "Trigger preserved");
            Check(bodyCollider, "Inactive rigidbody collision preserved");
            Check(unrelated && unknown, "Unreviewed scenery and unrelated physics preserved");
            Check(Mathf.Abs(terrain.SampleHeight(point) - height) < .00001f, "Floor sampling needs TerrainData, not TerrainCollider");
            for (int i = 0; i < renders.Length; i++)
                Check(renders[i].sharedMesh == meshes[i] && renders[i].transform.position == positions[i], "Rendering unchanged");
            Debug.Log($"FOREST_PHYSICS_CHECKS_PASSED removed={original.Length} interaction-preservation/floor-sampling/rendering/idempotence");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(unrelated.gameObject);
            UnityEngine.Object.DestroyImmediate(unknown.gameObject);
        }
    }
    static GameObject Child(GameObject parent, string name)
    {
        var child = new GameObject(name); child.transform.SetParent(parent.transform, false); return child;
    }
    static void Check(bool pass, string message) { if (!pass) throw new Exception(message); }
}
#endif
