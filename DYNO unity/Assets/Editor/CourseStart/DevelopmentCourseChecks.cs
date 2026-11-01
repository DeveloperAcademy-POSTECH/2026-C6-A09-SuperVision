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
    static float frozenHeight, frozenTime;
    static bool pauseChecked;
    static bool titleAcknowledged;
    static int titleRequestFrame;
    static GameObject removedCourse;
    static SuperVision.ExperimentalClimb.ExperimentalClimbRun removedRun;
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
        GloveEditorAssets.Configure(view);
        root.AddComponent<DevelopmentCourseController>().courseView = view;
        SessionState.SetBool(Key, true); Attach(); EditorApplication.isPlaying = true;
    }
    static void Tick()
    {
        try
        {
            if (timeout.Elapsed.TotalSeconds > 240) throw new Exception("Timeout at stage " + stage + " hold=" + replay?.Target);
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
                VirtualGloveChecks.Verify(controller.courseView);
                controller.ReturnToTitle(); stage = 3;
            }
            else if (stage == 3)
            {
                Check(Camera.main.backgroundColor == Color.magenta && controller.CurrentPhase == DevelopmentCourseController.Phase.Title && !controller.courseView.IsPrepared, "Cancel/reset");
                Check(UnityEngine.Object.FindObjectsByType<SuperVision.VirtualGloves.VirtualGloveRig>(FindObjectsSortMode.None).Length == 0, "Title disposes gloves");
                controller.Begin(); stage = 4;
            }
            else if (stage == 4 && controller.CurrentPhase == DevelopmentCourseController.Phase.Countdown)
            { Check(UnityEngine.Object.FindObjectsByType<SuperVision.VirtualGloves.VirtualGloveRig>(FindObjectsSortMode.None).Length == 2, "Restart recreates exactly two gloves"); countdown = Stopwatch.StartNew(); stage = 5; }
            else if (stage == 5 && controller.CurrentPhase == DevelopmentCourseController.Phase.Playing)
            {
                Check(countdown.Elapsed.TotalSeconds >= 3.5 && countdown.Elapsed.TotalSeconds < 6, "Realtime countdown");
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
                if (!pauseChecked && controller.courseView.ClimbRun.Motor.Height > .10f)
                {
                    var activeRun = controller.courseView.ClimbRun;
                    int ownerBeforeRepeat = activeRun.Motor.Owner;
                    int heldBeforeRepeat = activeRun.Motor.Grips.Held(ownerBeforeRepeat);
                    activeRun.SetPaused(false);
                    Check(activeRun.Motor.Owner == ownerBeforeRepeat && activeRun.Motor.Grips.Held(ownerBeforeRepeat) == heldBeforeRepeat,
                        "Repeated playing state does not reset active grip");
                    pauseChecked = true;
                    frozenHeight = controller.courseView.ClimbRun.Motor.Height; frozenTime = controller.RemainingSeconds;
                    controller.HandleCommand(4); controller.AdvanceSession(10);
                    Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Paused, "Pause command accepted");
                    controller.courseView.ClimbRun.SetSimulatedHands(new SuperVision.ExperimentalClimb.ClimbHandFrame {
                        tracked = true, wrist = Vector3.one * 5, contact = Vector3.one * 5,
                        sourceTime = Time.realtimeSinceStartupAsDouble }, default);
                    replayTime = Time.realtimeSinceStartupAsDouble; stage = 8; return;
                }
                double now = Time.realtimeSinceStartupAsDouble;
                replay.Tick((float)(now - replayTime), now); replayTime = now;
                var run = controller.courseView.ClimbRun;
                Check(controller.CurrentPhase != DevelopmentCourseController.Phase.Paused, "Replay must not lose tracking");
                if (!run.Motor.Completed) return;
                Check(replay.Acquired == 31, "Traverse a starting hold and all thirty climbing holds");
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Ending && controller.EndReason == 3 && controller.SimulatedEnd, "Full course enters ending with replay provenance");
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
                stage = 13;
            }
            else if (stage == 8)
            {
                Check(controller.RemainingSeconds == frozenTime && controller.courseView.ClimbRun.Motor.Height == frozenHeight,
                    "Pause freezes both clock and climbing while input changes");
                if (Time.realtimeSinceStartupAsDouble - replayTime < .5) return;
                controller.HandleCommand(3);
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Playing, "Resume command accepted");
                controller.HandleCommand(6);
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Playing, "Restart ignored during playing");
                controller.courseView.ClimbRun.SetSimulatedHands(default, default);
                replayTime = Time.realtimeSinceStartupAsDouble; stage = 9;
            }
            else if (stage == 9)
            {
                Check(controller.courseView.ClimbRun.Motor.Height == frozenHeight, "Resume cannot reward stale paused input");
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Playing && !controller.courseView.ClimbRun.IsPaused,
                    "Missing both hands must not automatically pause the game");
                if (Time.realtimeSinceStartupAsDouble - replayTime < 1.5) return;
                Check(controller.RemainingSeconds < frozenTime - 1, "Clock continues while hands are missing");
                controller.HandleCommand(4); controller.HandleCommand(6); stage = 10;
            }
            else if ((stage == 10 || stage == 11 || stage == 12 || stage == 14) && controller.CurrentPhase == DevelopmentCourseController.Phase.Playing)
            {
                var run = controller.courseView.ClimbRun;
                Check(controller.RemainingSeconds > 179 && run.Motor.Height == 0 && run.UsedHoldCount == 0 && !run.UsedSimulatedInput,
                    "Restart resets time, height, used holds and simulated input");
                if (stage == 10)
                {
                    controller.HandleCommand(4); controller.HandleCommand(5);
                    Check(controller.EndReason == 1 && controller.CurrentPhase == DevelopmentCourseController.Phase.Ending, "Quit from pause");
                    controller.EndSession(3);
                    Check(controller.EndReason == 1, "First terminal reason is preserved");
                    controller.AdvanceSession(1.3f);
                    Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Results, "Quit results");
                    controller.HandleCommand(6); stage = 11;
                }
                else if (stage == 11)
                {
                    controller.AdvanceSession(181);
                    Check(controller.RemainingSeconds == 0 && controller.EndReason == 2 && run.IsPaused, "Timeout stops climbing");
                    controller.AdvanceSession(1.3f);
                    Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Results, "Timeout results");
                    controller.HandleCommand(6); stage = 12;
                }
                else if (stage == 12)
                {
                    replay = new ClimbCourseReplay(run); replayTime = Time.realtimeSinceStartupAsDouble; stage = 7;
                }
                else
                {
                    controller.EndSession(1); controller.AdvanceSession(1.3f);
                    Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Results, "Return request starts from results");
                    removedRun = run; removedCourse = run.gameObject;
                    titleRequestFrame = Time.frameCount;
                    controller.RequestReturnToTitle(() => {
                        Check(Time.frameCount > titleRequestFrame && removedCourse == null && removedRun == null,
                            "Ack waits for content and ClimbRun deferred destruction");
                        titleAcknowledged = true;
                    });
                    Check(!titleAcknowledged && removedCourse != null && removedRun != null,
                        "Return request cannot acknowledge synchronously");
                    stage = 15;
                }
            }
            else if (stage == 15 && titleAcknowledged)
            {
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Title && !controller.courseView.IsPrepared,
                    "Acknowledged title command clears course after repeated restart");
                Debug.Log("CLIMB_TITLE_ACK_CHECK_PASSED content/ClimbRun/deferred-destroy");
                Debug.Log("CLIMB_UI_INTEGRATION_CHECKS_PASSED pause/resume/restart/quit/timeout/full-course/results/title"); Finish(0);
            }
            else if (stage == 13 && controller.CurrentPhase == DevelopmentCourseController.Phase.Results)
            {
                Check(controller.courseView.ClimbRun.UsedHoldCount == 31 && controller.courseView.ClimbRun.Count == 32,
                    "Results report distinct pulled holds, not dwell completions");
                controller.HandleCommand(6); stage = 14;
            }
        }
        catch (Exception error) { Debug.LogException(error); Finish(1); }
    }
    static void Check(bool condition, string reason) { if (!condition) throw new Exception(reason); }
    static void Finish(int code) { SessionState.EraseBool(Key); EditorApplication.update -= Tick; EditorApplication.Exit(code); }
}
