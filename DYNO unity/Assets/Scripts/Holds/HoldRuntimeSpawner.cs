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
