#if UNITY_EDITOR
using SuperVision.CourseStart;
using SuperVision.Climbing;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Keep forest scenery movable and omit physics from audited visual-only props.</summary>
public sealed class ForestEnvironmentBuildProcessor : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        // Process only the build/Play Mode scene copy, never save the designer's scene
        // or edit shared prefabs. Include inactive scenery and future forest children.
        foreach (var root in scene.GetRootGameObjects())
        foreach (var environment in root.GetComponentsInChildren<ForestClimbEnvironment>(true))
        {
            foreach (var child in environment.GetComponentsInChildren<Transform>(true))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(child.gameObject);
                if ((flags & StaticEditorFlags.BatchingStatic) != 0)
                    GameObjectUtility.SetStaticEditorFlags(child.gameObject, flags & ~StaticEditorFlags.BatchingStatic);
            }
            var visuals = environment.transform.Find("Lv_Forest Environment");
            if (visuals == null) continue;
            int removed = 0;
            foreach (Transform decoration in visuals)
            {
                if (!IsDecoration(decoration.name)) continue;
                foreach (var collider in decoration.GetComponentsInChildren<Collider>(true))
                {
                    // Preserve explicit interactions, including inactive ones. New scene
                    // roots are opt-in rather than automatically losing their physics.
                    if (collider.isTrigger || collider.GetComponentInParent<Rigidbody>(true) != null ||
                        collider.GetComponentInParent<ArticulationBody>(true) != null ||
                        collider.GetComponentInParent<ClimbingHold>(true) != null ||
                        collider.GetComponentInParent<XRBaseInteractable>(true) != null) continue;
                    Object.DestroyImmediate(collider);
                    removed++;
                }
            }
            if (removed > 0) Debug.Log($"[ForestPhysics] Removed {removed} decorative colliders from the scene copy.");
        }
    }

    static bool IsDecoration(string name) => name == "Terrain_Blockout" || name == "River" ||
        name == "DYNO_WoodDeck_Center" || name == "DYNO_Grass_Instanced" || name == "DYNO_Trees_Instanced" ||
        name == "tree_01_fuller" || name == "tree_02" || name == "Left distant boulder" ||
        name == "Right distant boulder" || name == "Left rear boulder" ||
        name == "Left cliff outcrop" || name == "Right cliff outcrop";
}
#endif
