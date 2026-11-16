#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Authored offsets relative to the landing surface, shared by the editor and game.
    public sealed class CheckpointCharacterPlacementSettings : ScriptableObject
    {
        public Vector3 firstOffset;
        public Vector3 secondOffset;
        public float secondYawOffsetDegrees;
    }
}
#endif
