using System;
using System.Diagnostics;
using System.IO;
using SuperVision.CourseStart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

[InitializeOnLoad]
public static class DevelopmentCourseChecks
{
    const string Key = "DYNO.DevelopmentCourseChecks";
    static DevelopmentCourseController controller;
    static Stopwatch timeout, countdown;
    static int stage;
    static bool titleAcknowledged;
    static int titleRequestFrame;
    static GameObject removedCourse;
    static DevelopmentCourseChecks() { if (SessionState.GetBool(Key, false)) Attach(); }
    static void Attach() { stage = 0; timeout = Stopwatch.StartNew(); EditorApplication.update += Tick; }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Test camera").AddComponent<Camera>();
        camera.tag = "MainCamera"; camera.backgroundColor = Color.magenta;
        var root = new GameObject("Development flow test");
        var view = root.AddComponent<PlaceholderCourseView>();
        view.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        view.holdPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        root.AddComponent<DevelopmentCourseController>().courseView = view;
        SessionState.SetBool(Key, true); Attach(); EditorApplication.isPlaying = true;
    }
    static void Tick()
    {
        try
        {
            if (timeout.Elapsed.TotalSeconds > 30) throw new Exception("Timeout at stage " + stage);
            if (!EditorApplication.isPlaying) return;
            if (stage == 0)
            {
                controller = UnityEngine.Object.FindFirstObjectByType<DevelopmentCourseController>();
                if (controller == null) return;
                controller.Begin(); stage = 1;
            }
            else if (stage == 1 && controller.CurrentPhase == DevelopmentCourseController.Phase.Error)
            {
                Check(!controller.courseView.IsPrepared, "Missing data must not generate a course");
                controller.ReturnToTitle();
                string repo = Directory.GetParent(Application.dataPath).Parent.FullName;
                controller.syntheticInput = new TextAsset(File.ReadAllText(Path.Combine(repo, "Docs/ReachWorkspaceExamples/partial/workspace.json")));
                controller.Begin(); stage = 6;
            }
            else if (stage == 6 && controller.CurrentPhase == DevelopmentCourseController.Phase.Error)
            {
                Check(!controller.courseView.IsPrepared, "Incomplete bilateral data must not generate a course");
                controller.ReturnToTitle();
                string repo = Directory.GetParent(Application.dataPath).Parent.FullName;
                controller.syntheticInput = new TextAsset(File.ReadAllText(Path.Combine(repo, "Docs/ReachWorkspaceExamples/bilateral/workspace.json")));
                controller.Begin(); controller.Begin(); stage = 2;
            }
            else if (stage == 2 && controller.CurrentPhase == DevelopmentCourseController.Phase.Countdown)
            {
                Check(Camera.main.backgroundColor == Color.black && controller.Countdown == 3 && controller.courseView.IsPrepared && controller.courseView.RevealProgress == 1, "Preparation before countdown");
                Check(controller.courseView.HoldCourse != null && controller.courseView.HoldCourse.HoldCount == 5 && controller.courseView.HoldCourse.PauseEvaluation, "Team holds registered and paused during countdown");
                for (int i = 0; i < 5; i++) {
                    var hold = controller.courseView.HoldCourse.GetHoldTransform(i).GetComponent<SuperVision.Climbing.ClimbingHold>();
                    Check(hold != null && hold.HoldId == $"Fixture_{i + 1:00}" && hold.RequiredHand == (i % 2 == 0 ? SuperVision.Climbing.HoldHand.Right : SuperVision.Climbing.HoldHand.Left), "Hold ID and alternating hands");
                }
                controller.ReturnToTitle(); stage = 3;
            }
            else if (stage == 3)
            {
                Check(Camera.main.backgroundColor == Color.magenta && controller.CurrentPhase == DevelopmentCourseController.Phase.Title && !controller.courseView.IsPrepared, "Cancel/reset");
                controller.Begin(); stage = 4;
            }
            else if (stage == 4 && controller.CurrentPhase == DevelopmentCourseController.Phase.Countdown)
            { countdown = Stopwatch.StartNew(); stage = 5; }
            else if (stage == 5 && controller.CurrentPhase == DevelopmentCourseController.Phase.Playing)
            {
                Check(countdown.Elapsed.TotalSeconds >= 3.5 && countdown.Elapsed.TotalSeconds < 6, "Realtime countdown");
                Check(GameObject.Find("Countdown") == null, "Countdown disappears after start");
                Check(GameObject.Find("Pause button") == null, "Unity pause fixture removed");
                Check(controller.courseView.HoldCourse.enabled && controller.courseView.HoldCourse.ActiveHand != null, "Experimental course has a hand follower");
                for (int i = 0; i < 5; i++)
                    Check(controller.courseView.HoldCourse.GetHoldTransform(i).GetComponentInChildren<Renderer>() != null, "Team hold model rendered");
                controller.Pause();
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Paused && controller.courseView.HoldCourse.PauseEvaluation, "Pause state");
                controller.Resume();
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Playing && !controller.courseView.HoldCourse.PauseEvaluation, "Resume state");
                float remaining = controller.RemainingSeconds;
                controller.Pause(); controller.AdvanceSession(10);
                Check(controller.RemainingSeconds == remaining, "Pause freezes clock");
                controller.EndSession(1);
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Ending && controller.EndReason == 1, "Quit enters ending");
                controller.EndSession(3);
                Check(controller.EndReason == 1, "Terminal reason is immutable");
                controller.AdvanceSession(1.3f);
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Results, "Ending enters results");
                controller.ReturnToTitle(); controller.Begin(); stage = 7; return;
            }
            else if (stage == 7 && controller.CurrentPhase == DevelopmentCourseController.Phase.Playing)
            {
                Check(controller.RemainingSeconds > 179, "Restart resets clock");
                controller.AdvanceSession(181);
                Check(controller.EndReason == 2 && controller.RemainingSeconds == 0, "Real clock timeout");
                controller.AdvanceSession(1.3f);
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Results, "Timeout results");
                removedCourse = controller.courseView.HoldCourse.gameObject;
                titleRequestFrame = Time.frameCount;
                controller.RequestReturnToTitle(() => {
                    Check(Time.frameCount > titleRequestFrame && removedCourse == null, "Ack waits for deferred course destruction");
                    titleAcknowledged = true;
                });
                Check(!titleAcknowledged && removedCourse != null, "Return request cannot acknowledge synchronously");
                stage = 8;
            }
            else if (stage == 8 && titleAcknowledged)
            {
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Title && !controller.courseView.IsPrepared, "Cleanup after paused game");
                Debug.Log("DEVELOPMENT_COURSE_CHECKS_PASSED seconds=" + countdown.Elapsed.TotalSeconds.ToString("F2")); Finish(0);
            }
        }
        catch (Exception error) { Debug.LogException(error); Finish(1); }
    }
    static void Check(bool condition, string reason) { if (!condition) throw new Exception(reason); }
    static void Finish(int code) { SessionState.EraseBool(Key); EditorApplication.update -= Tick; EditorApplication.Exit(code); }
}
