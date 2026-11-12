#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SuperVision.CourseStart;

[InitializeOnLoad]
public static class ForestPreloadChecks
{
    const string Key = "DYNO.ForestPreloadChecks";
    static int stage, lastFrame = -1;
    static double deadline, stageStarted;
    static PlaceholderCourseView view;
    static DevelopmentCourseController controller;
    static ForestEnvironmentLoad request;
    static Material originalSky;
    static bool stalledBeforeReveal;
    static double revealStarted, revealCompleted;
    static readonly List<string> errors = new List<string>();
    static readonly List<string> milestones = new List<string>();
    static ForestPreloadChecks() { if (SessionState.GetBool(Key, false)) Attach(); }
    static void Attach()
    {
        deadline = EditorApplication.timeSinceStartup + 180;
        EditorApplication.update += Tick;
    }
    static void Log(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message);
        if (message.StartsWith("[GameEntryTiming]")) {
            milestones.Add(message);
            if (!string.IsNullOrEmpty(stack)) errors.Add("Timing logs must not capture stack traces");
            if (message.Contains("stage=environment-visibility-complete") && !stalledBeforeReveal) {
                // Reproduce a slow visibility/rendering frame immediately BEFORE the
                // reveal begins. Its delta must not consume the new 1.15-second reveal.
                stalledBeforeReveal = true;
                System.Threading.Thread.Sleep(1400);
            }
            if (message.Contains("stage=forest-reveal-start")) revealStarted = Time.realtimeSinceStartupAsDouble;
            if (message.Contains("stage=forest-reveal-complete")) revealCompleted = Time.realtimeSinceStartupAsDouble;
        }
    }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Preload test camera").AddComponent<Camera>();
        camera.tag = "MainCamera";
        camera.transform.position = new Vector3(1, 1.2f, -2);
        camera.gameObject.AddComponent<AudioListener>();
        var root = new GameObject("Preload course fixture");
        var fixture = root.AddComponent<PlaceholderCourseView>();
        fixture.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        fixture.holdPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        var c = root.AddComponent<DevelopmentCourseController>();
        c.courseView = fixture;
        c.LegacyCourseForChecks = true;
        c.syntheticInput = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Scenes/LauncherSyntheticWorkspace.json");
        SessionState.SetBool(Key, true);
        Attach();
        EditorApplication.isPlaying = true;
    }
    static void Check(bool condition, string reason) { if (!condition) throw new Exception(reason); }
    static ForestEnvironmentLoad[] Requests() => UnityEngine.Object.FindObjectsByType<ForestEnvironmentLoad>(FindObjectsSortMode.None);
    static bool ForestLoaded() => SceneManager.GetSceneByName(ForestEnvironmentScene.Name).isLoaded;
    static void CheckPlacementPolicy()
    {
        var simulator = new CoursePlacementGate(requiresFloor: false);
        var device = new CoursePlacementGate(requiresFloor: true);
        var sample = new CourseHeadSample { valid = true, hasHorizontalForward = true,
            requiresFreshPose = true, freshPose = true };
        Check(simulator.Observe(sample, out _), "Simulator must accept a fresh head without waiting for a floor");
        Check(!device.Observe(sample, out _), "Device must still wait for a tracked floor");
        Check(device.CanPlaceWithFallback(sample), "Device timeout fallback remains available");
        sample.hasFloor = true;
        Check(device.Observe(sample, out _), "Device accepts a classified floor with a fresh pose");
        sample.freshPose = false;
        Check(!simulator.Observe(sample, out _) && !device.Observe(sample, out _), "Neither platform accepts stale tracking");
        sample.freshPose = true; sample.valid = false;
        Check(!simulator.Observe(sample, out _) && !device.Observe(sample, out _), "Neither platform accepts invalid tracking");
        sample.valid = true; sample.hasHorizontalForward = false;
        Check(!simulator.Observe(sample, out _) && !device.Observe(sample, out _), "Both platforms require a usable heading");
    }
    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Preload timeout stage=" + stage);
            if (!EditorApplication.isPlaying || Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            Check(errors.Count == 0, string.Join("\n", errors));
            switch (stage)
            {
                case 0:
                    if (Time.frameCount < 10) return;
                    controller = UnityEngine.Object.FindFirstObjectByType<DevelopmentCourseController>();
                    if (controller == null) return;
                    // Capture the actual Play Mode scenarios, after Editor startup and
                    // its unrelated search-index initialization have completed.
                    Application.logMessageReceived += Log;
                    CheckPlacementPolicy();
                    view = controller.courseView;
                    originalSky = RenderSettings.skybox;
                    view.PreloadEnvironment();
                    request = Requests().Single();
                    view.PreloadEnvironment();
                    Check(Requests().Length == 1, "Preload must be idempotent");
                    view.Clear(); // Cancel immediately, before staging has finished.
                    view.PreloadEnvironment();
                    request = Requests().Single(x => x != request);
                    stage = 1;
                    break;
                case 1:
                    if (!request.IsStaged) return;
                    Check(Requests().Length == 1, "Early cancellation must drain before restart");
                    Check(!view.IsPrepared && !ForestLoaded() && RenderSettings.skybox == originalSky,
                        "Staging must not create a course, activate the forest, or change lighting");
                    view.Clear(); // Cancellation with no content used to be ignored.
                    view.PreloadEnvironment(); // Must wait for the previous request's drain/unload.
                    stage = 2;
                    break;
                case 2:
                    var requests = Requests();
                    if (requests.Length != 1 || requests[0] == request || !requests[0].IsStaged) return;
                    Check(!ForestLoaded() && RenderSettings.skybox == originalSky, "Cancelled activation leaked scene/sky");
                    view.Clear();
                    stage = 3;
                    break;
                case 3:
                    if (Requests().Length != 0) return;
                    Check(!ForestLoaded(), "Cancellation must release the forest");
                    controller.PlacementSampleOverride = () => default;
                    controller.Begin();
                    stageStarted = EditorApplication.timeSinceStartup;
                    stage = 4;
                    break;
                case 4:
                    if (EditorApplication.timeSinceStartup - stageStarted < .5) return;
                    Check(!view.IsPrepared && Requests().Length == 1, "Preload must run during placement wait");
                    controller.PlacementSampleOverride = null;
                    stage = 5;
                    break;
                case 5:
                    Check(controller.CurrentPhase != DevelopmentCourseController.Phase.Error, "Preparation failed");
                    if (!milestones.Any(x => x.Contains("stage=forest-reveal-complete"))) {
                        Check(!controller.EnvironmentPresented, "Pause HUD must stay hidden while the forest loads/reveals");
                        return;
                    }
                    Check(stalledBeforeReveal && revealCompleted - revealStarted >= 1.14,
                        "A preceding 1.4-second stall must not skip the 1.15-second reveal");
                    if (!milestones.Any(x => x.Contains("stage=game-playing"))) return;
                    Check(controller.EnvironmentPresented, "Pause HUD becomes available in the revealed forest");
                    Check(milestones.FindIndex(x => x.Contains("stage=forest-reveal-complete")) <
                        milestones.FindIndex(x => x.Contains("stage=pause-hud-ready")), "HUD readiness follows the full forest reveal");
                    Check(view.IsEnvironmentReady && view.Backdrop.IsBuilt && view.AreHoldVisualsReady, "Entry dependencies ready");
                    Check(Vector3.Distance(view.EnvironmentRoot.position, view.ClimbRun.transform.position) < .001f, "Placement preserved");
                    Check(milestones.FindIndex(x => x.Contains("stage=forest-load-start")) <
                        milestones.FindIndex(x => x.Contains("stage=placement-ready")), "Loading must precede placement");
                    controller.ReturnToTitle();
                    Check(!controller.EnvironmentPresented, "Title/restart cannot retain an old forest-ready signal");
                    view.PreloadEnvironment();
                    stage = 6;
                    break;
                case 6:
                    var remaining = Requests();
                    if (remaining.Length != 1 || !remaining[0].IsStaged) return;
                    UnityEngine.Object.Destroy(controller.gameObject);
                    stage = 7;
                    break;
                case 7:
                    if (Requests().Length != 0) return;
                    Check(!ForestLoaded() && RenderSettings.skybox == originalSky, "View destruction must drain and restore");
                    Debug.Log("FOREST_PRELOAD_CHECKS_PASSED staged/cancel/restart/device-simulator-policy/stalled-frame-reveal/no-log-stack/destroy");
                    Finish(0);
                    break;
            }
        }
        catch (Exception error) { Debug.LogException(error); Finish(1); }
    }
    static void Finish(int code)
    {
        SessionState.EraseBool(Key);
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= Log;
        EditorApplication.Exit(code);
    }
}
#endif
