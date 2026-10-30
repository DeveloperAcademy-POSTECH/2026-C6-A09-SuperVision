using System;
using System.Diagnostics;
using SuperVision.CourseStart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Batch-mode smoke test: run the real coroutine in Play mode and measure elapsed wall time.
[InitializeOnLoad]
public static class MockCoursePlayChecks
{
    static MockCourseStart course;
    static Stopwatch watch;
    static int stage;
    const string RunningKey = "SuperVision.MockCoursePlayChecks.running";
    static MockCoursePlayChecks()
    {
        if (SessionState.GetBool(RunningKey, false))
        {
            stage = 0; watch = Stopwatch.StartNew(); EditorApplication.update += Tick;
        }
    }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Mock Course Start").AddComponent<MockCourseStart>();
        SessionState.SetBool(RunningKey, true);
        stage = 0; watch = Stopwatch.StartNew();
        EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }
    static void Tick()
    {
        try
        {
            if (watch.Elapsed.TotalSeconds > 30) throw new Exception("Timed out at stage " + stage);
            if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;
            if (stage == 0)
            {
                course = UnityEngine.Object.FindFirstObjectByType<MockCourseStart>();
                if (course == null) return;
                course.SelectMock();
                if (course.CurrentPhase != MockCourseStart.Phase.Ready) throw new Exception("Mock selection failed");
                course.Begin(); stage = 1;
            }
            else if (stage == 1 && course.CurrentPhase == MockCourseStart.Phase.Error) throw new Exception(course.Message);
            else if (stage == 1 && course.CurrentPhase == MockCourseStart.Phase.Countdown)
            {
                if (course.HoldCount != 5 || course.Countdown != 3) throw new Exception("Invalid ready state");
                watch.Restart(); stage = 2;
            }
            else if (stage == 2 && course.CurrentPhase == MockCourseStart.Phase.Playing)
            {
                double seconds = watch.Elapsed.TotalSeconds;
                if (seconds < 2.9 || seconds > 6) throw new Exception("Countdown duration: " + seconds);
                var hold = GameObject.Find("Mock hold 1").GetComponent<MockHold>();
                course.Touch(hold);
                if (course.Touched != 1) throw new Exception("Hold did not respond after start");
                course.ResetPreview();
                if (course.CurrentPhase != MockCourseStart.Phase.Choose || course.Touched != 0) throw new Exception("Reset failed");
                Debug.Log("MOCK_COURSE_PLAY_CHECKS_PASSED countdown_seconds=" + seconds.ToString("F2"));
                SessionState.EraseBool(RunningKey); EditorApplication.update -= Tick;
                EditorApplication.Exit(0);
            }
        }
        catch (Exception e)
        {
            Debug.LogError("MOCK_COURSE_PLAY_CHECKS_FAILED " + e);
            SessionState.EraseBool(RunningKey); EditorApplication.update -= Tick;
            EditorApplication.Exit(1);
        }
    }
}
