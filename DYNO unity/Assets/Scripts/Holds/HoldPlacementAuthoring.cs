using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace SuperVision.Climbing
{
    /// <summary>
    /// One-stop Inspector configuration for a placed climbing hold. Keep this on
    /// the root; the mesh stays below Visual so feedback never resizes colliders.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ClimbingHold), typeof(HoldFeedbackController))]
    public sealed class HoldPlacementAuthoring : MonoBehaviour
    {
        [Header("Placement")]
        [SerializeField] private string holdId = "S01_H01";
        [SerializeField] private HoldHand requiredHand = HoldHand.Right;
        [Tooltip("Model root below this hold. Use a child named Visual for the cleanest hierarchy.")]
        [SerializeField] private Transform visual;

        [Header("Look & Feedback")]
        [Tooltip("Shared asset containing materials, state colors, and chalk-dust settings.")]
        [SerializeField] private HoldVisualProfile visualProfile;

        [Header("Collider")]
        [Tooltip("Fits a SphereCollider to the assigned Visual when Build / Update Hold is pressed.")]
        [SerializeField] private bool fitSphereCollider = true;
        [SerializeField, Min(0f)] private float colliderPadding = 0.01f;
        [Tooltip("Optional child Mesh/BoxCollider used only when ClimbingHold Grab Area is set to Custom Collider.")]
        [SerializeField] private Collider customGrabCollider;

        /// <summary>Called by the custom Inspector and the component context menu.</summary>
        [ContextMenu("Build / Update Hold")]
        public void BuildOrUpdate()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
                Undo.RegisterFullObjectHierarchyUndo(gameObject, "Build climbing hold");
#endif
            visual = ResolveVisual();
            if (visual == null)
            {
                Debug.LogWarning("[HoldPlacement] Assign a model child to Visual before building this hold.", this);
                return;
            }

            ClimbingHold hold = GetComponent<ClimbingHold>();
            hold.Configure(holdId, requiredHand);
            hold.ConfigureCustomGrabCollider(customGrabCollider);

            HoldFeedbackController feedback = GetComponent<HoldFeedbackController>();
            feedback.ConfigureForPlacement(visual, visualProfile);

            if (fitSphereCollider)
                FitColliderToVisual(visual);

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                EditorUtility.SetDirty(hold);
                EditorUtility.SetDirty(feedback);
                EditorUtility.SetDirty(this);
                EditorSceneManager.MarkSceneDirty(gameObject.scene);
            }
#endif
        }

        [ContextMenu("Fit Sphere Collider To Visual")]
        public void FitColliderToVisual()
        {
            Transform targetVisual = ResolveVisual();
            if (targetVisual != null)
                FitColliderToVisual(targetVisual);
        }

        private Transform ResolveVisual()
        {
            if (visual != null && visual != transform && visual.IsChildOf(transform))
                return visual;

            Transform namedVisual = transform.Find("Visual");
            if (namedVisual != null)
                return namedVisual;

            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.transform != transform)
                    return renderer.transform;
            }
            return null;
        }

        private void FitColliderToVisual(Transform targetVisual)
        {
            Renderer[] renderers = targetVisual.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return;

            Bounds localBounds = CalculateLocalBounds(renderers);
            SphereCollider sphere = GetComponent<SphereCollider>();
            if (sphere == null)
            {
                // Preserve an intentionally authored Box/MeshCollider rather
                // than silently adding a second collision volume.
                if (GetComponent<Collider>() != null)
                    return;
                sphere = gameObject.AddComponent<SphereCollider>();
            }

            sphere.center = localBounds.center;
            sphere.radius = Mathf.Max(localBounds.extents.x, localBounds.extents.y, localBounds.extents.z) + colliderPadding;
        }

        private Bounds CalculateLocalBounds(Renderer[] renderers)
        {
            bool hasPoint = false;
            Bounds result = new Bounds();
            foreach (Renderer renderer in renderers)
            {
                Bounds worldBounds = renderer.bounds;
                Vector3 min = worldBounds.min;
                Vector3 max = worldBounds.max;
                for (int x = 0; x <= 1; x++)
                for (int y = 0; y <= 1; y++)
                for (int z = 0; z <= 1; z++)
                {
                    Vector3 worldPoint = new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
                    Vector3 localPoint = transform.InverseTransformPoint(worldPoint);
                    if (!hasPoint)
                    {
                        result = new Bounds(localPoint, Vector3.zero);
                        hasPoint = true;
                    }
                    else
                        result.Encapsulate(localPoint);
                }
            }
            return result;
        }
    }
}
