using UnityEngine;

namespace SuperVision.Climbing
{
    /// <summary>
    /// Runtime entry point for course-generation code. It configures the hold
    /// before Start, so model selection, feedback, sounds, dust, and hand
    /// filtering behave exactly like an Inspector-authored hold.
    /// </summary>
    public static class HoldRuntimeSpawner
    {
        /// <summary>
        /// Creates a hold and registers it with the course in one atomic step.
        /// Use this overload for gameplay holds; Spawn alone is intended only
        /// for decorative or specially managed holds.
        /// </summary>
        public static ClimbingHold SpawnAndRegister(
            SwiftReachCourse course,
            GameObject holdPrefab,
            Transform parent,
            Vector3 localPosition,
            Quaternion localRotation,
            Vector3 localScale,
            string holdId,
            HoldHand requiredHand,
            HoldGrabArea grabArea = HoldGrabArea.VisualBounds,
            HoldVisualProfile visualProfile = null)
        {
            if (course == null)
            {
                Debug.LogError("[HoldRuntimeSpawner] A SwiftReachCourse is required for a playable runtime hold.");
                return null;
            }

            string uniqueId = course.GetUniqueRuntimeHoldId(holdId);
            ClimbingHold hold = Spawn(holdPrefab, parent, localPosition, localRotation,
                localScale, uniqueId, requiredHand, grabArea, visualProfile);
            if (hold == null)
                return null;

            if (course.RegisterRuntimeHold(hold))
                return hold;

            Object.Destroy(hold.gameObject);
            return null;
        }

        /// <summary>Data-driven convenience overload for procedural generators.</summary>
        public static ClimbingHold SpawnAndRegister(
            SwiftReachCourse course,
            Transform parent,
            HoldSpawnDefinition definition,
            GameObject fallbackPrefab = null)
        {
            GameObject prefab = definition.prefab != null ? definition.prefab : fallbackPrefab;
            return SpawnAndRegister(course, prefab, parent, definition.localPosition,
                definition.LocalRotation, definition.LocalScale, definition.holdId,
                definition.requiredHand, definition.grabArea, definition.visualProfile);
        }

        public static ClimbingHold Spawn(
            GameObject holdPrefab,
            Transform parent,
            Vector3 localPosition,
            Quaternion localRotation,
            Vector3 localScale,
            string holdId,
            HoldHand requiredHand,
            HoldGrabArea grabArea = HoldGrabArea.VisualBounds,
            HoldVisualProfile visualProfile = null)
        {
            if (holdPrefab == null)
            {
                Debug.LogError("[HoldRuntimeSpawner] Hold prefab is required.");
                return null;
            }

            GameObject instance = Object.Instantiate(holdPrefab, parent);
            instance.name = string.IsNullOrWhiteSpace(holdId) ? holdPrefab.name : holdId;
            Transform root = instance.transform;
            root.localPosition = localPosition;
            root.localRotation = localRotation;
            root.localScale = localScale;

            ClimbingHold hold = instance.GetComponent<ClimbingHold>();
            HoldFeedbackController feedback = instance.GetComponent<HoldFeedbackController>();
            Transform visual = root.Find("Visual");
            if (hold == null || feedback == null || visual == null)
            {
                Debug.LogError("[HoldRuntimeSpawner] Prefab must contain ClimbingHold, HoldFeedbackController, and a Visual child.", instance);
                Object.Destroy(instance);
                return null;
            }

            hold.Configure(holdId, requiredHand, grabArea);
            if (visualProfile != null)
                feedback.ConfigureForPlacement(visual, visualProfile);
            else
                feedback.RefreshVisualModelAndProfile();

            return hold;
        }
    }
}
