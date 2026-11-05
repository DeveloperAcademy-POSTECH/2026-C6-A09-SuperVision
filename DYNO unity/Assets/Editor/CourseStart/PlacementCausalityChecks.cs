#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.MountainMinimap;

// Controlled pose changes, using the real Prepare/HandleCommand/minimap paths.
// These inputs demonstrate a mechanism; they do not claim a device emitted these poses.
[InitializeOnLoad]
public static class PlacementCausalityChecks
{
    const string Key="DYNO.PlacementCausalityChecks";
    static readonly string[] Cases={"stable","late-head-down-0.6m","late-head-up-0.6m","late-head-forward-0.3m","late-parent-down-0.6m","pitch-60deg","pitch-87deg","tracking-delayed","tracking-lost-before-play","tracking-timeout","cancel-preparing","head-motion-while-playing","countdown-look-around","moving-at-entry","countdown-tracking-loss","countdown-space-change"};
    [Serializable] sealed class Result { public string scenario;public PlacementDiagnostics.Record initial,afterChange,afterRestart; }
    [Serializable] sealed class Results { public string scope="Editor controlled input; not device reproduction";public List<Result> cases=new List<Result>(); }
    static Results results;
    static Result current;
    static DevelopmentCourseController controller;
    static Transform head, parent;
    static int scenario,stage;
    static double deadline,changeAt,started;
    static bool tracking=true;
    static Vector3 placed;
    static Quaternion placedRotation;
    static int reads;
    static PlacementCausalityChecks() { if(SessionState.GetBool(Key,false))Attach(); }
    static void Attach() { results=new Results();scenario=stage=0;deadline=EditorApplication.timeSinceStartup+240;EditorApplication.update+=Tick; }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var rig=new GameObject("Controlled camera parent");
        var camera=new GameObject("Controlled head").AddComponent<Camera>();camera.tag="MainCamera";camera.gameObject.AddComponent<AudioListener>();
        camera.transform.SetParent(rig.transform,false);camera.transform.localPosition=new Vector3(1,1.2f,-2);
        var root=new GameObject("Placement causality fixture");
        var view=root.AddComponent<PlaceholderCourseView>();
        view.material=AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        view.holdPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        var c=root.AddComponent<DevelopmentCourseController>();c.courseView=view;
        c.syntheticInput=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Scenes/LauncherSyntheticWorkspace.json");
        SessionState.SetBool(Key,true);Attach();EditorApplication.isPlaying=true;
    }
    static void Tick()
    {
        try {
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Timeout stage "+stage+" scenario "+scenario);
            if(!EditorApplication.isPlaying)return;
            if(controller==null) { controller=UnityEngine.Object.FindFirstObjectByType<DevelopmentCourseController>();head=Camera.main.transform;parent=head.parent; }
            if(stage==0) {
                tracking=scenario!=7&&scenario!=9&&scenario!=10;
                reads=0;
                controller.PlacementSampleOverride=()=>{
                    if(scenario==13 && !controller.courseView.IsPrepared) {
                        reads++;head.localPosition+=Vector3.right*.04f;head.localRotation=Quaternion.Euler(0,reads*10,0);
                    }
                    var sample=CourseHeadSample.Read();sample.valid &= tracking;return sample;
                };
                started=EditorApplication.timeSinceStartup;
                parent.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                head.SetLocalPositionAndRotation(new Vector3(1,1.2f,-2),Quaternion.Euler(scenario==5?60:scenario==6?87:0,0,0));
                current=new Result{scenario=Cases[scenario]};controller.HandleCommand(1);stage=1;
            } else if(stage==1 && (scenario==6||scenario==7||scenario==9||scenario==10) && EditorApplication.timeSinceStartup-started<1) {
                Assert(!controller.courseView.IsPrepared,"Invalid pose must not create a course");
            } else if(stage==1 && scenario==10) {
                controller.HandleCommand(2);Assert(controller.CurrentPhase==DevelopmentCourseController.Phase.Title&&!controller.courseView.IsPrepared,"Cancel preparation");
                results.cases.Add(current);scenario++;stage=0;
            } else if(stage==1 && scenario==9) {
                Assert(!controller.courseView.IsPrepared,"Timeout must not place at fallback origin");
                if(controller.CurrentPhase==DevelopmentCourseController.Phase.Error){results.cases.Add(current);controller.ReturnToTitle();scenario++;stage=0;}
            } else if(stage==1 && (scenario==6||scenario==7) && (!tracking || head.localEulerAngles.x>80)) {
                tracking=true;head.localRotation=Quaternion.identity;
            } else if(stage==1 && controller.courseView.IsPrepared && controller.GetComponent<MountainMapPublisher>().MapRoot!=null) {
                current.initial=PlacementDiagnostics.Capture("fixture-initial");placed=controller.courseView.ClimbRun.transform.position;
                placedRotation=controller.courseView.ClimbRun.transform.rotation;
                if(scenario==13)Assert(reads==1,"Moving user must be placed on first valid input without a stillness interval");
                changeAt=EditorApplication.timeSinceStartup+.4;stage=2;
            } else if(stage==2 && EditorApplication.timeSinceStartup>=changeAt && (scenario<12 || controller.CurrentPhase==DevelopmentCourseController.Phase.Countdown)) {
                if(scenario==1)head.localPosition+=Vector3.down*.6f;
                if(scenario==2)head.localPosition+=Vector3.up*.6f;
                if(scenario==3)head.localPosition+=Vector3.forward*.3f;
                if(scenario==4||scenario==15)parent.position+=Vector3.down*.6f;
                if(scenario==8||scenario==14){tracking=false;changeAt=EditorApplication.timeSinceStartup+.4;stage=5;return;}
                if(scenario>=5)head.localRotation=Quaternion.identity;
                if(scenario==12)head.localRotation=Quaternion.Euler(87,65,0);
                stage=3;
            } else if(stage==5 && EditorApplication.timeSinceStartup>=changeAt) {
                Assert(!controller.courseView.IsPrepared,"Tracking loss must clear preparation");tracking=true;stage=3;
            } else if(stage==3 && scenario==12 && controller.CurrentPhase!=DevelopmentCourseController.Phase.Playing) {
                Assert(controller.courseView.ClimbRun!=null && controller.courseView.ClimbRun.transform.GetInstanceID()==current.initial.course.instance,"Looking around restarted countdown");
                double t=EditorApplication.timeSinceStartup-started;
                head.localPosition=new Vector3(1+(float)Math.Sin(t)*.3f,1.2f,-2);
                head.localRotation=Quaternion.Euler(Math.Sin(t)>0?90:-90,(float)t*90,0);
            } else if(stage==3 && controller.CurrentPhase==DevelopmentCourseController.Phase.Playing) {
                current.afterChange=PlacementDiagnostics.Capture("fixture-after-change");
                var r=current.afterChange;
                Assert(Mathf.Abs(r.motorHeight)<.0001f && Mathf.Abs(r.progress)<.0001f,"Pose change earned game progress");
                bool recovered=scenario==4||scenario==8||scenario==14||scenario==15;
                if(recovered)Assert(Mathf.Abs(r.headInCourse.x)<.0001f&&Mathf.Abs(r.headInCourse.z)<.0001f,"Space/tracking recovery must reacquire the head's horizontal placement");
                else {
                    Assert(r.course.instance==current.initial.course.instance,"Ordinary head motion rebuilt course");
                    Assert(Vector3.Distance(r.course.position,placed)<.0001f && Quaternion.Angle(r.course.rotation,placedRotation)<.01f,"Ordinary head motion moved world");
                    Assert(Vector3.Distance(r.minimap.position,current.initial.minimap.position)<.0001f,"Ordinary head motion moved map");
                }
                Assert(r.backdropBuilt && r.minimap.present,"Map must wait for geometry and use shared placement");
                Assert(Mathf.Abs(r.minimap.position.y-r.head.position.y+.55f)<.0001f,"Map uses the captured head height while the cliff uses the floor height");
                if(scenario==11) {
                    var world=controller.courseView.ClimbRun.transform.position;
                    var map=controller.GetComponent<MountainMapPublisher>().MapRoot.position;
                    head.localPosition+=new Vector3(.2f,-.15f,.1f);head.localRotation=Quaternion.Euler(40,65,0);
                    controller.Pause();controller.Resume();
                    Assert(Vector3.Distance(world,controller.courseView.ClimbRun.transform.position)<.0001f,"Playing head motion moved course");
                    Assert(Vector3.Distance(map,controller.GetComponent<MountainMapPublisher>().MapRoot.position)<.0001f,"Playing head motion moved map");
                    head.localRotation=Quaternion.identity;
                }
                head.localRotation=Quaternion.identity;
                controller.HandleCommand(4);controller.HandleCommand(6);stage=4;
            } else if(stage==4 && controller.CurrentPhase==DevelopmentCourseController.Phase.Playing) {
                current.afterRestart=PlacementDiagnostics.Capture("fixture-after-restart");
                Assert(Mathf.Abs(current.afterRestart.headInCourse.x)<.0001f&&Mathf.Abs(current.afterRestart.headInCourse.z)<.0001f,"Restart did not realign to current head horizontally");
                Assert(Mathf.Abs(current.afterRestart.minimap.position.y-head.position.y+.55f)<.0001f,"Restart map baseline");
                results.cases.Add(current);Debug.Log("PLACEMENT_FIXED_CASE_PASSED "+current.scenario);
                controller.ReturnToTitle();scenario++;stage=0;
                if(scenario==Cases.Length)Finish(0);
            }
        } catch(Exception e) { Debug.LogException(e);Finish(1); }
    }
    static void Assert(bool ok,string message) { if(!ok)throw new Exception(Cases[scenario]+": "+message); }
    static void Finish(int exit)
    {
        EditorApplication.update-=Tick;SessionState.SetBool(Key,false);
        var file=Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName,".local-work/placement-look-around-results.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file,JsonUtility.ToJson(results,true));
        if(exit==0)Debug.Log("PLACEMENT_FIXED_CHECKS_PASSED cases="+results.cases.Count);
        EditorApplication.Exit(exit);
    }
}
#endif
