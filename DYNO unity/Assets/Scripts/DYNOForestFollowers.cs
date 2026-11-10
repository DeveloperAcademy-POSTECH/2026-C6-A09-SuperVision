#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using UnityEngine;
using UnityEngine.SceneManagement;

// Keeps the added props aligned with the unmodified forest placement logic.
public sealed class DYNOForestFollowers : MonoBehaviour
{
    Transform visualRoot, deck;
    Renderer[] deckRenderers;
    DYNOCameraGrassInstances grass;
    Matrix4x4[][] originals;
    Bounds[] originalBounds;
    Matrix4x4 previous;
    bool hasPrevious;
    ClimbBackdropView cliff;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ForestClimbEnvironment forest = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            forest = root.GetComponentInChildren<ForestClimbEnvironment>(true);
            if (forest) break;
        }
        if (!forest || forest.GetComponent<DYNOForestFollowers>()) return;
        var visual = forest.transform.Find("Lv_Forest Environment");
        if (!visual) return;
        var follower = forest.gameObject.AddComponent<DYNOForestFollowers>();
        follower.visualRoot = visual;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "River" || root.name == "DYNO_Grass_Instanced" || root.name == "DYNO_WoodDeck_Center")
            {
                root.transform.SetParent(visual, true);
                if (root.name == "DYNO_WoodDeck_Center")
                {
                    follower.deck = root.transform;
                    follower.deckRenderers = root.GetComponentsInChildren<Renderer>(true);
                }
                if (root.name == "DYNO_Grass_Instanced") follower.CaptureGrass(root.GetComponent<DYNOCameraGrassInstances>());
            }
        }

        // Individually placed trees need the same runtime movement as the forest floor.
        // Reparent only matching tree objects, preserving their authored world transforms.
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.transform == visual || root.transform.IsChildOf(visual)) continue;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.transform.IsChildOf(visual)) continue;
                bool isTree = false;
                foreach (var material in renderer.sharedMaterials)
                    if (material && (material.name == "leaves_01" || material.name == "leaves_02")) { isTree = true; break; }
                if (!isTree) continue;
                var tree = renderer.transform;
                // Some imported models put their renderer inside the tree's root object.
                if (tree.parent && tree.parent.name.StartsWith("tree_", StringComparison.OrdinalIgnoreCase)) tree = tree.parent;
                tree.SetParent(visual, true);
            }
        }
    }

    void CaptureGrass(DYNOCameraGrassInstances source)
    {
        grass = source;
        if (!grass || grass.clusters == null) return;
        originals = new Matrix4x4[grass.clusters.Length][];
        originalBounds = new Bounds[grass.clusters.Length];
        for (int i = 0; i < grass.clusters.Length; i++)
        {
            var c = grass.clusters[i];
            if (c == null || c.matrices == null) continue;
            originals[i] = (Matrix4x4[])c.matrices.Clone();
            originalBounds[i] = c.bounds;
        }
    }

    void LateUpdate()
    {
        if (!visualRoot) return;
        if (grass && originals != null && grass.clusters != null && grass.clusters.Length == originals.Length)
        {
            var world = visualRoot.localToWorldMatrix;
            if (!hasPrevious || previous != world)
            {
                for (int i = 0; i < originals.Length; i++)
                {
                    var c = grass.clusters[i];
                    if (c == null || originals[i] == null || c.matrices == null || c.matrices.Length != originals[i].Length) continue;
                    for (int j = 0; j < originals[i].Length; j++) c.matrices[j] = world * originals[i][j];
                    Vector3 e = originalBounds[i].extents;
                    Vector3 x = world.MultiplyVector(new Vector3(e.x, 0, 0));
                    Vector3 y = world.MultiplyVector(new Vector3(0, e.y, 0));
                    Vector3 z = world.MultiplyVector(new Vector3(0, 0, e.z));
                    Vector3 extents = new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x), Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y), Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z));
                    c.bounds = new Bounds(world.MultiplyPoint3x4(originalBounds[i].center), extents * 2f);
                }
                previous = world;
                hasPrevious = true;
            }
        }
        if (!deck || !deck.gameObject.activeInHierarchy) return;
        if (!cliff) cliff = FindFirstObjectByType<ClimbBackdropView>();
        if (!cliff || !cliff.IsBuilt) return;
        float top = float.NegativeInfinity;
        foreach (var r in deckRenderers) if (r && r.enabled) top = Mathf.Max(top, r.bounds.max.y);
        if (float.IsNegativeInfinity(top)) return;
        float floorY = cliff.transform.TransformPoint(cliff.FloorReference).y;
        float delta = floorY - top;
        if (Mathf.Abs(delta) > 0.0001f) deck.position += Vector3.up * delta;
    }
}
#endif
