#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    /// <summary>
    /// Shared floor reference between the climbing course and its authored environment.
    /// It deliberately creates no mesh; Lv_Forest_ClimbEnvironment owns all floor visuals.
    /// </summary>
    [Serializable]
    public sealed class ClimbGroundStyle
    {
        [Tooltip("Fixed initial-eye offset used as the authored environment floor reference, not a measured physical floor.")]
        [Range(.8f, 1.4f)] public float eyeClearance = 1.1f;
    }
}
#endif
