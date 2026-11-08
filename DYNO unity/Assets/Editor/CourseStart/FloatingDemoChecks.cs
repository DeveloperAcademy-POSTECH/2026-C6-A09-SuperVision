using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using SuperVision.VirtualGloves;
using UnityEngine.XR.Hands;

[InitializeOnLoad]
public static class FloatingDemoChecks
{
    const string Key = "DYNO.FloatingDemo.Check";
    static DevelopmentCourseController controller;
    static ClimbCourseReplay replay;
    static int command = 12;
    static double deadline, previous, diagnostic;
    static FloatingDemoChecks()
    {
        if (SessionState.GetBool(Key,false)) EditorApplication.update += Tick;
    }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var camera = new GameObject("Replay camera").AddComponent<Camera>();
        camera.gameObject.AddComponent<AudioListener>();
        camera.tag = "MainCamera";
        camera.transform.position = Vector3.up * 1.4f;
        var root = new GameObject("Demo");
        var view = root.AddComponent<PlaceholderCourseView>();
        view.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        view.holdPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        GloveEditorAssets.Configure(view);
        root.AddComponent<DevelopmentCourseController>().courseView = view;
        SessionState.SetBool(Key,true);
        EditorApplication.isPlaying = true;
    }
    static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (controller == null)
            {
                controller = UnityEngine.Object.FindFirstObjectByType<DevelopmentCourseController>();
                if (controller == null) return;
                controller.HandleCommand(command);
                deadline = now+160;
            }
            if (now > deadline || controller.CurrentPhase == DevelopmentCourseController.Phase.Error)
                throw new Exception($"Course {command}, phase {controller.CurrentPhase}, hold {replay?.Target}");
            var view = controller.courseView;
            if (controller.CurrentPhase == DevelopmentCourseController.Phase.Playing)
            {
                if (replay == null)
                {
                    if (view.ClimbRun.Count != 10 || view.Backdrop.SummitHold == null ||
                        view.Backdrop.IsVisible != (command == 12) ||
                        (view.Backdrop.GetComponentInChildren<SummitEdgeView>() != null) != (command == 13))
                        throw new Exception("Unexpected demo geometry");
                    var mount = view.Backdrop.SummitHold;
                    var bounds = mount.GetComponent<OrientedHoldContact>().LocalBounds;
                    var top = view.Backdrop.transform.InverseTransformPoint(mount.transform.TransformPoint(bounds.max));
                    var front = view.Backdrop.transform.InverseTransformPoint(mount.FrontPoint(.5f));
                    if (top.y >= view.Backdrop.SummitHeight || front.z >= FloatingDemoCourse.Depth ||
                        Mathf.Abs(top.z - FloatingDemoCourse.Depth - view.cliffStyle.mountOverlap) > .001f)
                        throw new Exception("Summit hold must sit below the lip, with its back on the approach wall");
                    VerifyHandPresentation(view);
                    var run = view.ClimbRun;
                    replay = new ClimbCourseReplay(run, hand => run.transform.InverseTransformPoint(
                        view.Backdrop.SummitHold.FrontPoint(hand == 0 ? .2f : .8f)), firstHold: 0);
                    previous = now;
                }
                if (now > diagnostic)
                {
                    diagnostic = now+8;
                    var run = view.ClimbRun;
                    var summit = run.AvailableSummit;
                    Debug.Log($"DEMO_STEP t={replay.Target} height={run.Motor.Height} goal={run.Motor.Completed} summit={summit?.Phase} grips={summit?.Grips.Held(0)}/{summit?.Grips.Held(1)} hand={replay.HandPosition(0)} dist={summit?.Distance(0,replay.HandPosition(0))}");
                }
                replay.Tick((float)(now-previous),now);
                previous = now;
            }
            if (controller.CurrentPhase != DevelopmentCourseController.Phase.Results) return;
            if (!view.ClimbRun.IsCompleted || view.ClimbRun.Summit?.Completed != true || replay.Acquired != 10)
                throw new Exception("Incomplete replay");
            Debug.Log($"FLOATING_DEMO_LANDED mode={command} height={view.ClimbRun.Motor.Height}");
            if (command == 12)
            {
                command = 13;
                replay = null;
                controller.HandleCommand(command);
                deadline = now+160;
            }
            else Finish(0);
        }
        catch (Exception e) { Debug.LogException(e); Finish(1); }
    }
    static void VerifyHandPresentation(PlaceholderCourseView view)
    {
        var partial = new GlovePose();
        partial.Reset(true,Time.realtimeSinceStartupAsDouble);
        partial.SetJoint(XRHandJointID.Wrist.ToIndex(),Pose.identity);
        partial.SetJoint(XRHandJointID.MiddleDistal.ToIndex(),new Pose(Vector3.forward*.1f,Quaternion.identity));
        for (int h = 0; h < 2; h++) view.Gloves.SubmitSimulatedPose(h,partial);
        if (!view.Gloves.IsVisible(0) || !view.Gloves.IsVisible(1))
            throw new Exception("Fresh touch anchors must show both gloves even with missing finger joints");
        partial.Reset(false,Time.realtimeSinceStartupAsDouble);
        view.Gloves.SubmitSimulatedPose(0,partial);
        if (view.Gloves.IsVisible(0) || !view.Gloves.IsVisible(1))
            throw new Exception("Losing one hand must hide only its own glove");
        Debug.Log("DEMO_HAND_VISIBILITY_PASS " + view.Demo);
    }
    static void Finish(int code)
    {
        SessionState.EraseBool(Key);
        EditorApplication.update -= Tick;
        EditorApplication.Exit(code);
    }
}
