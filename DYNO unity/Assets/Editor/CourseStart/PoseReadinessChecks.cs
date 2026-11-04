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
    static int assertions,stage,frames;
    static InputSettings.BackgroundBehavior previousBackground;
    static InputSettings.EditorInputBehaviorInPlayMode previousEditorInput;
    static double deadline;
    static XRHMD hmd;
    static CourseTrackedPoseDriver driver;
    static DevelopmentCourseController controller;
    static Vector3 committed;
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
        head.tag="MainCamera";head.transform.SetParent(rig.transform,false);head.AddComponent<Camera>();
        driver=head.AddComponent<CourseTrackedPoseDriver>();
        driver.SpaceReadyOverride=()=>true;driver.OriginReadyOverride=()=>true;
        driver.positionInput=new InputActionProperty(new InputAction("Position",InputActionType.Value,hmd.centerEyePosition.path,expectedControlType:"Vector3"));
        driver.rotationInput=new InputActionProperty(new InputAction("Rotation",InputActionType.Value,hmd.centerEyeRotation.path,expectedControlType:"Quaternion"));
        driver.trackingStateInput=new InputActionProperty(new InputAction("Tracking",InputActionType.Value,hmd.trackingState.path,expectedControlType:"Integer"));
        head.SetActive(true);driver.BeginPlacementVisit();InputSystem.Update();
        var legacy=CourseHeadSample.Read();
        Check(new CoursePlacementGate().Observe(legacy,out _),"Baseline gate must demonstrate acceptance of cached tracked camera");
        Check(!Ready(),"Applying cached device state without a new pose event must not be ready");
        Debug.Log("POSE_BASELINE_REPRODUCED: legacy gate accepts cached tracked camera; new event evidence absent");
        InputSystem.QueueDeltaStateEvent(hmd.trackingState,3);InputSystem.Update();
        Check(!Ready(),"Tracking-only event is not a fresh position/rotation event");
        InputSystem.QueueDeltaStateEvent(hmd.centerEyePosition,new Vector3(1,1.2f,-2));InputSystem.Update();
        Check(!Ready(),"Position without a new rotation must wait");
        InputSystem.QueueDeltaStateEvent(hmd.centerEyeRotation,Quaternion.identity);InputSystem.Update();
        Check(Ready(),"Same-value stationary pose events must be accepted: "+JsonUtility.ToJson(driver.CaptureEvidence())+" pos="+driver.transform.localPosition+" action="+driver.positionInput.action.ReadValue<Vector3>());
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
    }
    static void Tick()
    {
        try {
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Timeout stage "+stage);
            if(!EditorApplication.isPlaying || !Application.isPlaying || Time.frameCount<3)return;
            if(stage==0) {
                SetupAndCheckInput();
                Debug.Log("POSE_INPUT_PIPELINE_PASSED assertions="+assertions);
                Finish(0);return;
            }
        } catch(Exception e){Debug.LogException(e);Finish(1);}
    }
    static void Finish(int exit)
    {
        EditorApplication.update-=Tick;SessionState.SetBool(Key,false);
        if(driver!=null)UnityEngine.Object.DestroyImmediate(driver.gameObject.transform.parent.gameObject);
        if(hmd!=null)InputSystem.RemoveDevice(hmd);
        InputSystem.settings.backgroundBehavior=previousBackground;InputSystem.settings.editorInputBehaviorInPlayMode=previousEditorInput;
        EditorApplication.Exit(exit);
    }
}
#endif
