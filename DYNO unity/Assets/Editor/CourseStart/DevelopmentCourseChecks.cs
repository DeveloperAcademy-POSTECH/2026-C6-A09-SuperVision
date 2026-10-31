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
    static ClimbCourseReplay replay;
    static double replayTime;
    static DevelopmentCourseChecks() { if (SessionState.GetBool(Key, false)) Attach(); }
    static void Attach() { stage = 0; timeout = Stopwatch.StartNew(); EditorApplication.update += Tick; }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Test camera").AddComponent<Camera>();
        camera.tag = "MainCamera"; camera.backgroundColor = Color.magenta;
        camera.gameObject.AddComponent<AudioListener>();
        camera.transform.SetPositionAndRotation(new Vector3(1, 1.4f, -2), Quaternion.Euler(0, 25, 0));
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
            if (timeout.Elapsed.TotalSeconds > 180) throw new Exception("Timeout at stage " + stage + " hold=" + replay?.Target);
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
                Check(controller.courseView.ClimbRun != null && controller.courseView.ClimbRun.Count == 32 && controller.courseView.ClimbRun.IsPaused, "Team holds registered and paused during countdown");
                for (int i = 0; i < 32; i++) {
                    var hold = controller.courseView.ClimbRun.Holds[i];
                    Check(hold != null && hold.HoldId == $"Climb_{controller.courseView.courseSeed}_{i + 1:00}" && hold.RequiredHand == SuperVision.Climbing.HoldHand.Either, "Hold ID and unrestricted hands");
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
                Check(countdown.Elapsed.TotalSeconds >= 2.9 && countdown.Elapsed.TotalSeconds < 6, "Realtime countdown");
                Check(GameObject.Find("Countdown") == null, "Countdown disappears after start");
                Check(GameObject.Find("Pause button") == null, "Unity pause fixture removed");
                Check(controller.courseView.ClimbRun.enabled && controller.courseView.ClimbRun.Motor != null, "Experimental course has a hand follower");
                for (int i = 0; i < 32; i++)
                    Check(controller.courseView.ClimbRun.Holds[i].GetComponentInChildren<Renderer>() != null, "Team hold model rendered");
                var backdrop = controller.courseView.Backdrop;
                Check(backdrop.FrontDepth > controller.courseView.ClimbRun.Layout.Bounds.max.z + .12f, "Background clears deepest hold");
                backdrop.SetVisible(false);
                Check(!backdrop.IsVisible && controller.courseView.ClimbRun.Holds[31].gameObject.activeInHierarchy, "Hiding background preserves holds");
                backdrop.SetVisible(true);
                controller.Pause();
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Paused && controller.courseView.ClimbRun.IsPaused, "Pause state");
                controller.Resume();
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Playing && !controller.courseView.ClimbRun.IsPaused, "Resume state");
                Debug.Log("DEVELOPMENT_COUNTDOWN_CHECK_PASSED seconds=" + countdown.Elapsed.TotalSeconds.ToString("F2"));
                replay = new ClimbCourseReplay(controller.courseView.ClimbRun);
                replayTime = Time.realtimeSinceStartupAsDouble; stage = 7;
            }
            else if (stage == 7)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                replay.Tick((float)(now - replayTime), now); replayTime = now;
                var run = controller.courseView.ClimbRun;
                Check(controller.CurrentPhase != DevelopmentCourseController.Phase.Paused, "Replay must not lose tracking");
                if (!run.Motor.Completed) return;
                Check(replay.Acquired == 31, "Traverse a starting hold and all thirty climbing holds");
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Completed, "Full course completion reaches controller");
                Check(Mathf.Abs(run.Motor.Height - run.Layout.GoalHeight) < .0001f, "Generated goal height reached");
                Check(Mathf.Abs(run.Holds[31].transform.localPosition.y - run.Motor.Height - run.Layout[0].position.y) < .0001f,
                    "Final hold pulled to initial row with translated/rotated game frame");
                foreach (var hold in run.Holds)
                    foreach (var renderer in hold.GetComponentsInChildren<Renderer>())
                        if (renderer.enabled && !(renderer is ParticleSystemRenderer))
                            foreach (var corner in new[] { renderer.bounds.min, renderer.bounds.max })
                                Check(run.transform.InverseTransformPoint(corner).z < controller.courseView.Backdrop.FrontDepth,
                                    "Rendered hold must remain in front of backdrop");
                Debug.Log($"DEVELOPMENT_COURSE_CHECKS_PASSED holds={run.Count} acquired={replay.Acquired} goal={run.Motor.Height:F3}");
                controller.ReturnToTitle();
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Title && !controller.courseView.IsPrepared, "Cleanup after completed game");
                Finish(0);
            }
        }
        catch (Exception error) { Debug.LogException(error); Finish(1); }
    }
    static void Check(bool condition, string reason) { if (!condition) throw new Exception(reason); }
    static void Finish(int code) { SessionState.EraseBool(Key); EditorApplication.update -= Tick; EditorApplication.Exit(code); }
}
