using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using SuperVision.MountainMinimap;

[InitializeOnLoad]
public static class DioramaEntryChecks
{
    const string Key="DYNO.Entry.Check";
    static DevelopmentCourseController controller;
    static double deadline,clearAt,playingAt;
    static float waitingSeconds;
    static int scenario,step,mapID,frames,lastFrame=-1;
    static bool clearing;
    static double resumeMapAt;
    static Vector3 cameraPosition,wallPosition,mapPosition,mapScale;
    static Quaternion cameraRotation,mapRotation;
    static string capturePath;
    static RenderTexture target;
    static Texture2D pixels;
    static DioramaEntryChecks(){if(SessionState.GetBool(Key,false))EditorApplication.update+=Tick;}
    public static void Run()
    {
        UnityEditor.Build.Profile.BuildProfile.SetActiveBuildProfile(null);
        EditorBuildSettings.scenes=ForestEnvironmentSceneSetup.MainAndForestScenes;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var camera=new GameObject("Entry replay camera").AddComponent<Camera>();camera.tag="MainCamera";
        camera.transform.position=Vector3.up*1.4f;camera.fieldOfView=80;camera.nearClipPlane=.05f;
        camera.gameObject.AddComponent<AudioListener>();
        var root=new GameObject("Entry verification");var view=root.AddComponent<PlaceholderCourseView>();
        view.material=AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        view.holdPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        GloveEditorAssets.Configure(view);root.AddComponent<DevelopmentCourseController>().courseView=view;
        if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DYNO_INTRO_CAPTURE"))) {
            // A fixed downward head pose makes the tabletop visible; the product never turns the camera.
            camera.transform.rotation=Quaternion.Euler(20,0,0);
            var pipeline=AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline=pipeline;QualitySettings.renderPipeline=pipeline;
        }
        SessionState.SetBool(Key,true);EditorApplication.isPlaying=true;
    }
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    static ClimbHandFrame Hand(Vector3 world,double now,bool tracked=true) => new ClimbHandFrame {
        tracked=tracked,contact=controller.courseView.ClimbRun.transform.InverseTransformPoint(world),sourceTime=now
    };
    static void Begin(double now)
    {
        if (scenario == 0) controller.GetComponent<MountainMapPublisher>().enabled = false;
        controller.HandleCommand(scenario==4?15:12);deadline=now+60;waitingSeconds=0;playingAt=0;step=0;mapID=0;
        cameraPosition=Camera.main.transform.position;cameraRotation=Camera.main.transform.rotation;
    }
    static void Abort(double now)
    {
        controller.HandleCommand(2);clearing=true;clearAt=now;
    }
    static void Tick()
    {
        try
        {
            if(!EditorApplication.isPlaying)return;
            if(Time.frameCount==lastFrame)return;lastFrame=Time.frameCount;
            double now=Time.realtimeSinceStartupAsDouble;
            if(controller==null){controller=UnityEngine.Object.FindFirstObjectByType<DevelopmentCourseController>();if(controller==null)return;Begin(now);}
            if(clearing)
            {
                if (controller.CurrentPhase != DevelopmentCourseController.Phase.Title) {
                    Check(now-clearAt<15, "Return transition stalled");
                    return;
                }
                if(now-clearAt<.2)return;
                Check(UnityEngine.Object.FindObjectsByType<DioramaEntrySequence>(FindObjectsSortMode.None).Length==0,"Orphan entry after cancellation");
                Check(UnityEngine.Object.FindObjectsByType<MountainMapSceneView>(FindObjectsSortMode.None).Length==0,"Orphan map after cancellation");
                Check(controller.courseView.ClimbRun==null,"Old climb survived cancellation");
                clearing=false;scenario++;
                if(scenario>=6){Debug.Log("DIORAMA_ENTRY_ALL_PASS cancellation, system-loss, fresh touches, both reach modes, exact handoff, legacy switch");Finish(0);return;}
                if(scenario==5)controller.dioramaEntryEnabled=false;
                Begin(now);return;
            }
            Check(now<deadline && controller.CurrentPhase!=DevelopmentCourseController.Phase.Error,"Entry stalled: "+scenario+" "+controller.CurrentPhase);
            Check(Vector3.Distance(Camera.main.transform.position,cameraPosition)<.00001f && Quaternion.Angle(Camera.main.transform.rotation,cameraRotation)<.001f,"Entry moved camera");
            var view=controller.courseView;var intro=controller.EntrySequence;var maps=controller.GetComponent<MountainMapPublisher>();
            if (scenario == 0 && !maps.enabled && controller.CurrentPhase == DevelopmentCourseController.Phase.Dissolving)
            {
                if (resumeMapAt == 0) resumeMapAt = now + 8;
                Check(intro == null && !view.ClimbRun.HasGrabbed, "Delayed map advanced the intro");
                if (now >= resumeMapAt) maps.enabled = true;
            }
            if(intro!=null)
            {
                if(mapID==0){mapID=maps.MapRoot.GetInstanceID();wallPosition=view.Backdrop.transform.position;}
                Check(maps.MapRoot.GetInstanceID()==mapID,"Minimap replaced during intro");
                Check(view.ClimbRun.IsPaused && !view.ClimbRun.HasGrabbed && Mathf.Abs(controller.RemainingSeconds-300)<.001f,"Intro advanced gameplay/time");
                Check(Vector3.Distance(view.Backdrop.transform.position,wallPosition)<.00001f && view.Backdrop.transform.localScale==Vector3.one,"Live cliff moved/scaled");
                Check(UnityEngine.Object.FindObjectsByType<MountainMapSceneView>(FindObjectsSortMode.None).Length==1,"Duplicate minimap");
                if(scenario==3)Capture(now);
                if(intro.CurrentStage==DioramaEntrySequence.Stage.WaitingForTouch)
                {
                    waitingSeconds+=Mathf.Min(Time.unscaledDeltaTime,.05f);
                    float age=waitingSeconds;
                    if(age<.3) {view.ClimbRun.SetSimulatedHands(Hand(intro.TouchPoint,now,false),default);return;}
                    if(age<.6) {view.ClimbRun.SetSimulatedHands(Hand(intro.TouchPoint,now-1),default);return;}
                    if(age<2.0) {
                        // Beyond the surface but within the approach radius: turn, never depart.
                        var bounds=maps.MapRoot.GetComponent<MountainMapSceneView>().ModelBounds;
                        var point=bounds.center;point.y=bounds.max.y;
                        view.ClimbRun.SetSimulatedHands(Hand(maps.MapRoot.TransformPoint(point)+Vector3.up*.10f,now),default);
                        if(age>1.9)Check(intro.ProximityTurns>.95f,"Approach did not complete one turn");
                        return;
                    }
                    if(scenario==0){Debug.Log("INTRO_WAIT_STALE_APPROACH_CANCEL_PASS");Abort(now);return;}
                    var touch=Hand(intro.TouchPoint,now);
                    view.ClimbRun.SetSimulatedHands(scenario==4?default:touch,scenario==4?touch:default);
                }
                if(scenario==1 && intro.CurrentStage==DioramaEntrySequence.Stage.Flying){Debug.Log("INTRO_FLIGHT_CANCEL_PASS");Abort(now);return;}
                if(scenario==2 && intro.CurrentStage==DioramaEntrySequence.Stage.Growing){controller.ObserveSystemInterruption(false,1);clearing=true;clearAt=now;Debug.Log("INTRO_GROW_SYSTEM_LOSS_PASS");return;}
                if(intro.CurrentStage==DioramaEntrySequence.Stage.Revealing)
                {
                    Check(!intro.RockVisual.gameObject.activeSelf,"Intro rock overlaps live cliff");
                    Check(Vector3.Distance(intro.RockVisual.position,view.Backdrop.transform.position)<.00001f &&
                        Vector3.Distance(intro.RockVisual.lossyScale,view.Backdrop.transform.lossyScale)<.00001f,"Rock handoff discontinuity");
                    mapPosition=maps.MapRoot.position;mapScale=maps.MapRoot.localScale;mapRotation=maps.MapRoot.rotation;step=1;
                }
            }
            if(controller.CurrentPhase==DevelopmentCourseController.Phase.Playing)
            {
                if(scenario==5)Check(intro==null,"Disabled intro was entered");
                else {
                    Check(step==1 && maps.MapRoot.GetInstanceID()==mapID,"Incomplete intro handoff");
                    Check(Vector3.Distance(maps.MapRoot.position,mapPosition)<.00001f && Vector3.Distance(maps.MapRoot.localScale,mapScale)<.00001f,"Minimap snapped at handoff");
                    Check(!maps.IntroActive && !maps.MapRoot.GetComponent<MountainMapSceneView>().IntroPresentation,"Map remained locked");
                    Check(view.RevealProgress==1 && view.ClimbRun.Count==13 && !view.ClimbRun.IsPaused,"Tutorial did not resume normally");
                }
                Check(Mathf.Abs(controller.RemainingSeconds-300)<.001f,"Timer started before first hold");
                if(playingAt==0){playingAt=now;Debug.Log("INTRO_HANDOFF_PASS scenario="+scenario);}
                if(scenario==3 && now-playingAt<1.0){Capture(now);return;}
                Abort(now);
            }
        }
        catch(Exception e){Debug.LogException(e);Finish(1);}
    }
    static double previousCapture;
    static void Capture(double now)
    {
        string path=Environment.GetEnvironmentVariable("DYNO_INTRO_CAPTURE");if(string.IsNullOrEmpty(path))return;
        if(now-previousCapture<1.0/20)return;previousCapture=now;
        if(target==null){capturePath=path;Directory.CreateDirectory(path);target=new RenderTexture(1280,900,24);pixels=new Texture2D(1280,900,TextureFormat.RGB24,false);}
        var camera=Camera.main;
        camera.targetTexture=target;
        UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination=target });
        RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,1280,900),0,0);pixels.Apply();
        string name=$"frame-{frames++:D4}.png";File.WriteAllBytes(Path.Combine(path,name),pixels.EncodeToPNG());
        File.AppendAllText(Path.Combine(path,"times.tsv"),name+"\t"+now.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\t"+(controller.EntrySequence?.CurrentStage.ToString()??"Playing")+"\n");
        camera.targetTexture=null;RenderTexture.active=null;
    }
    static void Finish(int code){SessionState.EraseBool(Key);EditorApplication.update-=Tick;EditorApplication.Exit(code);}
}
