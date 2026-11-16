#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class ForestPlacementChecks
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    // Run in an isolated editor project: this opens the authored scene without saving it.
    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene(ForestEnvironmentScene.Path, OpenSceneMode.Single);
        var environment = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<ForestClimbEnvironment>(true)).Single();
        environment.SetReveal(1);
        var visuals = environment.transform.Find("Lv_Forest Environment");
        var rocks = visuals.GetComponentsInChildren<Renderer>(true)
            .Where(r => r.name.EndsWith("boulder") || r.name.EndsWith("outcrop")).ToArray();
        Check(rocks.Length == 5, "All five authored scenery rocks are present");
        environment.BindSkyCourse(null);
        Check(rocks.All(r => r.gameObject.activeInHierarchy && r.enabled), "Sky course binding must preserve authored rocks");
        environment.SetReveal(0);
        environment.SetReveal(1);
        Check(rocks.All(r => r.gameObject.activeInHierarchy && r.enabled), "Rocks return after reveal/exit");
        var terrain = visuals.GetComponentInChildren<Terrain>(true);
        var grass = visuals.GetComponentInChildren<DYNOCameraGrassInstances>(true);
        var children = visuals.GetComponentsInChildren<Transform>(true).Where(t => t != visuals).ToArray();
        var localPositions = children.Select(t => t.localPosition).ToArray();
        var localRotations = children.Select(t => t.localRotation).ToArray();
        var localScales = children.Select(t => t.localScale).ToArray();
        var flags = children.Select(t => GameObjectUtility.GetStaticEditorFlags(t.gameObject)).ToArray();
        var unrelated = new GameObject("Unrelated static scenery");
        GameObjectUtility.SetStaticEditorFlags(unrelated, StaticEditorFlags.BatchingStatic);
        var cliff = new GameObject("Controlled floor reference").AddComponent<ClimbBackdropView>();
        typeof(ClimbBackdropView).GetProperty("IsBuilt").SetValue(cliff, true);
        var camera = new GameObject("Placement check camera").AddComponent<Camera>();
        camera.enabled = false;
        try
        {
            new ForestEnvironmentBuildProcessor().OnProcessScene(scene, null);
            new ForestEnvironmentBuildProcessor().OnProcessScene(scene, null);
            for (int i = 0; i < children.Length; i++)
                Check(GameObjectUtility.GetStaticEditorFlags(children[i].gameObject) ==
                    (flags[i] & ~StaticEditorFlags.BatchingStatic), "Only batching flag may change: " + children[i].name);
            Check(GameObjectUtility.AreStaticEditorFlagsSet(unrelated, StaticEditorFlags.BatchingStatic),
                "Unrelated scene objects keep static batching");

            Check(SystemInfo.supportsInstancing, "This check needs an instancing-capable graphics device");
            foreach (float yaw in new[] { 0f, 67f, 180f })
            {
                environment.PlaceAt(new Vector3(2, .4f, -3));
                Check(environment.transform.rotation == Quaternion.identity, "Native Terrain and scenery remain world aligned");
                foreach (float floorY in new[] { -.8f, .25f, 1.1f, 1.1f })
                {
                    var before = children.Select(t => t.position).ToArray();
                    var previousRoot = visuals.position;
                    var reference = environment.transform.TransformPoint(new Vector3(0, 0, .6f));
                    reference.y = floorY;
                    cliff.transform.SetPositionAndRotation(reference, Quaternion.Euler(0, yaw, 0));
                    var align = (IEnumerator)typeof(ForestClimbEnvironment)
                        .GetMethod("AlignToCliffWhenBuilt", PrivateInstance).Invoke(environment, new object[] { cliff });
                    Check(!align.MoveNext(), "Built cliff aligns immediately");
                    var delta = visuals.position - previousRoot;
                    Check(Mathf.Abs(delta.x) < .0001f && Mathf.Abs(delta.z) < .0001f, "Floor correction is vertical only");
                    Check(Mathf.Abs(terrain.SampleHeight(reference) + terrain.transform.position.y - floorY) < .001f,
                        "Terrain reaches the requested floor height");
                    for (int i = 0; i < children.Length; i++)
                    {
                        Check(Vector3.Distance(children[i].position, before[i] + delta) < .001f,
                            "Scenery follows terrain: " + children[i].name);
                        Check(children[i].localPosition == localPositions[i] &&
                            children[i].localRotation == localRotations[i] && children[i].localScale == localScales[i],
                            "Authored local placement preserved: " + children[i].name);
                    }

                    // Exercise the actual rendering cache, not just the grass GameObject's Transform.
                    camera.transform.position = reference + Vector3.up * 1.6f;
                    typeof(DYNOCameraGrassInstances).GetMethod("Draw", PrivateInstance)
                        .Invoke(grass, new object[] { default(ScriptableRenderContext), camera });
                    var matrices = (Matrix4x4[][])typeof(DYNOCameraGrassInstances)
                        .GetField("worldMatrices", PrivateInstance).GetValue(grass);
                    var bounds = (Bounds[])typeof(DYNOCameraGrassInstances)
                        .GetField("worldBounds", PrivateInstance).GetValue(grass);
                    var planes = GeometryUtility.CalculateFrustumPlanes(camera);
                    for (int i = 0; i < grass.clusters.Length; i++)
                    {
                        var cluster = grass.clusters[i];
                        // Offscreen matrix calculations are deferred; culling bounds
                        // must still track the floor for every cluster.
                        bool visible = GeometryUtility.TestPlanesAABB(planes, bounds[i]);
                        for (int j = 0; visible && j < cluster.matrices.Length; j++)
                        {
                            var expected = visuals.localToWorldMatrix * cluster.matrices[j] * Matrix4x4.Scale(Vector3.one * grass.grassScale);
                            for (int element = 0; element < 16; element++)
                                Check(Mathf.Abs(matrices[i][j][element] - expected[element]) < .001f,
                                    "Instanced grass follows floor translation and heading");
                        }
                        Check(Vector3.Distance(bounds[i].center, visuals.TransformPoint(cluster.bounds.center)) < .001f,
                            "Grass culling bounds follow the same placement");
                    }
                }
            }
            VerifyDeckHeading(environment, visuals, camera);
            VerifyClimbFrame(environment, visuals, camera);
            Debug.Log($"FOREST_PLACEMENT_CHECKS_PASSED children={children.Length} " +
                $"batchingFlagsRemoved={flags.Count(f => (f & StaticEditorFlags.BatchingStatic) != 0)} " +
                "floor/heights/yaw/repeated-alignment/authored-placement/grass-matrices/grass-bounds/static-batching-scope/head-independent-ascent");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camera.gameObject);
            UnityEngine.Object.DestroyImmediate(cliff.gameObject);
            UnityEngine.Object.DestroyImmediate(unrelated);
        }
    }

    static void VerifyDeckHeading(ForestClimbEnvironment environment, Transform visuals, Camera camera)
    {
        var deck = visuals.Find("DYNO_WoodDeck_Center");
        Check(deck != null, "Authored deck exists");
        var originalPosition = deck.localPosition;
        var originalRotation = deck.localRotation;
        var anchor = new GameObject("Deck heading check").transform;
        try
        {
            var yaw = Quaternion.Euler(0, 70, 0);
            anchor.SetPositionAndRotation(environment.transform.position, yaw);
            environment.FollowCourse(anchor);
            Check(Vector3.Distance(deck.localPosition, yaw * originalPosition) < .001f,
                "Deck offset follows the entry heading");
            Check(Quaternion.Angle(deck.localRotation, yaw * originalRotation) < .001f,
                "Deck faces the entry heading");
            Check(Quaternion.Angle(environment.transform.rotation, Quaternion.identity) < .001f,
                "Terrain remains world aligned");
            camera.transform.rotation = Quaternion.Euler(0, -90, 0);
            environment.SendMessage("LateUpdate");
            Check(Quaternion.Angle(deck.localRotation, yaw * originalRotation) < .001f,
                "Looking around does not spin the deck");
            anchor.rotation = Quaternion.identity;
            environment.FollowCourse(anchor);
            Check(Quaternion.Angle(deck.localRotation, originalRotation) < .001f,
                "Repeated alignment does not accumulate yaw");
        }
        finally { environment.FollowCourse(null); UnityEngine.Object.DestroyImmediate(anchor.gameObject); }
    }

    static void VerifyClimbFrame(ForestClimbEnvironment environment, Transform visuals, Camera camera)
    {
        var anchor = new GameObject("Controlled locomotion frame").transform;
        anchor.SetPositionAndRotation(environment.transform.position, environment.transform.rotation);
        var update = (Action)Delegate.CreateDelegate(typeof(Action), environment,
            typeof(ForestClimbEnvironment).GetMethod("LateUpdate", PrivateInstance));
        var children = visuals.GetComponentsInChildren<Transform>(true);
        var original = children.Select(t => t.position).ToArray();
        var cameraTag = camera.tag;
        try
        {
            camera.tag = "MainCamera";
            environment.FollowCourse(anchor);
            anchor.rotation = Quaternion.Euler(0, 67, 0);
            camera.transform.position += new Vector3(1, 2, 3);
            camera.transform.rotation = Quaternion.Euler(55, 120, 0);
            update();
            for (int i = 0; i < children.Length; i++)
                Check(Vector3.Distance(children[i].position, original[i]) < .001f, "Head motion cannot carry scenery");
            var descent = new Vector3(.2f, -8, -.5f); // Includes summit locomotion.
            anchor.position += descent;
            update();
            for (int i = 0; i < children.Length; i++)
                Check(Vector3.Distance(children[i].position, original[i] + descent) < .001f,
                    "Scenery recedes with the climbing world: " + children[i].name);
        }
        finally
        {
            environment.FollowCourse(null); camera.tag = cameraTag;
            UnityEngine.Object.DestroyImmediate(anchor.gameObject);
        }
    }

    static void Check(bool pass, string message) { if (!pass) throw new Exception(message); }
}
#endif
