
using UnityEngine;
using System;

public class SwiftReachCourse : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HandPoseFollower handTarget;
    [SerializeField] private Transform[] holds;

    [Header("Gesture Settings")]
    [SerializeField] private float reachRadius = 0.14f;
    [SerializeField] private float dwellSeconds = 0.4f;

    public event Action<int> HoldCompleted;
    public bool PauseEvaluation { get; set; }
    public bool IsFinished => finished;
    public bool UsedDebugInput { get; private set; }

    // The manual simulator control exercises the same event chain as a real hold.
    // It DOES NOT test the Swift distance/dwell algorithm; see TESTING.md.
    public bool TryDebugCompleteCurrentHold()
    {
#if DEVELOPMENT_BUILD && (UNITY_EDITOR || UNITY_VISIONOS)
        if (!enabled || finished || PauseEvaluation ||
            holdRenderers == null || holds == null || currentHold >= holds.Length)
            return false;

        UsedDebugInput = true;
        CompleteHold();
        return true;
#else
        return false;
#endif
    }

    public void ResetForNewRun()
    {
        currentHold = 0;
        elapsed = 0f;
        finished = false;
        UsedDebugInput = false;
        PauseEvaluation = false;
        if (holdRenderers != null)
            RefreshColors();
    }

    private int currentHold = 0;
    private float elapsed = 0f;
    private bool finished = false;

    private Renderer[] holdRenderers;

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

        if (handTarget == null ||
            holds == null || holds.Length == 0)
        {
            Debug.LogError(
                "[SwiftCourse] References not assigned."
            );

            enabled = false;
            return;
        }

        holdRenderers = new Renderer[holds.Length];

        for (int i = 0; i < holds.Length; i++)
        {
            if (holds[i] != null)
            {
                holdRenderers[i] =
                    holds[i].GetComponentInChildren<Renderer>(true);
            }
        }

        // Swift 네이티브 브리지 연결 확인
        int ping = NativeGestureBridge.Ping();

        Debug.Log(
            $"[SwiftBridge] Ping result = {ping}"
        );

        RefreshColors();
    }

    private void LateUpdate()
    {
        if (finished || !enabled || PauseEvaluation)
            return;

        Transform target = holds[currentHold];

        if (target == null)
            return;

        // Unity 손 좌표와 홀드 월드 좌표를 Swift에 전달
        var result = NativeGestureBridge.Evaluate(
            handTarget.transform.position,
            target.position,
            handTarget.IsTracked,
            reachRadius,
            dwellSeconds,
            Time.deltaTime,
            ref elapsed
        );

        switch (result)
        {
            case NativeGestureBridge.ReachState.Completed:
                CompleteHold();
                break;

            case NativeGestureBridge.ReachState.Error:
                Debug.LogError(
                    "[SwiftCourse] Native evaluation error."
                );
                enabled = false;
                break;
        }
    }

    private void CompleteHold()
    {
        int completedIndex = currentHold;

        Debug.Log(
            $"[SwiftCourse] Hold {currentHold + 1} completed."
        );

        currentHold++;
        elapsed = 0f;

        if (currentHold >= holds.Length)
        {
            finished = true;
            Debug.Log("[SwiftCourse] Course completed!");
        }

        RefreshColors();

        // 다른 스크립트에 홀드 성공을 알림
        Debug.Log(
            $"[SwiftCourse] Notify presentation. " +
            $"Listeners={HoldCompleted?.GetInvocationList().Length ?? 0}"
        );

        HoldCompleted?.Invoke(completedIndex);
    }


    private void RefreshColors()
    {
        for (int i = 0; i < holds.Length; i++)
        {
            Renderer rend = holdRenderers[i];

            if (rend == null)
                continue;

            if (i < currentHold)
                rend.material.color = completedColor;
            else if (i == currentHold)
                rend.material.color = activeColor;
            else
                rend.material.color = inactiveColor;
        }
    }
}
