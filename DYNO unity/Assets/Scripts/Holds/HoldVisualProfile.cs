using UnityEngine;

namespace SuperVision.Climbing
{
    /// <summary>
    /// Reusable surface and feedback palette for a climbing hold.
    /// Keep model-specific meshes on the hold's Visual child; this asset can be
    /// shared by any number of hold prefabs and swapped without editing code.
    /// </summary>
    [CreateAssetMenu(fileName = "HoldStyle", menuName = "SuperVision/Climbing/Hold Visual Profile")]
    public sealed class HoldVisualProfile : ScriptableObject
    {
        [Header("Surface Materials (optional)")]
        [Tooltip("Applied by material-slot index to every renderer below Visual. Leave empty to preserve the model's own materials.")]
        [SerializeField] private Material[] surfaceMaterials;

        [Header("Shared Feedback Assets")]
        [Tooltip("Used when a reusable hold creates its contact-dust emitter at runtime.")]
        [SerializeField] private Texture2D contactDustTexture;
        [Tooltip("Use a URP particle material here so runtime-created dust never falls back to an unsupported shader.")]
        [SerializeField] private Material contactDustMaterial;
        [Tooltip("Compact transparent powder patch used for residue that conforms to a hold surface.")]
        [SerializeField] private Texture2D chalkContactTexture;

        [Header("Feedback Colors")]
        [SerializeField] private Color idleColor = new Color(0.38f, 0.45f, 0.55f, 1f);
        [SerializeField] private Color targetColor = new Color(1f, 0.72f, 0.28f, 1f);
        [SerializeField] private Color holdingColor = new Color(0.50f, 0.90f, 1f, 1f);
        [SerializeField] private Color completedColor = new Color(0.25f, 0.78f, 0.64f, 1f);

        public Texture2D ContactDustTexture => contactDustTexture;
        public Material ContactDustMaterial => contactDustMaterial;
        public Texture2D ChalkContactTexture => chalkContactTexture;

        public Color GetStateColor(HoldFeedbackState state)
        {
            return state switch
            {
                HoldFeedbackState.Target => targetColor,
                HoldFeedbackState.Holding => holdingColor,
                HoldFeedbackState.Completed => completedColor,
                _ => idleColor
            };
        }

        public void ApplyMaterials(Renderer renderer)
        {
            if (renderer == null || surfaceMaterials == null || surfaceMaterials.Length == 0)
                return;

            Material[] materials = renderer.sharedMaterials;
            if (materials == null || materials.Length == 0)
                return;

            for (int i = 0; i < materials.Length; i++)
            {
                Material overrideMaterial = surfaceMaterials[Mathf.Min(i, surfaceMaterials.Length - 1)];
                if (overrideMaterial != null)
                    materials[i] = overrideMaterial;
            }
            renderer.sharedMaterials = materials;
        }
    }
}
