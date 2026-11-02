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
        public Color rock = new Color(.38f, .43f, .36f);
        public Color outline = new Color(.16f, .24f, .20f);
        public GameObject summitRock;
        public bool decorations = true;
    }
}
#endif
