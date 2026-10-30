
using UnityEngine;
using System;
using System.Collections.Generic;
using SuperVision.Climbing;

public enum ReleaseCompletionMode
{
    AnyDirection,
    PullDirectionOnly
}

public class SwiftReachCourse : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HandPoseFollower handTarget;
    [SerializeField] private Transform[] holds;

    [Header("Grab Settings")]
    [Tooltip("Small distance allowed outside the visible hold surface when starting a grab.")]
    [SerializeField, Min(0f)] private float surfaceGrabPadding = 0.025f;
    [Tooltip("Used only by legacy holds that do not have a ClimbingHold component.")]
    [SerializeField, Min(0.01f)] private float fallbackGrabRadius = 0.08f;
    [Tooltip("Extra distance required after contact before a release completes the hold. Prevents tracking jitter from completing it immediately.")]
    [SerializeField, Min(0f)] private float releaseHysteresis = 0.02f;
    [Tooltip("Any Direction matches a natural release. Pull Direction Only ignores sideways tracking jumps.")]
    [SerializeField] private ReleaseCompletionMode releaseCompletionMode = ReleaseCompletionMode.AnyDirection;
    [SerializeField] private HoldHand initialHand = HoldHand.Right;
    [SerializeField, Min(0.01f)] private float pullDistance = 0.10f;
    [SerializeField] private Vector3 pullDirection = Vector3.down;

    public event Action<int> HoldCompleted;
    public event Action RunReset;
    public bool PauseEvaluation { get; set; }
    public bool IsFinished => finished;
    public bool UsedDebugInput { get; private set; }

    // Read-only feedback data for presentation and debugging.
    public int CurrentHoldIndex => grabbedHold;
    public int HoldCount => holds == null ? 0 : holds.Length;
    public int CompletedHoldCount => completedHolds.Count;
    public HandPoseFollower ActiveHand => handTarget;
    public HoldHand ActiveRequiredHand => activeRequiredHand;
    public int GrabbedHoldIndex => grabbedHold;
    public bool IsHoldCompleted(int index) => completedHolds.Contains(index);

    /// <summary>
    /// Adds a hold generated at runtime to the same course, feedback, hand
    /// filtering, and completion flow used by Inspector-authored holds.
    /// </summary>
    public bool RegisterRuntimeHold(ClimbingHold hold)
    {
        if (hold == null)
        {
            Debug.LogWarning("[SwiftCourse] Cannot register a null runtime hold.", this);
            return false;
        }

        if (holds == null)
            holds = Array.Empty<Transform>();

        for (int i = 0; i < holds.Length; i++)
        {
            if (holds[i] == hold.transform)
                return true;
        }

        if (HasHoldId(hold.HoldId))
        {
            Debug.LogError($"[SwiftCourse] Duplicate hold ID '{hold.HoldId}'. Runtime holds need unique IDs for stable model selection and debugging.", hold);
            return false;
        }

        Array.Resize(ref holds, holds.Length + 1);
        holds[holds.Length - 1] = hold.transform;

        if (initialized)
        {
            RebuildHoldCache();
            // A generator can add a new reachable hold after a previous set
            // completed. Make the newly expanded course playable immediately.
            finished = false;
            RefreshColors();
        }
        return true;
    }

    /// <summary>Returns a deterministic, unused ID suitable for a generated hold.</summary>
    public string GetUniqueRuntimeHoldId(string requestedId)
    {
        string baseId = string.IsNullOrWhiteSpace(requestedId) ? "RuntimeHold" : requestedId.Trim();
        if (!HasHoldId(baseId))
            return baseId;

        int suffix = 2;
        string candidate;
        do
        {
            candidate = $"{baseId}_{suffix:00}";
            suffix++;
        }
        while (HasHoldId(candidate));
        return candidate;
    }

    public Transform GetHoldTransform(int index)
    {
        return holds != null && index >= 0 && index < holds.Length
            ? holds[index]
            : null;
    }

    // The manual simulator control exercises the same event chain as a real hold.
    // It DOES NOT test the native distance evaluation; see TESTING.md.
    public bool TryDebugCompleteCurrentHold()
    {
#if DEVELOPMENT_BUILD && (UNITY_EDITOR || UNITY_VISIONOS)
        if (!enabled || finished || PauseEvaluation ||
            holdRenderers == null || holds == null)
            return false;

        UsedDebugInput = true;
        for (int i = 0; i < holds.Length; i++)
        {
            HoldHand requiredHand = GetRequiredHand(i);
            if (!completedHolds.Contains(i) &&
                (requiredHand == activeRequiredHand || requiredHand == HoldHand.Either))
            {
                CompleteHold(i);
                return true;
            }
        }
        return true;
#else
        return false;
#endif
    }

    public void ResetForNewRun()
    {
        finished = false;
        UsedDebugInput = false;
        PauseEvaluation = false;
        grabbedHold = -1;
        completedHolds.Clear();
        SelectActiveHand(initialHand);
        RunReset?.Invoke();
        if (holdRenderers != null)
            RefreshColors();
    }

    private bool finished = false;
    private readonly HashSet<int> completedHolds = new HashSet<int>();
    private HoldHand activeRequiredHand;
    private int grabbedHold = -1;
    private Vector3 grabStartPosition;

    private Renderer[] holdRenderers;
    private ClimbingHold[] climbingHolds;
    private bool initialized;

    private readonly Color inactiveColor =
        new Color(0.38f, 0.45f, 0.55f);

    private readonly Color activeColor =
        new Color(1f, 0.72f, 0.28f);

    private readonly Color completedColor =
        new Color(0.25f, 0.78f, 0.64f);

    private void Start()
    {
        // Scene 2/3 do not own an XR rig: find the preserved hand tracker.
        if (handTarget == null)
        {
            handTarget = FindFirstObjectByType<HandPoseFollower>();
            if (handTarget != null)
                Debug.Log("[SwiftCourse] Bound persistent hand: " +
                          handTarget.name, this);
        }

        if (handTarget == null)
        {
            Debug.LogError(
                "[SwiftCourse] Hand target is not assigned."
            );

            enabled = false;
            return;
        }

        if (holds == null)
            holds = Array.Empty<Transform>();
        ValidateHoldIds();
        RebuildHoldCache();
        initialized = true;

        // Swift 네이티브 브리지 연결 확인
        int ping = NativeGestureBridge.Ping();

        Debug.Log(
            $"[SwiftBridge] Ping result = {ping}"
        );

        SelectActiveHand(initialHand);
        RefreshColors();
    }

    private void LateUpdate()
    {
        if (finished || !enabled || PauseEvaluation)
            return;

        if (handTarget == null || !handTarget.IsTracked)
        {
            grabbedHold = -1;
            return;
        }

        if (grabbedHold >= 0)
        {
            Vector3 direction = pullDirection.sqrMagnitude > 0.0001f ? pullDirection.normalized : Vector3.down;
            float pulled = Vector3.Dot(handTarget.transform.position - grabStartPosition, direction);
            float distance = GetHoldSurfaceDistance(grabbedHold, handTarget.transform.position, out float grabTolerance);
            bool releasedFromHold = distance > grabTolerance + releaseHysteresis &&
                                    (releaseCompletionMode == ReleaseCompletionMode.AnyDirection ||
                                     pulled > grabTolerance + releaseHysteresis);
            if (pulled >= pullDistance || releasedFromHold)
                CompleteHold(grabbedHold);
            return;
        }

        int candidate = FindReachableHold(handTarget.transform.position);
        if (candidate >= 0)
        {
            grabbedHold = candidate;
            grabStartPosition = handTarget.transform.position;
        }
    }

    private int FindReachableHold(Vector3 handPosition)
    {
        int nearestIndex = -1;
        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < HoldCount; i++)
        {
            HoldHand requiredHand = GetRequiredHand(i);
            if (completedHolds.Contains(i) ||
                (requiredHand != activeRequiredHand && requiredHand != HoldHand.Either))
                continue;
            float distance = GetHoldSurfaceDistance(i, handPosition, out float tolerance);
            if (distance <= tolerance && distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestIndex = i;
            }
        }
        return nearestIndex;
    }

    private float GetHoldSurfaceDistance(int index, Vector3 handPosition, out float tolerance)
    {
        Transform holdTransform = GetHoldTransform(index);
        ClimbingHold climbingHold = GetClimbingHold(index);
        tolerance = climbingHold != null ? surfaceGrabPadding : fallbackGrabRadius;

        if (holdTransform == null)
            return float.PositiveInfinity;

        return climbingHold != null
            ? climbingHold.GetGrabSurfaceDistance(handPosition)
            : Vector3.Distance(handPosition, holdTransform.position);
    }

    private void CompleteHold(int completedIndex)
    {
        Debug.Log(
            $"[SwiftCourse] Hold {completedIndex + 1} completed."
        );

        completedHolds.Add(completedIndex);
        grabbedHold = -1;

        if (holds.Length > 0 && completedHolds.Count >= holds.Length)
        {
            finished = true;
            Debug.Log("[SwiftCourse] Course completed!");
        }
        else
            SelectActiveHand(activeRequiredHand == HoldHand.Left ? HoldHand.Right : HoldHand.Left);

        RefreshColors();

        // 다른 스크립트에 홀드 성공을 알림
        Debug.Log(
            $"[SwiftCourse] Notify presentation. " +
            $"Listeners={HoldCompleted?.GetInvocationList().Length ?? 0}"
        );

        HoldCompleted?.Invoke(completedIndex);
    }

    private HoldHand GetRequiredHand(int index)
    {
        ClimbingHold climbingHold = GetClimbingHold(index);
        return climbingHold != null ? climbingHold.RequiredHand : HoldHand.Either;
    }

    private ClimbingHold GetClimbingHold(int index)
    {
        if (climbingHolds != null && index >= 0 && index < climbingHolds.Length)
            return climbingHolds[index];

        Transform hold = GetHoldTransform(index);
        return hold != null ? hold.GetComponent<ClimbingHold>() : null;
    }

    private bool HasHoldId(string holdId)
    {
        if (string.IsNullOrWhiteSpace(holdId) || holds == null)
            return false;

        for (int i = 0; i < holds.Length; i++)
        {
            ClimbingHold existing = holds[i] != null
                ? holds[i].GetComponent<ClimbingHold>()
                : null;
            if (existing != null && string.Equals(existing.HoldId, holdId, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private void ValidateHoldIds()
    {
        if (holds == null)
            return;

        HashSet<string> seenIds = new HashSet<string>();
        for (int i = 0; i < holds.Length; i++)
        {
            ClimbingHold hold = holds[i] != null
                ? holds[i].GetComponent<ClimbingHold>()
                : null;
            if (hold == null)
                continue;

            if (!seenIds.Add(hold.HoldId))
                Debug.LogWarning($"[SwiftCourse] Duplicate scene hold ID '{hold.HoldId}'. Give every hold a unique ID so stable model variants do not repeat unexpectedly.", hold);
        }
    }

    private void RebuildHoldCache()
    {
        holdRenderers = new Renderer[holds.Length];
        climbingHolds = new ClimbingHold[holds.Length];
        for (int i = 0; i < holds.Length; i++)
        {
            if (holds[i] == null)
                continue;

            holdRenderers[i] = holds[i].GetComponentInChildren<Renderer>(true);
            climbingHolds[i] = holds[i].GetComponent<ClimbingHold>();
        }
    }

    public void SelectActiveHand(HoldHand hand)
    {
        activeRequiredHand = hand == HoldHand.Left ? HoldHand.Left : HoldHand.Right;
        if (handTarget == null || finished)
            return;
        handTarget.SelectHand(activeRequiredHand == HoldHand.Right);
    }


    private void RefreshColors()
    {
        if (holds == null || holdRenderers == null)
            return;

        for (int i = 0; i < holds.Length; i++)
        {
            // Structured holds apply state through HoldFeedbackController. Leaving
            // their materials alone prevents the legacy color path from racing the
            // approach/completion feedback.
            if (holds[i] != null && holds[i].GetComponent<HoldFeedbackController>() != null)
                continue;

            Renderer rend = holdRenderers[i];

            if (rend == null)
                continue;

            if (completedHolds.Contains(i))
                rend.material.color = completedColor;
            else if (GetRequiredHand(i) == activeRequiredHand || GetRequiredHand(i) == HoldHand.Either)
                rend.material.color = activeColor;
            else
                rend.material.color = inactiveColor;
        }
    }
}
