#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using SuperVision.CourseStart;
using UnityEngine;
using UnityEngine.SceneManagement;

// Retains the deck's authored placement relative to the moving forest floor.
[DefaultExecutionOrder(32000)]
public sealed class DYNODeckPlacementFix : MonoBehaviour
{
    Transform visualRoot, deck;
    Vector3 authoredPosition;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }
    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ForestClimbEnvironment forest = null;
        Transform foundDeck = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (!forest) forest = root.GetComponentInChildren<ForestClimbEnvironment>(true);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "DYNO_WoodDeck_Center") { foundDeck = t; break; }
        }
        if (!forest || !foundDeck) return;
        var visual = forest.transform.Find("Lv_Forest Environment");
        if (!visual) return;
        var fix = forest.gameObject.AddComponent<DYNODeckPlacementFix>();
        fix.visualRoot = visual;
        fix.deck = foundDeck;
        fix.authoredPosition = visual.InverseTransformPoint(foundDeck.position);
    }
    void LateUpdate()
    {
        // The earlier follower aligns the deck top to the distant cliff floor.
        // Restore the scene-authored offset after that alignment, without editing it.
        if (visualRoot && deck && deck.parent == visualRoot)
            deck.localPosition = authoredPosition;
    }
}
#endif
