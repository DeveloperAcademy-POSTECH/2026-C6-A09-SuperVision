using UnityEngine;

namespace SuperVision.Climbing
{
    public enum HoldHand
    {
        Left,
        Right,
        Either
    }

    public enum HoldGrabArea
    {
        VisualBounds = 0,
        RootCollider = 1,
        CustomCollider = 2
    }

    /// <summary>
    /// Per-hold authoring data. Keep this component on the hold root:
    /// placement and reach evaluation live here, while meshes and feedback live on
    /// children. The visible model bounds are also used for grab evaluation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ClimbingHold : MonoBehaviour
    {
        [Header("Identity")]
        [SerializeField] private string holdId = "S01_H01";
        [SerializeField] private HoldHand requiredHand = HoldHand.Right;

        [Header("Grab Area")]
        [Tooltip("Visual Bounds follows the visible model. Root Collider uses a collider on this root. Custom Collider can use a simplified child Mesh/BoxCollider that follows the model shape.")]
        [SerializeField] private HoldGrabArea grabArea = HoldGrabArea.VisualBounds;
        [Tooltip("Optional exact grab volume. Assign a child MeshCollider/BoxCollider when Visual Bounds is too generous for this model.")]
        [SerializeField] private Collider customGrabCollider;
        [Tooltip("Refits an existing root SphereCollider after the runtime model is swapped. Custom Box/Mesh colliders are never changed.")]
        [SerializeField] private bool refitRootSphereColliderAfterModelSwap;

        [Header("Model Variant (optional)")]
        [Tooltip("A shared designer library. When empty, models are selected from Resources/HoldModels.")]
        [SerializeField] private HoldModelLibrary modelLibrary;
        [Tooltip("Replaces the existing visible mesh with one stable-random variant per hold ID at runtime.")]
        [SerializeField] private bool useRandomModelVariant = true;
        [SerializeField] private bool fitVariantToPreviousVisualSize = true;
        [SerializeField, Range(0.5f, 1.5f)] private float modelSizeMultiplier = 1f;
        [Tooltip("Corrects designer FBX files whose usable face points upward instead of toward the player.")]
        [SerializeField] private Vector3 modelFrontAxisCorrection = new Vector3(-90f, 0f, 0f);
        [Tooltip("Small spin around the visible front face. It never turns a hold sideways.")]
        [SerializeField, Range(0f, 35f)] private float frontFaceRotationVariation = 18f;

        public bool AllowCrossVariant { get; set; }
        public bool IsCrossHold { get; private set; }
        public bool UsesAuthoredVariant { get; private set; }
        private Transform generatedModelRoot;
        private bool customGrabColliderWarningIssued;

        public string HoldId => holdId;
        public HoldHand RequiredHand => requiredHand;
        public HoldGrabArea GrabArea => grabArea;

        /// <summary>
        /// Applies placement-facing data without exposing the runtime fields to
        /// every level author. Used by HoldPlacementAuthoring.
        /// </summary>
        public void Configure(string newHoldId, HoldHand hand, HoldGrabArea? newGrabArea = null)
        {
            holdId = string.IsNullOrWhiteSpace(newHoldId) ? gameObject.name : newHoldId;
            requiredHand = hand;
            if (newGrabArea.HasValue)
                grabArea = newGrabArea.Value;
        }

        /// <summary>
        /// Sets a dedicated model-shaped grab volume without changing the
        /// visible model. It is only used when Grab Area is Custom Collider.
        /// </summary>
        public void ConfigureCustomGrabCollider(Collider grabCollider)
        {
            customGrabCollider = grabCollider;
            customGrabColliderWarningIssued = false;
        }

        private void Start()
        {
            ApplyRandomModelVariant();
            if (generatedModelRoot != null)
                GetComponent<HoldFeedbackController>()?.RefreshVisualModelAndProfile();
        }

        /// <summary>
        /// Uses the hold ID as a stable seed: every generated hold receives a
        /// varied model, but it does not reshuffle while the player is training.
        /// </summary>
        [ContextMenu("Apply Random Model Variant")]
        public void ApplyRandomModelVariant()
        {
            if (!Application.isPlaying || !useRandomModelVariant || generatedModelRoot != null)
                return;

            GameObject modelPrefab = modelLibrary != null
                ? modelLibrary.GetVariant(holdId)
                : HoldModelLibrary.GetResourceVariant(holdId);
            int variantHash = 17;
            foreach (char c in holdId) variantHash = unchecked(variantHash * 31 + c);
            if (AllowCrossVariant && (variantHash & 0x7fffffff) % 7 == 0)
                modelPrefab = Resources.Load<GameObject>("NewHoldModels/Cross/Hold06_Cross");
            if (modelPrefab == null) return;
            var authored = modelPrefab.GetComponent<HoldModelVariant>();
            UsesAuthoredVariant = authored != null;
            IsCrossHold = authored != null && authored.cross;

            Transform visual = transform.Find("Visual");
            if (visual == null)
                visual = transform;

            Bounds previousBounds = GetVisualBounds(visual, out bool hasPreviousBounds);
            Renderer[] previousRenderers = visual.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in previousRenderers)
            {
                if (renderer != null)
                    renderer.enabled = false;
            }

            GameObject root = new GameObject("ModelVariant_Runtime");
            generatedModelRoot = root.transform;
            generatedModelRoot.SetParent(visual, false);
            // Scene-authored holds may use a non-uniform root scale. Compensate
            // before any rotation so imported FBXs keep their authored shape.
            generatedModelRoot.localScale = InverseLossyScale(visual.lossyScale);

            GameObject orientationRoot = new GameObject("ModelOrientation_Runtime");
            Transform modelOrientation = orientationRoot.transform;
            modelOrientation.SetParent(generatedModelRoot, false);
            modelOrientation.localRotation = Quaternion.Euler((authored != null ? Vector3.zero : modelFrontAxisCorrection) +
                new Vector3(0f, 0f, GetFrontFaceRotation()));
            Instantiate(modelPrefab, modelOrientation, false);

            if (!fitVariantToPreviousVisualSize || !hasPreviousBounds)
            {
                RefitRootSphereColliderToVisual(visual);
                return;
            }

            Bounds variantBounds = GetVisualBounds(generatedModelRoot, out bool hasVariantBounds);
            float previousSize = previousBounds.extents.magnitude * 2f;
            float variantSize = variantBounds.extents.magnitude * 2f;
            if (!hasVariantBounds || previousSize < 0.0001f || variantSize < 0.0001f)
            {
                RefitRootSphereColliderToVisual(visual);
                return;
            }

            float scale = previousSize / variantSize * modelSizeMultiplier;
            modelOrientation.localScale = Vector3.one * scale;
            variantBounds = GetVisualBounds(generatedModelRoot, out hasVariantBounds);
            generatedModelRoot.position += previousBounds.center - variantBounds.center;
            RefitRootSphereColliderToVisual(visual);
        }

