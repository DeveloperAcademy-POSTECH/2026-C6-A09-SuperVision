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
    static double jumpHintAt;
    static double flyingHintAt;
    static float minimumPulse=1,maximumPulse;
    static Vector3 cameraPosition,wallPosition,mapPosition,mapScale;
    static Quaternion cameraRotation,mapRotation;
    static string capturePath;
    static RenderTexture target;
    static Texture2D pixels;
    static DioramaEntryChecks(){if(SessionState.GetBool(Key,false))EditorApplication.update+=Tick;}
    public static void Run()
    {
        Check(DioramaEntrySequence.FacingPoint(Vector3.zero,Vector3.forward,Vector3.forward,12),"Facing model accepted");
        Check(!DioramaEntrySequence.FacingPoint(Vector3.zero,Vector3.forward,Vector3.back,12),"Behind head rejected");
        Check(!DioramaEntrySequence.FacingPoint(Vector3.zero,Vector3.zero,Vector3.forward,12),"Invalid forward rejected");
        Check(Mathf.Abs(DioramaEntrySequence.FloatingOffset(0,.012f,2.8f))<.00001f,"Floating starts without a jump");
        Check(Mathf.Abs(DioramaEntrySequence.FloatingOffset(.7f,.012f,2.8f)-.012f)<.00001f,"Floating reaches the configured amplitude");
        Check(Mathf.Abs(DioramaEntrySequence.FloatingOffset(2.8f,.012f,2.8f))<.00001f,"Floating is periodic");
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
        jumpHintAt=flyingHintAt=0;minimumPulse=1;maximumPulse=0;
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
            if(intro!=null && (intro.CurrentStage==DioramaEntrySequence.Stage.Arriving || intro.CurrentStage==DioramaEntrySequence.Stage.WaitingForTouch))
                Check(!intro.RockVisual.gameObject.activeSelf,"Floating miniature must have no visible rock pedestal");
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
                Check(view.ClimbRun.IsPaused && !view.ClimbRun.HasGrabbed && Mathf.Abs(controller.RemainingSeconds-180)<.001f,"Intro advanced gameplay/time");
                Check(Vector3.Distance(view.Backdrop.transform.position,wallPosition)<.00001f && view.Backdrop.transform.localScale==Vector3.one,"Live cliff moved/scaled");
                Check(UnityEngine.Object.FindObjectsByType<MountainMapSceneView>(FindObjectsSortMode.None).Length==1,"Duplicate minimap");
                if(scenario==3)Capture(now);
                var presentation=intro.GetComponent<DioramaEntryPresentation>();
                Check(presentation!=null,"Entry presentation missing");
                if(scenario==3 && intro.CurrentStage==DioramaEntrySequence.Stage.Arriving) {
                    presentation.Step(0,0,false,false);
                    Check(presentation.PulseStrength==0,"Zero elapsed time damaged the pulse state");
                }
                if(intro.CurrentStage!=DioramaEntrySequence.Stage.WaitingForTouch)
                    Check(presentation.HelpOpacity==0,"Touch help survived arrival/departure");
                if(scenario==3 && intro.CurrentStage==DioramaEntrySequence.Stage.Flying) {
                    if(flyingHintAt==0) {
                        flyingHintAt=now;
                        Check(presentation.PulseStrength>.01f,"Touch abruptly cut off the outline");
                    }
                    if(now-flyingHintAt>.6)Check(presentation.PulseStrength<.02f,"Outline did not fade after touch");
                }
                if(intro.CurrentStage==DioramaEntrySequence.Stage.WaitingForTouch)
                {
                    waitingSeconds+=Mathf.Max(Time.unscaledDeltaTime,0);
                    float age=waitingSeconds;
                    if(intro.DeparturePending){
                        Check(presentation.HelpOpacity==0,"Accepted touch hides the help while waiting for the float boundary");
                        // An accepted fresh touch remains latched after the hand moves away.
                        view.ClimbRun.SetSimulatedHands(default,default);
                        return;
                    }
                    minimumPulse=Mathf.Min(minimumPulse,presentation.PulseStrength);
                    maximumPulse=Mathf.Max(maximumPulse,presentation.PulseStrength);
                    // Keep one opening idle long enough to observe the real timer and fade.
                    if(scenario==3) {
                        if(age<.95f)Check(presentation.PulseStrength==0,"Outline appeared before one idle second");
                        if(age>1.2f && age<1.9f)Check(presentation.IsPulsing,"Head-only rotation must not suppress idle glow");
                        if(age>2.05f && age<2.15f)Check(presentation.PulseStrength>.01f,"Spin abruptly cut off the outline");
                        if(age>2.55f && age<3.0f)Check(presentation.PulseStrength<.1f,"Outline did not fade during spin");
                        if(age>3.6f && age<4.0f)Check(!presentation.IsPulsing,"Outline resumed before one idle second after spin");
                        if(age<4.95f)Check(presentation.HelpOpacity==0,"Touch help appeared before five seconds");
                        if(age>5.15f && age<5.4f)Check(presentation.HelpOpacity>0 && presentation.HelpOpacity<1,"Touch help did not fade in");
                        if(age<6.6f) {
                            if(age>=2f && age<2.65f) {
                                var b=maps.MapRoot.GetComponent<MountainMapSceneView>().ModelBounds;
                                var p=b.center;p.y=b.max.y;
                                view.ClimbRun.SetSimulatedHands(Hand(maps.MapRoot.TransformPoint(p)+Vector3.up*.10f,now),default);
                            } else view.ClimbRun.SetSimulatedHands(default,default);
                            return;
                        }
                        Check(presentation.HelpOpacity>.99f,"Touch help did not finish fading in");
                        Check(minimumPulse<.1f && maximumPulse>.8f,"Outline did not pulse");
                        Check(maps.MapRoot.Find("Entry outline only").GetComponentsInChildren<MeshRenderer>().Length==2,"Outline must use two combined layers");
                    }
                    if(age<.3) {view.ClimbRun.SetSimulatedHands(Hand(intro.TouchPoint,now,false),default);return;}
                    if(age<.6) {view.ClimbRun.SetSimulatedHands(Hand(intro.TouchPoint,now-1),default);return;}
                    if(age<2.0) {
                        // Beyond the surface but within the approach radius: turn, never depart.
                        var bounds=maps.MapRoot.GetComponent<MountainMapSceneView>().ModelBounds;
                        var point=bounds.center;point.y=bounds.max.y;
                        view.ClimbRun.SetSimulatedHands(Hand(maps.MapRoot.TransformPoint(point)+Vector3.up*.10f,now),default);
                        if(age>1.9)Check(intro.ProximityTurns>.95f,"Hand approach must complete one turn");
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
                if(playingAt==0){
                    Check(Mathf.Abs(controller.RemainingSeconds-180)<.001f,"Timer started before summit diorama touch");
                    playingAt=now;Debug.Log("INTRO_HANDOFF_PASS scenario="+scenario);
                }
                if(scenario==3 && now-playingAt<1.0){Capture(now);return;}
                if(scenario==3 && !CheckJumpHint(view,now))return;
                Abort(now);
            }
        }
        catch(Exception e){Debug.LogException(e);Finish(1);}
    }
    static bool CheckJumpHint(PlaceholderCourseView view,double now)
    {
        if(jumpHintAt==0)jumpHintAt=now;
        double age=now-jumpHintAt;
        var run=view.ClimbRun;
        var left=Hand(view.Backdrop.TutorialHold.FrontPoint(.24f),now);
        var right=Hand(view.Backdrop.TutorialHold.FrontPoint(.76f),now);
        left.wrist=new Vector3(left.contact.x,.10f,left.contact.z);
        right.wrist=new Vector3(right.contact.x,.10f,right.contact.z);
        run.SetSimulatedHands(left,age<.4?default:right);
        var hints=run.GetComponent<TutorialHoldHints>();
        if(age<.4)Check(hints.DisplayedLesson!="jump","One hand unlocked jump instruction");
        if(age<.75)return false;
        Check(run.Tutorial.Grips.Held(0)>=0 && run.Tutorial.Grips.Held(1)>=0,"Jump hint test never acquired both hands");
        Check(run.Tutorial.ChargeSeconds<SummitTopOut.FullCharge,"Jump hint test waited until full charge");
        Check(hints.DisplayedLesson=="jump","Jump instruction was blocked by the older hint");
        Debug.Log("ENTRY_HELP_AND_JUMP_HINT_PASS delayed help, idle delay, spin suppression, smooth interruption, one/both hands, pre-charge instruction");
        return true;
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
