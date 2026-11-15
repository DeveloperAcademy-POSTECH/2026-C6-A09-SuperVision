using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using SuperVision.ReachAmplification;
using SuperVision.VirtualGloves;

// Editor flow/identity check. Native preference and Release gating are checked separately in Swift.
[InitializeOnLoad]
public static class TitleAmplificationChecks
{
    const string Key = "DYNO.TitleAmplification.Check";
    static DevelopmentCourseController controller;
    static int stage;
    static double deadline;
    static ReachAmplificationLink previous;
    static TitleAmplificationChecks()
    {
        if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick;
    }
    public static void Run()
    {
        Environment.SetEnvironmentVariable("DYNO_DISABLE_AMPLIFICATION", "1");
        UnityEditor.Build.Profile.BuildProfile.SetActiveBuildProfile(null);
        EditorBuildSettings.scenes = ForestEnvironmentSceneSetup.MainAndForestScenes;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Option check camera").AddComponent<Camera>();
        camera.tag = "MainCamera";
        camera.transform.SetPositionAndRotation(new Vector3(1, 1.4f, -2), Quaternion.Euler(0,25,0));
        camera.gameObject.AddComponent<AudioListener>();
        camera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        var root = new GameObject("Option flow");
        var view = root.AddComponent<PlaceholderCourseView>();
        view.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        view.holdPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        GloveEditorAssets.Configure(view);
        root.AddComponent<DevelopmentCourseController>().courseView = view;
        SessionState.SetBool(Key, true);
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
                controller.HandleCommand(1); deadline = now + 220;
            }
            if (now > deadline || controller.CurrentPhase == DevelopmentCourseController.Phase.Error)
                throw new Exception("Option flow failed: " + controller.CurrentPhase + " stage=" + stage);
            var view = controller.courseView;
            if (controller.EntrySequence?.CurrentStage == DioramaEntrySequence.Stage.WaitingForTouch)
            {
                var point = view.ClimbRun.transform.InverseTransformPoint(controller.EntrySequence.TouchPoint);
                var hand = new ClimbHandFrame { tracked = true, wrist = point, contact = point, sourceTime = now, measurementPalm = point, measurementPalmKnown = true };
                view.ClimbRun.SetSimulatedHands(hand, default);
            }
            if (controller.CurrentPhase != DevelopmentCourseController.Phase.Playing) return;
            var amp = view.Amplification;
            Check(amp != null, "Real course link exists");
            if (stage < 2)
            {
                Check(!amp.RequestedEnabled && !amp.Effective, "Title off survives entry/restart");
                Check(amp.transform.Find("Reach amplification debug") == null, "No amplification text or dot");
                Set(amp, "<Active>k__BackingField", true);
                Set(amp, "<PareticHand>k__BackingField", 0);
                Set(amp, "paused", false);
                Set(amp, "<WorldOffset>k__BackingField", Vector3.right * .2f);
                Check(amp.ContactOffset(0) == Vector3.zero && amp.ContactOffset(1) == Vector3.zero,
                    "A loaded boundary and stale offset cannot move either contact");
                var raw = new GlovePose(); raw.Reset(true, now);
                var mapped = new GlovePose();
                for (int j=0; j<GlovePose.JointCount; j++) raw.SetJoint(j,new Pose(new Vector3(j*.01f,1,.5f),Quaternion.identity));
                for (int hand=0; hand<2; hand++)
                {
                    amp.Map(hand,raw,mapped);
                    for (int j=0; j<GlovePose.JointCount; j++)
                    {
                        Check(raw.TryGetJoint(j,out var a) && mapped.TryGetJoint(j,out var b) && a.position==b.position && a.rotation==b.rotation,
                            "Both glove skeletons remain 1:1");
                    }
                }
                controller.Pause();
                if (stage == 0)
                {
                    var run = view.ClimbRun;
                    var entry = controller.EntrySequence;
                    Check(run.Rope == null, "Initial checkpoint is before rope checkpoints");
                    run.MovingRoot.localPosition = Vector3.up;
                    controller.HandleCommand(14);
                    Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Playing &&
                        view.ClimbRun == run && controller.EntrySequence == entry &&
                        run.MovingRoot.localPosition == Vector3.zero && run.Motor.Height == 0,
                        "Initial checkpoint resumes the same course at its start without replaying diorama");
                    controller.Pause();
                }
                Check(amp.SetRequestedEnabled(true) && !amp.RequestedEnabled, "Pause setting cannot override title off");
                if (stage == 0)
                {
                    previous = amp; controller.HandleCommand(6); stage = 1;
                    Debug.Log("TITLE_AMP_RESTART_REQUESTED");
                }
                else
                {
                    Check(amp != previous, "Restart recreated link");
                    controller.ReturnToTitle();
                    Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Title, "Return to title");
                    Environment.SetEnvironmentVariable("DYNO_DISABLE_AMPLIFICATION", "0");
                    controller.HandleCommand(1); stage = 2;
                }
            }
            else
            {
                Check(amp.RequestedEnabled, "Turning off title override restores default");
                Check(amp.transform.Find("Reach amplification debug") != null, "Enabled debug presentation restored");
                Set(amp,"<Active>k__BackingField",true); Set(amp,"<PareticHand>k__BackingField",0);
                Set(amp,"paused",false); Set(amp,"<WorldOffset>k__BackingField",Vector3.right*.2f);
                Check(amp.ContactOffset(0)==Vector3.right*.2f && amp.ContactOffset(1)==Vector3.zero,"Enabled contact mapping restored");
                controller.ReturnToTitle();
                Debug.Log("TITLE_AMPLIFICATION_CHECKS_PASSED entry/restart/title/re-enable/both-gloves/contact/debug/paused-override");
                Finish(0);
            }
        }
        catch (Exception error) { Debug.LogException(error); Finish(1); }
    }
    static void Set(object target,string field,object value) => target.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(target,value);
    static void Check(bool condition,string message) { if(!condition) throw new Exception(message); }
    static void Finish(int code)
    {
        Environment.SetEnvironmentVariable("DYNO_DISABLE_AMPLIFICATION",null);
        SessionState.EraseBool(Key); EditorApplication.update -= Tick; EditorApplication.Exit(code);
    }
}
