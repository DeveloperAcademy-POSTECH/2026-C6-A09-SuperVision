#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using SuperVision.Climbing;
[InitializeOnLoad]
public static class PersonalizedPlayChecks {
    const string Key="DYNO.PersonalizedPlayChecks";
    static double start;static int stage,index;static CourseStep[] route;
    static PlaceholderCourseView view;static Vector3 hand;static float wait;static bool grabbed,aligned;static double lastLog;static int lastFrame=-1;static double lastSample;
    static PersonalizedPlayChecks(){if(SessionState.GetBool(Key,false))Attach();}
    static void Attach(){start=EditorApplication.timeSinceStartup;EditorApplication.update+=Tick;}
    public static void Run(){
        AssumedReachRegionChecks.Run(Path.GetFullPath(Path.Combine(Application.dataPath,"../..","Docs/ReachWorkspaceExamples")));
        PersonalizedCourseChecks.Run();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var camera=new GameObject("Camera").AddComponent<Camera>();camera.tag="MainCamera";camera.gameObject.AddComponent<AudioListener>();
        var root=new GameObject("Personalized play verification");var v=root.AddComponent<PlaceholderCourseView>();
        v.material=AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        v.holdPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        v.PersonalizedWorkspaceJSON=File.ReadAllText(Path.Combine(Application.dataPath,"Scenes/PersonalizedSyntheticWorkspace.json"));v.PersonalizedEndHeight=-.4f;
        SessionState.SetBool(Key,true);Attach();EditorApplication.isPlaying=true;
    }
    static void Check(bool v,string label){if(!v)throw new Exception(label);}
    static void Tick(){try{
        if(EditorApplication.timeSinceStartup-start>300)throw new Exception("Play check timeout stage="+stage+" index="+index+" height="+view?.ClimbRun?.Motor.Height);
        if(!EditorApplication.isPlaying)return;
        if(Time.frameCount==lastFrame)return;lastFrame=Time.frameCount;
        if(stage==0){view=UnityEngine.Object.FindFirstObjectByType<PlaceholderCourseView>();if(view==null)return;view.Prepare(new Pose(Vector3.zero,Quaternion.identity));view.SetReveal(1);stage=1;return;}
        var run=view.ClimbRun;var plan=(PersonalizedCourse)run.Layout;
        if(stage==1){
            if(!run.VisualsFitted||!view.Backdrop.IsBuilt)return;
            for(int i=0;i<run.Count;i++){
                Check(run.Holds[i].GetComponent<OrientedHoldContact>().Distance(run.transform.TransformPoint(plan.positions[i]))<.001f,"Fitted contact "+i);
                Check(plan.IsAvailable(i)||float.IsPositiveInfinity(run.Distance(i,plan.positions[i])),"Locked recovery cannot be grabbed");
                Check(run.Holds[i].gameObject.activeInHierarchy,"Recovery preview geometry exists before B");
            }
            foreach(var pair in plan.Pairs)Check(pair.SurfaceExtra>=pair.MinimumExtra,"Actual fitted B surface keeps extra reach");
            CheckChallengeColors(run,plan);
            route=(Environment.GetEnvironmentVariable("DYNO_PERSONALIZED_ALT")=="1"?plan.AlternateRoute:plan.PrimaryRoute).ToArray();
            Check(route.Length<plan.Count,"Replay omits ordinary alternatives");
            view.SetPaused(false);stage=2;hand=new Vector3(0,-.5f,.1f);
            return;
        }
        if(stage==2){
            if(lastSample==0)CapturePreview(run,plan);
            int target=route[index].Hold,h=plan.RecommendedHands[target];double now=Time.realtimeSinceStartupAsDouble;float dt=lastSample==0?0:Mathf.Min((float)(now-lastSample),.035f);lastSample=now;
            var p=plan.positions[target]-Vector3.up*run.Motor.Height;
            if(EditorApplication.timeSinceStartup-lastLog>10){lastLog=EditorApplication.timeSinceStartup;Debug.Log($"Personalized replay index={index} target={target} held={run.Motor.Grips.Held(h)} release={run.Motor.Grips.LastRelease(h)} height={run.Motor.Height} hand={hand} point={p}");}
            if(grabbed&&run.Motor.Grips.Held(h)!=target){
                view.SetPaused(true);view.SetPaused(false);grabbed=false;aligned=false;hand=new Vector3(0,-.5f,.1f);wait=0;
            }
            if(!grabbed){
                var approach=p;if(!aligned)approach.z=.08f;
                hand=Vector3.MoveTowards(hand,approach,.5f*dt);
                if(Vector3.Distance(hand,approach)<.001f)aligned=true;
                if(run.Motor.Grips.Held(h)==target){Check(plan.IsAvailable(target),"Recovery activates through real B acquisition");grabbed=true;wait=0;var pair=plan.Pairs.FirstOrDefault(v=>v.B==target);if(pair!=null)Check(pair.Completed&&run.Motor.Height<pair.ReferenceHeight-.005f,"Early B accepted through real grip before A endpoint");}
            }
            else {
                wait+=dt;
                float finish=route[index].DepartureHeight;
                // At a fixed endpoint, keep a normal-speed pull so the real motor clamps it.
                // Infinitesimal remaining distances can fall below minimumPullSpeed.
                bool atLimit=Mathf.Abs(finish-plan.PullLimitFor(target))<.00001f;
                if(wait>.1f)hand+=Vector3.down*(atLimit?.12f*dt:Mathf.Min(.12f*dt,Mathf.Max(0,finish-run.Motor.Height)));
                if(run.Motor.Height>=finish-(index+1==route.Length?0:.00001f)){
                    view.SetPaused(true);float height=run.Motor.Height;
                    Check(Mathf.Abs(height-finish)<.0001f,"Planned departure reached by hand input");
                    view.SetPaused(false);hand=new Vector3(0,-.5f,.1f);grabbed=false;aligned=false;index++;
                    if(index==route.Length){Check(run.Motor.Challenge.Complete,"All required B grips acquired");Check(run.Motor.Completed,"Course completed through real motor");Finish(0);return;}
                }
            }
            var frame=new ClimbHandFrame{tracked=true,gripKnown=true,squeezed=true,wrist=hand,contact=hand,sourceTime=now};
            run.SetSimulatedHands(h==0?frame:default,h==1?frame:default);
        }
    }catch(Exception e){Debug.LogException(e);Finish(1);}}
    static Color SurfaceColor(ClimbingHold hold) {
        var renderer=hold.transform.Find("Visual").GetComponentsInChildren<MeshRenderer>().First(r=>r.enabled);
        var properties=new MaterialPropertyBlock();renderer.GetPropertyBlock(properties);
        return properties.GetColor("_BaseColor");
    }
    static void CheckChallengeColors(ExperimentalClimbRun run,PersonalizedCourse plan) {
        int ordinary=Enumerable.Range(0,run.Count).First(i=>plan.Pairs.All(p=>p.A!=i&&p.B!=i));
        var normal=SurfaceColor(run.Holds[ordinary]);
        foreach(var pair in plan.Pairs) {
            foreach(int index in new[]{pair.A,pair.B}) {
                var feedback=run.Holds[index].GetComponent<HoldFeedbackController>();
                var initial=SurfaceColor(run.Holds[index]);
                Check(initial!=normal,"Challenge surface differs from ordinary hold after model fitting");
                feedback.SetState(HoldFeedbackState.Holding,true);
                Check(SurfaceColor(run.Holds[index])!=initial,"Challenge retains grip-state feedback");
                feedback.SetState(HoldFeedbackState.Target,true);
                feedback.RefreshVisualModelAndProfile();
                Check(SurfaceColor(run.Holds[index])==initial,"Challenge color survives model refresh");
            }
        }
    }
    static void CapturePreview(ExperimentalClimbRun run,PersonalizedCourse plan) {
        string path=Environment.GetEnvironmentVariable("DYNO_PERSONALIZED_PREVIEW");if(string.IsNullOrEmpty(path))return;
        var camera=Camera.main;var position=camera.transform.position;var rotation=camera.transform.rotation;
        var target=plan.Bounds.center;
        camera.transform.SetPositionAndRotation(target+new Vector3(0,0,-3),Quaternion.identity);
        var texture=new RenderTexture(1200,1600,24);camera.targetTexture=texture;camera.Render();
        var previous=RenderTexture.active;RenderTexture.active=texture;
        var capture=new Texture2D(texture.width,texture.height,TextureFormat.RGB24,false);
        capture.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);capture.Apply();
        File.WriteAllBytes(path,capture.EncodeToPNG());
        RenderTexture.active=previous;camera.targetTexture=null;
        UnityEngine.Object.Destroy(capture);UnityEngine.Object.Destroy(texture);
        camera.transform.SetPositionAndRotation(position,rotation);
    }
    static void Finish(int code){if(code==0)Debug.Log("PERSONALIZED_PLAY_CHECKS_PASSED fitted contacts, wall build, labels, optional ordinary holds omitted, partial departures, four early B grips, twelve recovery grips, pause/reacquisition, full motor completion");SessionState.EraseBool(Key);EditorApplication.update-=Tick;EditorApplication.Exit(code);}
}
#endif
