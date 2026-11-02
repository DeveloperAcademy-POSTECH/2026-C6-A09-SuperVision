#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Appearance and mounting overlap. Reach pattern and climb motor tuning live elsewhere.
    [Serializable]
    public sealed class CliffStyle
    {
        public float sideMargin = .55f, bottomMargin = .6f, summitRise = .12f, summitDepth = 1.5f;
        public float mountainShoulderWidth = 2.2f, mountainRelief = .35f;
        public float edgeVariation = .16f, sideTurnDepth = .48f;
        public float mountOverlap = .008f, outlineWidth = .002f;
        // Keep the designer albedo close to its source colour. Use this only as a subtle art-direction tint.
        public Color rock = new Color(.94f, .96f, .94f);
        public Color outline = new Color(.16f, .24f, .20f);
        [Header("Triplanar rock texture")]
        [Tooltip("Optional. When omitted, the packaged grey plaster texture is used.")]
        public Texture2D albedoTexture;
        [Tooltip("Optional OpenGL normal map. When omitted, the packaged normal texture is used.")]
        public Texture2D normalTexture;
        [Range(.05f, 8f)] public float textureTiling = .75f;
        [Range(1f, 16f)] public float textureBlendSharpness = 6f;
        [Range(0f, 1f)] public float normalStrength = .32f;
        public GameObject summitRock;
        public bool decorations = true;
    }
}
#endif
