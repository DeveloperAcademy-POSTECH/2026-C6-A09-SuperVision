using System;
using System.Diagnostics;
using System.IO;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Uses the real controller, course, motor and XROrigin. Platform interruption is
// controlled here; an actual OS Home round trip is a separate Simulator check.
[InitializeOnLoad]
public static class SystemResumeChecks
{
    const string Key = "DYNO.SystemResumeChecks";
    static DevelopmentCourseController controller;
    static XROrigin origin;
    static ExperimentalClimbRun run;
    static ClimbCourseReplay replay;
    static Stopwatch timeout;
    static int stage, generation, session, count, waitingFrames;
    static double replayTime;
    static float remaining, height;
    static Vector3 worldHold, anchor;
    static Quaternion heading;
    static string originalPersonalizedSetting;
    static bool changedPersonalizedSetting, acknowledged;
    static SystemResumeChecks() { if (SessionState.GetBool(Key, false)) Attach(); }
    static void Attach() { stage=0; timeout=Stopwatch.StartNew(); EditorApplication.update+=Tick; }
    public static void Run()
    {
        GeneratedCourseChecks.Verify();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rig=new GameObject("Resume test origin");
        var offset=new GameObject("Camera Offset");offset.transform.SetParent(rig.transform,false);
        var camera=new GameObject("Resume test camera").AddComponent<Camera>();
        camera.tag="MainCamera";camera.transform.SetParent(offset.transform,false);camera.gameObject.AddComponent<AudioListener>();
        var xr=rig.AddComponent<XROrigin>();xr.Camera=camera;xr.CameraFloorOffsetObject=offset;
        camera.transform.position=new Vector3(1,1.5f,-2);camera.transform.rotation=Quaternion.Euler(0,25,0);
        var root=new GameObject("Resume test course");var view=root.AddComponent<PlaceholderCourseView>();
        view.material=AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        view.holdPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");GloveEditorAssets.Configure(view);
        var flow=root.AddComponent<DevelopmentCourseController>();flow.courseView=view;
        var repo=Directory.GetParent(Application.dataPath).Parent.FullName;
        flow.syntheticInput=new TextAsset(File.ReadAllText(Path.Combine(repo,"Docs/ReachWorkspaceExamples/bilateral/workspace.json")));
        SessionState.SetBool(Key,true);Attach();EditorApplication.isPlaying=true;
    }
    static void Tick()
    {
        try {
            if(timeout.Elapsed.TotalSeconds>240)throw new Exception("Resume test timed out at "+stage);
            if(!EditorApplication.isPlaying)return;
            if(stage==0) {
                controller=UnityEngine.Object.FindFirstObjectByType<DevelopmentCourseController>();
                origin=UnityEngine.Object.FindFirstObjectByType<XROrigin>();
                if(controller==null||origin==null)return;
                var repo=Directory.GetParent(Application.dataPath).Parent.FullName;
                controller.syntheticInput=new TextAsset(File.ReadAllText(Path.Combine(repo,"Docs/ReachWorkspaceExamples/bilateral/workspace.json")));
                bool ordinary=!PersonalizedExperiment.Enabled;
                controller.HandleCommand(1);
                if(ordinary) {
                    originalPersonalizedSetting=Environment.GetEnvironmentVariable("DYNO_PERSONALIZED");
                    Environment.SetEnvironmentVariable("DYNO_PERSONALIZED","1");
                    changedPersonalizedSetting=true;
                }
                stage=1;
            } else if(stage==1) {
                Check(controller.CurrentPhase!=DevelopmentCourseController.Phase.Error,"Course preparation");
                if(controller.CurrentPhase!=DevelopmentCourseController.Phase.Playing)return;
                // A late mode update must not replace the captured ordinary fixture.
                RestorePersonalizedSetting();
                run=controller.courseView.ClimbRun;
                Check(run.Layout is PersonalizedCourse,"Direct game always uses generated placement");
                var plan=(PersonalizedCourse)run.Layout;
                Check(Mathf.Abs(plan.GoalHeight-10.584f)<.00001f,"Direct game defaults to the long course");
                Check(Array.IndexOf(new[]{1,7,42,73,97},plan.Seed)>=0,"Direct game selects one of the five patterns");
                replay=new ClimbCourseReplay(run);replayTime=Time.realtimeSinceStartupAsDouble;stage=2;
            } else if(stage==2) {
                double now=Time.realtimeSinceStartupAsDouble;replay.Tick((float)(now-replayTime),now);replayTime=now;
                if(run.UsedHoldCount<1||run.Motor.Height<.05f)return;
                session=controller.RetainedSessionID;count=run.UsedHoldCount;height=run.Motor.Height;remaining=controller.RemainingSeconds;
                worldHold=run.Holds[0].transform.position;anchor=Camera.main.transform.position;
                heading=Quaternion.LookRotation(Vector3.ProjectOnPlane(Camera.main.transform.forward,Vector3.up));
                generation=1;controller.ObserveSystemInterruption(false,generation);
                Check(controller.SystemSuspended&&run.IsPaused,"System exit suspends the existing game");
                controller.AdvanceSession(60);
                Check(controller.RemainingSeconds==remaining&&run.UsedHoldCount==count&&run.Motor.Height==height,"Time and actual earned progress freeze");
                controller.Resume();Check(controller.SystemSuspended,"Ordinary resume cannot bypass space readiness");
                origin.transform.SetPositionAndRotation(new Vector3(9,3,-7),Quaternion.Euler(0,100,0));
                controller.PlacementSampleOverride=()=>default;controller.HandleCommand(11);waitingFrames=0;stage=3;
            } else if(stage==3) {
                Check(!controller.SystemResumeReady,"Invalid tracking cannot prepare resume");
                if(++waitingFrames<4)return;
                controller.PlacementSampleOverride=null;stage=4;
            } else if(stage==4&&controller.SystemResumeReady) {
                Check(controller.RetainedSessionID==session&&controller.courseView.ClimbRun==run,"Course identity survives re-entry");
                Check(Vector3.Distance(Camera.main.transform.position,anchor)<.001f,"XR origin aligns once to the saved gameplay head position");
                Check(Quaternion.Angle(Quaternion.LookRotation(Vector3.ProjectOnPlane(Camera.main.transform.forward,Vector3.up)),heading)<.01f,"Saved heading restored");
                Check(run.Holds[0].transform.position==worldHold,"World and holds are retained, not regenerated");
                controller.ObserveSystemInterruption(true,++generation);
                controller.Resume();Check(controller.SystemSuspended&&!controller.SystemResumeReady,"A repeated exit rejects stale readiness");
                controller.HandleCommand(11);stage=5;
            } else if(stage==5&&controller.SystemResumeReady) {
                controller.Resume();
                Check(!controller.SystemSuspended&&!run.IsPaused&&controller.CurrentPhase==DevelopmentCourseController.Phase.Playing,"Prepared resume continues playing");
                Check(controller.RemainingSeconds==remaining&&run.UsedHoldCount==count&&run.Motor.Height==height,"Resume preserves timer and progress exactly");
                controller.EndSession(2);controller.AdvanceSession(1.3f);
                Check(controller.CurrentPhase==DevelopmentCourseController.Phase.Results,"Result setup");
                controller.ObserveSystemInterruption(false,++generation);controller.HandleCommand(11);stage=6;
            } else if(stage==6&&controller.SystemResumeReady) {
                controller.Resume();Check(!controller.SystemSuspended&&controller.CurrentPhase==DevelopmentCourseController.Phase.Results&&controller.EndReason==2,"Results reopen without starting gameplay");
                // A measurement started after a system exit discards the kept game through native recovery.
                int mask=Camera.main.cullingMask;
                controller.ObserveSystemInterruption(false,++generation);
                Check(controller.SystemSuspended&&Camera.main.cullingMask==0,"A kept game hides all rendering");
                acknowledged=false;controller.RequestReturnToTitle(()=>acknowledged=true,true);
                Check(controller.CurrentPhase==DevelopmentCourseController.Phase.Title&&controller.RetainedSessionID==0&&!controller.SystemSuspended,"Recovery cleanup clears retained state without the exit sequence");
                Check(Camera.main.cullingMask==mask,"Recovery cleanup shows rendering again at once");
                stage=7;
            } else if(stage==7&&acknowledged) {
                controller.Begin();controller.ObserveSystemInterruption(false,++generation);
                Check(controller.CurrentPhase==DevelopmentCourseController.Phase.Title,"Interrupted preparation uses the existing safe title fallback");
                Debug.Log("SYSTEM_RESUME_CHECKS_PASSED session="+session+" completed="+count+" height="+height+" personalized="+PersonalizedExperiment.Enabled);
                Finish(0);
            }
        } catch(Exception error) {Debug.LogException(error);Finish(1);}
    }
    static void Check(bool value,string reason){if(!value)throw new Exception(reason);}
    static void RestorePersonalizedSetting(){if(!changedPersonalizedSetting)return;Environment.SetEnvironmentVariable("DYNO_PERSONALIZED",originalPersonalizedSetting);changedPersonalizedSetting=false;}
    static void Finish(int code){RestorePersonalizedSetting();EditorApplication.update-=Tick;SessionState.EraseBool(Key);EditorApplication.isPlaying=false;EditorApplication.Exit(code);}
}
