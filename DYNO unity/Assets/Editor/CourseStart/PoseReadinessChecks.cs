#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using SuperVision.CourseStart;

// Synthetic XR device events through the real Input System/TrackedPoseDriver, not direct head Transform injection.
[InitializeOnLoad]
public static class PoseReadinessChecks
{
    const string Key="DYNO.PoseReadinessChecks";
    static int assertions,stage,frames,lastFrame=-1;
    static InputSettings.BackgroundBehavior previousBackground;
    static InputSettings.EditorInputBehaviorInPlayMode previousEditorInput;
    static double deadline,nextTick;
    static double gapUntil;
    static bool injectedGap,checkedGap;
    static XRHMD hmd;
    static CoursePoseReadiness driver;
    static TrackedPoseDriver poseDriver;
    static DevelopmentCourseController controller;
    static Vector3 committed;
    static CourseHeadSample committedSample;
    static PoseReadinessChecks(){if(SessionState.GetBool(Key,false))Attach();}
    static void Attach(){deadline=EditorApplication.timeSinceStartup+75;EditorApplication.update+=Tick;}
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        SessionState.SetBool(Key,true);Attach();EditorApplication.isPlaying=true;
    }
    static void Check(bool condition,string message){assertions++;if(!condition)throw new Exception(message);}
    static void PoseEvent(Vector3 position,Quaternion rotation)
    {
        InputSystem.QueueDeltaStateEvent(hmd.centerEyePosition,position);
        InputSystem.QueueDeltaStateEvent(hmd.centerEyeRotation,rotation);
        InputSystem.Update();
    }
    static bool Ready()=>driver.TryGetPlacementPose(out _,out _);
    static void SetupAndCheckInput()
    {
        previousBackground=InputSystem.settings.backgroundBehavior;previousEditorInput=InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        hmd=InputSystem.AddDevice<XRHMD>("PoseReadinessHMD");
        InputSystem.QueueDeltaStateEvent(hmd.trackingState,3);
        PoseEvent(new Vector3(1,1.2f,-2),Quaternion.identity);
        var rig=new GameObject("Input event test origin");
        var head=new GameObject("Input event test camera");head.SetActive(false);
        head.tag="MainCamera";head.transform.SetParent(rig.transform,false);head.AddComponent<Camera>();head.AddComponent<AudioListener>();
        poseDriver=head.AddComponent<TrackedPoseDriver>();driver=head.AddComponent<CoursePoseReadiness>();
        driver.SpaceReadyOverride=()=>true;driver.OriginReadyOverride=()=>true;
        poseDriver.positionInput=new InputActionProperty(new InputAction("Position",InputActionType.Value,hmd.centerEyePosition.path,expectedControlType:"Vector3"));
        poseDriver.rotationInput=new InputActionProperty(new InputAction("Rotation",InputActionType.Value,hmd.centerEyeRotation.path,expectedControlType:"Quaternion"));
        poseDriver.trackingStateInput=new InputActionProperty(new InputAction("Tracking",InputActionType.Value,hmd.trackingState.path,expectedControlType:"Integer"));
        head.SetActive(true);driver.BeginPlacementVisit();InputSystem.Update();
        Check(hmd.trackingState.ReadValue()==3,"Baseline device must actually report valid position and rotation");
        Check((driver.transform.localPosition-new Vector3(1,1.2f,-2)).sqrMagnitude<1e-8f,"Baseline camera must contain the cached device pose");
        var legacy=CourseHeadSample.Read();
        Check(new CoursePlacementGate().Observe(legacy,out _),"Baseline gate must demonstrate acceptance of cached tracked camera");
        Check(!Ready(),"Applying cached device state without a new pose event must not be ready");
        Debug.Log("POSE_BASELINE_REPRODUCED: legacy gate accepts cached tracked camera; new event evidence absent");
        InputSystem.QueueDeltaStateEvent(hmd.trackingState,3);InputSystem.Update();
        Check(!Ready(),"Tracking-only event is not a fresh position/rotation event");
        InputSystem.QueueDeltaStateEvent(hmd.centerEyePosition,new Vector3(1,1.2f,-2));InputSystem.Update();
        Check(!Ready(),"Position without a new rotation must wait");
        InputSystem.QueueDeltaStateEvent(hmd.centerEyeRotation,Quaternion.identity);InputSystem.Update();
        Check(Ready(),"Same-value stationary pose events must be accepted: "+JsonUtility.ToJson(driver.CaptureEvidence())+" pos="+driver.transform.localPosition+" action="+poseDriver.positionInput.action.ReadValue<Vector3>());
        driver.BeginPlacementVisit();InputSystem.Update();
        Check(!Ready(),"Restart must not reuse previous visit's applied pose");
        PoseEvent(Vector3.zero,Quaternion.identity);Check(Ready(),"Valid zero position must be accepted");
        var parent=driver.transform.parent;parent.position=Vector3.up*.6f;
        Check(!Ready(),"Parent offset change must invalidate an already applied pose");
        PoseEvent(Vector3.zero,Quaternion.identity);Check(Ready(),"Pose applied after offset change must recover");
        driver.TryGetPlacementPose(out var pose,out _);
        Check((pose.position-parent.position).sqrMagnitude<1e-8f,"Applied world snapshot must include current origin offset");
        driver.SpaceReadyOverride=()=>false;Check(!Ready(),"Closed space must invalidate readiness");
        driver.SpaceReadyOverride=()=>true;Check(!Ready(),"Reopened space must not reuse old pose");
        PoseEvent(Vector3.zero,Quaternion.identity);Check(Ready(),"Reopened space must accept new pose");
        InputSystem.QueueDeltaStateEvent(hmd.trackingState,0);InputSystem.Update();Check(!Ready(),"Tracking loss must invalidate readiness");
        InputSystem.QueueDeltaStateEvent(hmd.trackingState,3);InputSystem.Update();Check(!Ready(),"Tracking recovery alone must not reuse old pose");
        PoseEvent(new Vector3(1,1.2f,-2),Quaternion.identity);Check(Ready(),"New pose after tracking recovery must be accepted");
        driver.OriginReadyOverride=()=>false;Check(!Ready(),"Unresolved platform origin must block placement");
        driver.OriginReadyOverride=()=>true;
        Check(!Ready(),"Restoring origin readiness must still require new input");
        PoseEvent(new Vector3(1,1.2f,-2),Quaternion.identity);Check(Ready(),"New pose after origin readiness must recover");
        InputSystem.QueueDeltaStateEvent(hmd.centerEyePosition,Vector3.up,Time.realtimeSinceStartupAsDouble-1);
        InputSystem.QueueDeltaStateEvent(hmd.centerEyeRotation,Quaternion.identity,Time.realtimeSinceStartupAsDouble-1);
        InputSystem.Update();Check(!Ready(),"An old event received now must not count as a fresh pose");
        PoseEvent(new Vector3(1,1.2f,-2),Quaternion.identity);Check(Ready(),"Current pose must recover from an old queued event");
        var other=InputSystem.AddDevice<XRHMD>("OtherPoseHMD");
        var normalRotation=poseDriver.rotationInput;
        var mixedAction=new InputAction("Mixed rotation",InputActionType.Value,other.centerEyeRotation.path,expectedControlType:"Quaternion");
        poseDriver.rotationInput=new InputActionProperty(mixedAction);
        InputSystem.QueueDeltaStateEvent(other.centerEyeRotation,Quaternion.Euler(0,30,0));
        PoseEvent(new Vector3(1,1.2f,-2),Quaternion.identity);Check(!Ready(),"Position and rotation from different devices must be rejected");
        poseDriver.rotationInput=normalRotation;mixedAction.Dispose();InputSystem.RemoveDevice(other);
        PoseEvent(new Vector3(1,1.2f,-2),Quaternion.identity);Check(Ready(),"Matching input source must recover");
        // Device evidence: visionOS supplies isTracked and poses, but no trackingState feature.
        // A resolved default-zero trackingState action freezes the package camera even as raw poses update.
        InputSystem.QueueDeltaStateEvent(hmd.isTracked,(byte)1);
        InputSystem.QueueDeltaStateEvent(hmd.trackingState,0);
        var expected=new Vector3(2,1.4f,-1);var expectedRotation=Quaternion.Euler(0,25,0);
        PoseEvent(expected,expectedRotation);
        Check((poseDriver.positionInput.action.ReadValue<Vector3>()-expected).sqrMagnitude<1e-8f,"Raw input must update while unsupported state is zero");
        Check((driver.transform.localPosition-expected).sqrMagnitude>.01f,"Bound unsupported state must reproduce a frozen camera");
        var unsupportedAction=new InputAction("Unsupported trackingState",InputActionType.Value,expectedControlType:"Integer");
        poseDriver.enabled=false;
        poseDriver.trackingStateInput=new InputActionProperty(unsupportedAction);
        poseDriver.enabled=true;
        PoseEvent(expected,expectedRotation);
        Check((driver.transform.localPosition-expected).sqrMagnitude<1e-8f,"Unbound unsupported trackingState must restore package camera position");
        Check(Quaternion.Angle(driver.transform.localRotation,expectedRotation)<.01f,"Unbound unsupported state must restore camera rotation");
        Check(Ready(),"Placement must accept fresh coherent tracked HMD pose without unsupported state action: "+JsonUtility.ToJson(driver.CaptureEvidence())+" isTracked="+hmd.isTracked.ReadValue());
        InputSystem.QueueDeltaStateEvent(hmd.isTracked,(byte)0);PoseEvent(expected,expectedRotation);
        Check(!Ready(),"Unbound-state fallback must still reject actual isTracked false");
        InputSystem.QueueDeltaStateEvent(hmd.isTracked,(byte)1);PoseEvent(expected,expectedRotation);
        Check(Ready(),"Tracked HMD must recover with fresh pose");
        Debug.Log("UNSUPPORTED_TRACKING_STATE_REPRODUCED_AND_FIXED: raw pose changes, bound zero state freezes camera; unbound state plus isTracked restores pose");
        for (int visit = 0; visit < 3; visit++) {
            InputSystem.DisableDevice(hmd);
            poseDriver.positionInput.action.Disable();
            poseDriver.rotationInput.action.Disable();
            driver.BeginPlacementVisit();
            driver.RecoverHeadInput();
            Check(hmd.enabled && poseDriver.positionInput.action.enabled && poseDriver.rotationInput.action.enabled,
                "Re-entry reconnects disabled HMD and pose actions");
            Check(!Ready(), "Reconnection alone cannot approve cached camera");
            InputSystem.QueueDeltaStateEvent(hmd.isTracked, (byte)1);
            expected += new Vector3(.1f, 0, .1f);
            expectedRotation = Quaternion.Euler(0, 30 + visit * 10, 0);
            PoseEvent(expected, expectedRotation);
            Check(Ready(), "Re-entry accepts new coherent pose events");
            Check((driver.transform.localPosition-expected).sqrMagnitude<1e-8f &&
                Quaternion.Angle(driver.transform.localRotation,expectedRotation)<.01f,
                "Repeated re-entry actually moves and rotates the camera");
        }
    }
    static CourseHeadSample AppliedSample()
    {
        var sample=CourseHeadSample.Read();
        sample.ApplyReadiness(driver);
        return sample;
    }
    static void SetupController()
    {
        var root=new GameObject("Input pipeline course fixture");
        var view=root.AddComponent<PlaceholderCourseView>();
        view.material=AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        view.holdPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        controller=root.AddComponent<DevelopmentCourseController>();controller.courseView=view;
        controller.syntheticInput=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Scenes/LauncherSyntheticWorkspace.json");
        controller.PlacementSampleOverride=AppliedSample;
        controller.HandleCommand(1);frames=Time.frameCount;stage=1;
    }
    static void Tick()
    {
        try {
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Timeout stage "+stage);
            if(!EditorApplication.isPlaying || !Application.isPlaying || Time.frameCount<3 || Time.frameCount==lastFrame)return;
            if(EditorApplication.timeSinceStartup<nextTick)return;
            nextTick=EditorApplication.timeSinceStartup+1.0/90.0;
            lastFrame=Time.frameCount;
            if(controller!=null && controller.CurrentPhase==DevelopmentCourseController.Phase.Error)throw new Exception("Controller preparation failed at stage "+stage);
            if(stage==0) {
                SetupAndCheckInput();
                Debug.Log("POSE_INPUT_PIPELINE_PASSED assertions="+assertions);
                SetupController();return;
            }
            if(stage==1 && Time.frameCount>frames+2) {
                Check(!controller.courseView.IsPrepared,"Real controller must wait for new input after Begin");
                PoseEvent(new Vector3(1,1.2f,-2),Quaternion.identity);stage=2;return;
            }
            if(stage==2) {
                PoseEvent(new Vector3(1,1.2f,-2),Quaternion.identity);
                if(!controller.courseView.IsPrepared)return;
                committed=controller.courseView.ClimbRun.transform.position;
                committedSample=AppliedSample();
                Check((committed-driver.transform.position).sqrMagnitude<1e-8f,"Course must use the applied camera snapshot");
                frames=Time.frameCount;stage=3;return;
            }
            if(stage==3) {
                if(!injectedGap){injectedGap=true;gapUntil=EditorApplication.timeSinceStartup+.45;}
                float amount=.04f*Mathf.Sin((float)EditorApplication.timeSinceStartup*2);
                if(EditorApplication.timeSinceStartup>=gapUntil)
                    PoseEvent(new Vector3(1+amount,1.2f,-2),Quaternion.Euler(0,Mathf.Sin(amount)*50,0));
                else {
                    // Keep the tracking signal explicitly valid while withholding position/rotation samples.
                    InputSystem.QueueDeltaStateEvent(hmd.isTracked,(byte)1);InputSystem.Update();
                }
                if(!checkedGap && EditorApplication.timeSinceStartup<gapUntil && EditorApplication.timeSinceStartup>gapUntil-.1) {
                    var aged=AppliedSample();
                    Check(!aged.freshPose,"Injected load gap must actually make the pose too old for initial placement");
                    Check(!new CoursePlacementGate().Observe(aged,out _),"Aged input must not create a new placement");
                    Check(committedSample.StillUsable(aged),"A load gap with valid tracking and same origin must retain committed placement: valid="+aged.valid+" epoch="+committedSample.originEpoch+"/"+aged.originEpoch+" visit="+committedSample.poseVisit+"/"+aged.poseVisit+" camera="+committedSample.cameraId+"/"+aged.cameraId+" parent="+committedSample.parentId+"/"+aged.parentId+" evidence="+JsonUtility.ToJson(driver.CaptureEvidence()));
                    checkedGap=true;Debug.Log("POSE_CAPTURE_GAP_MONITOR_PASSED fresh-capture-required/committed-world-retained");
                }
                Check(controller.courseView.IsPrepared,"Normal moving head must not clear preparation");
                Check((controller.courseView.ClimbRun.transform.position-committed).sqrMagnitude<1e-8f,"Normal head motion must not move the committed course");
                if(controller.CurrentPhase!=DevelopmentCourseController.Phase.Playing)return;
                Check(checkedGap,"Load gap check must execute before Playing");
                Check(controller.courseView.ClimbRun.Motor.Height==0,"Countdown must not cause any ascent");
                controller.HandleCommand(4);controller.HandleCommand(6);frames=Time.frameCount;stage=4;return;
            }
            if(stage==4 && Time.frameCount>frames+2) {
                Check(!controller.courseView.IsPrepared,"Restart must await this visit's new input");
                PoseEvent(new Vector3(2,1.4f,-1),Quaternion.identity);stage=5;return;
            }
            if(stage==5) {
                PoseEvent(new Vector3(2,1.4f,-1),Quaternion.identity);
                if(!controller.courseView.IsPrepared)return;
                Check((controller.courseView.ClimbRun.transform.position-driver.transform.position).sqrMagnitude<1e-8f,"Restart must align to the latest applied pose");
                Debug.Log("POSE_READINESS_CONTROLLER_PASSED assertions="+assertions);Finish(0);return;
            }
        } catch(Exception e){Debug.LogException(e);Finish(1);}
    }
    static void Finish(int exit)
    {
        EditorApplication.update-=Tick;SessionState.SetBool(Key,false);
        if(controller!=null){controller.ReturnToTitle();UnityEngine.Object.DestroyImmediate(controller.gameObject);}
        if(driver!=null)UnityEngine.Object.DestroyImmediate(driver.gameObject.transform.parent.gameObject);
        if(hmd!=null)InputSystem.RemoveDevice(hmd);
        InputSystem.settings.backgroundBehavior=previousBackground;InputSystem.settings.editorInputBehaviorInPlayMode=previousEditorInput;
        EditorApplication.Exit(exit);
    }
}
#endif
