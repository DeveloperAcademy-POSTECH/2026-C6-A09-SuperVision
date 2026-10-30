using System;
using UnityEngine;

namespace SuperVision.Climbing
{
    /// <summary>
    /// One serializable record for generator-owned hold placement. Keeping this
    /// data separate from generation code makes hand balance, spacing, and
    /// difficulty validation possible before anything is instantiated.
    /// </summary>
    [Serializable]
    public struct HoldSpawnDefinition
    {
        [Tooltip("Prefab based on Hold_Base. Leave this null only when the generator supplies a shared fallback prefab.")]
        public GameObject prefab;
        public string holdId;
        public HoldHand requiredHand;
        public HoldGrabArea grabArea;
        public Vector3 localPosition;
        public Vector3 localEulerAngles;
        public Vector3 localScale;
        public HoldVisualProfile visualProfile;

        public Quaternion LocalRotation => Quaternion.Euler(localEulerAngles);
        public Vector3 LocalScale => localScale.sqrMagnitude < 0.0001f ? Vector3.one : localScale;
    }
}