        public void EnsureMinimumDepth(float currentDepth, float minimumDepth)
        {
            if (!UsesAuthoredVariant || currentDepth >= minimumDepth || currentDepth <= 0) return;
            var orientation = generatedModelRoot.GetChild(0);
            var scale = orientation.localScale;
            scale.z *= minimumDepth / currentDepth;
            orientation.localScale = scale;
        }

        private void RefitRootSphereColliderToVisual(Transform visual)
        {
            if (!refitRootSphereColliderAfterModelSwap || grabArea != HoldGrabArea.RootCollider)
                return;

            SphereCollider sphere = GetComponent<SphereCollider>();
            Bounds bounds = GetVisualBounds(visual, out bool hasBounds);
            if (sphere == null || !hasBounds)
                return;

            sphere.center = transform.InverseTransformPoint(bounds.center);
            float worldRadius = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z);
            float rootScale = Mathf.Max(Mathf.Abs(transform.lossyScale.x),
                Mathf.Abs(transform.lossyScale.y), Mathf.Abs(transform.lossyScale.z));
            sphere.radius = worldRadius / Mathf.Max(rootScale, 0.0001f);
        }

        private static Vector3 InverseLossyScale(Vector3 scale)
        {
            return new Vector3(
                Mathf.Abs(scale.x) > 0.0001f ? 1f / Mathf.Abs(scale.x) : 1f,
                Mathf.Abs(scale.y) > 0.0001f ? 1f / Mathf.Abs(scale.y) : 1f,
                Mathf.Abs(scale.z) > 0.0001f ? 1f / Mathf.Abs(scale.z) : 1f);
        }

        private float GetFrontFaceRotation()
        {
            int hash = 17;
            foreach (char character in holdId ?? string.Empty)
                hash = hash * 31 + character;
            float normalized = Mathf.Repeat(hash * 0.6180339f, 1f);
            return Mathf.Lerp(-frontFaceRotationVariation, frontFaceRotationVariation, normalized);
        }

        private static Bounds GetVisualBounds(Transform root, out bool hasBounds)
        {
            hasBounds = false;
            Bounds bounds = new Bounds();
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                // Intro presentation uses forceRenderingOff rather than disabling the
                // selected model. Keep ignoring disabled alternate variants so a model
                // swap cannot enlarge this hold's interaction bounds.
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    continue;
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                    bounds.Encapsulate(renderer.bounds);
            }
            return bounds;
        }

        // Gesture evaluation can call this before evaluating a hold. The current
        // course still owns its hand-tracking policy; this is hold-local metadata.
        public bool AcceptsHand(HoldHand hand)
        {
            return requiredHand == HoldHand.Either || hand == requiredHand;
        }

        /// <summary>
        /// Returns the shortest distance to the visible model's world-space
        /// bounds. This makes grab tolerance follow the actual hold size rather
        /// than using one oversized point radius for every hold.
        /// </summary>
        public float GetGrabSurfaceDistance(Vector3 worldPoint)
        {
            Collider grabCollider = ResolveGrabCollider();
            if (grabCollider != null)
            {
                return Vector3.Distance(worldPoint, grabCollider.ClosestPoint(worldPoint));
            }

            Transform visual = transform.Find("Visual") ?? transform;
            Bounds bounds = GetVisualBounds(visual, out bool hasBounds);
            return hasBounds
                ? Mathf.Sqrt(bounds.SqrDistance(worldPoint))
                : Vector3.Distance(worldPoint, transform.position);
        }

        private Collider ResolveGrabCollider()
        {
            if (grabArea == HoldGrabArea.CustomCollider)
            {
                if (customGrabCollider != null && customGrabCollider.enabled)
                    return customGrabCollider;

                if (!customGrabColliderWarningIssued)
                {
                    Debug.LogWarning($"[ClimbingHold] {name} uses Custom Collider but has none assigned; falling back to Visual Bounds.", this);
                    customGrabColliderWarningIssued = true;
                }
                return null;
            }

            if (grabArea == HoldGrabArea.RootCollider)
            {
                Collider rootCollider = GetComponent<Collider>();
                return rootCollider != null && rootCollider.enabled ? rootCollider : null;
            }

            return null;
        }
    }
}
