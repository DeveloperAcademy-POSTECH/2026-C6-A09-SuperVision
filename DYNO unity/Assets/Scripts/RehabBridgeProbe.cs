// Shared visionOS integration bridge (Simulator AND Device).
// Preserves the tested scene-selection bridge while removing timer-based completion.
// This is still the legacy three-course POC; the planned rehab flow is documented separately.
#if UNITY_VISIONOS && !UNITY_EDITOR
using System.Collections;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class RehabBridgeProbe : MonoBehaviour
{
    private const float PollInterval = 0.10f;
    private static RehabBridgeProbe instance;

    private bool isChangingScene;
    private bool resultSent;
    private int selectedMode;
    private float nextPoll;
    private SwiftReachCourse currentCourse;

    [DllImport("__Internal", EntryPoint = "RC_ProbeReset")]
    private static extern void NativeReset();

    [DllImport("__Internal", EntryPoint = "RC_ProbePopMode")]
    private static extern int NativePopMode();

    [DllImport("__Internal", EntryPoint = "RC_ProbeCompleteWithSource")]
    private static extern void NativeCompleteWithSource(int count, int isDebug);

#if DEVELOPMENT_BUILD
    [DllImport("__Internal", EntryPoint = "RC_ProbePopDebugHold")]
    private static extern int NativePopDebugHold();

    [DllImport("__Internal", EntryPoint = "RC_ProbeIsSimulator")]
    private static extern int NativeIsSimulator();
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (UnityEngine.Object.FindFirstObjectByType<ReachMeasurementPreview>() != null) return;
        if (instance != null) return;
        GameObject go = new GameObject("RehabBridgeProbe");
        DontDestroyOnLoad(go);
        go.AddComponent<RehabBridgeProbe>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        NativeReset();
        SceneManager.sceneLoaded += OnSceneLoaded;
        Debug.Log("[RehabBridge] Ready: SwiftUI scene commands and actual completion events.");
    }

    private void OnDestroy()
    {
        if (instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        UnsubscribeCourse();
        instance = null;
    }

    private void Update()
    {
        if (isChangingScene || Time.realtimeSinceStartup < nextPoll)
            return;

        nextPoll = Time.realtimeSinceStartup + PollInterval;
        int request = NativePopMode();
        if (request >= 1 && request <= 3)
        {
            HandleModeRequest(request);
            return;
        }

#if DEVELOPMENT_BUILD
        // No auto-completion. This command is accepted ONLY in a Simulator
        // Development Build, and only while a loaded course is ready.
        if (selectedMode != 0 && currentCourse != null && NativeIsSimulator() == 1
            && NativePopDebugHold() == 1)
        {
            if (currentCourse.TryDebugCompleteCurrentHold())
                Debug.Log("[RehabDebug] Manually completed ONE hold (simulated input).");
            else
                Debug.Log("[RehabDebug] Ignored: course finished or transitioning.");
        }
#endif
    }

    private void HandleModeRequest(int request)
    {
        string sceneName = SceneName(request);
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"[RehabBridge] Scene missing from Build Profile: {sceneName}");
            return;
        }

        // The initial Level_Fade contains the persisted XR rig. Reloading
        // it after switching scenes would duplicate the rig. Until XRBootstrap
        // is isolated, this navigation direction remains unsupported.
        if (request == 1 && SceneManager.GetActiveScene().name != "Level_Fade")
        {
            Debug.LogWarning("[RehabBridge] Returning to Fade requires an app restart until XRBootstrap is separated.");
            return;
        }

        selectedMode = request;
        resultSent = false;
        Debug.Log($"[RehabBridge] Selected mode={request} -> {sceneName}");

        if (request == 1)
        {
            // Same-scene restart: reset completed holds and Fade sections.
            var course = FindFirstObjectByType<SwiftReachCourse>();
            if (course != null)
                course.ResetForNewRun();
            var presentation = FindFirstObjectByType<ClimbingPresentationController>();
            if (presentation != null)
                presentation.ResetFadeForNewRun();
            BindCourse();
            return;
        }

        StartCoroutine(LoadRequestedScene(sceneName));
    }

    private static string SceneName(int mode)
    {
        switch (mode)
        {
            case 1: return "Level_Fade";
            case 2: return "Level_Scroll";
            case 3: return "Level_Sphere";
            default: return string.Empty;
        }
    }

    private IEnumerator LoadRequestedScene(string sceneName)
    {
        isChangingScene = true;
        UnsubscribeCourse();

        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        if (op == null)
        {
            Debug.LogError("[RehabBridge] Scene load operation was null.");
            isChangingScene = false;
            yield break;
        }

        yield return op;
        Debug.Log($"[RehabBridge] Loaded {SceneManager.GetActiveScene().name}");
        isChangingScene = false;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (selectedMode == 0 || scene.name != SceneName(selectedMode))
            return;
        BindCourse();
    }

    private void BindCourse()
    {
        // Existing A -> B -> C auto-advance competes with the SwiftUI flow.
        var autoAdvance = FindFirstObjectByType<NextSceneOnComplete>();
        if (autoAdvance != null)
        {
            autoAdvance.enabled = false;
            Debug.Log("[RehabBridge] Disabled legacy auto-advance for selected course.");
        }

        UnsubscribeCourse();
        currentCourse = FindFirstObjectByType<SwiftReachCourse>();
        if (currentCourse == null)
        {
            Debug.LogError("[RehabBridge] SwiftReachCourse not found.");
            return;
        }

        currentCourse.HoldCompleted += OnHoldCompleted;
    }

    private void UnsubscribeCourse()
    {
        if (currentCourse != null)
            currentCourse.HoldCompleted -= OnHoldCompleted;
        currentCourse = null;
    }

    private void OnHoldCompleted(int completedIndex)
    {
        if (currentCourse == null || !currentCourse.IsFinished)
            return;

        // Debug holds use the same course-completion event chain, but are
        // marked as simulated in the result UI. Never treat them as patient data.
        ReportCompletion(completedIndex + 1, currentCourse.UsedDebugInput);
    }

    private void ReportCompletion(int completedCount, bool isDebug)
    {
        if (resultSent) return;
        resultSent = true;
        if (currentCourse != null)
            currentCourse.PauseEvaluation = true;

        Debug.Log($"[RehabBridge] Course completed: count={completedCount}, source={(isDebug ? "simulated" : "real")}");
        NativeCompleteWithSource(completedCount, isDebug ? 1 : 0);
    }
}
#endif
