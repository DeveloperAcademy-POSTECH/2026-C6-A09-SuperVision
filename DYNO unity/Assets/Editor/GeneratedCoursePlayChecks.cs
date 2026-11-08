#if UNITY_EDITOR
using System;using System.IO;using System.Linq;using UnityEngine;using UnityEditor;using UnityEditor.SceneManagement;using SuperVision.CourseStart;using SuperVision.ExperimentalClimb;
[InitializeOnLoad] public static class GeneratedCoursePlayChecks {
 const string Key="DYNO.GeneratedCoursePlayChecks";
 static double started,lastSample,lastLog;static int stage,index,lastFrame=-1;static bool grabbed,aligned,paused,returned;static int pauseFrames,palmProbeFrames;
 static int capturedSeed;static Vector3[] capturedContacts;
 static DevelopmentCourseController controller;static CourseStep[] route;static Vector3 hand;static float wait;static string fixture;
 static GeneratedCoursePlayChecks(){if(SessionState.GetBool(Key,false))Attach();}
 static void Attach(){started=EditorApplication.timeSinceStartup;EditorApplication.update+=Tick;}
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
 public static void Run(){
  EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
  var camera=new GameObject("Generated test camera").AddComponent<Camera>();camera.tag="MainCamera";camera.gameObject.AddComponent<AudioListener>();
  var root=new GameObject("Generated controller flow");var view=root.AddComponent<PlaceholderCourseView>();
  view.material=AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");view.holdPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
  GloveEditorAssets.Configure(view);
  var c=root.AddComponent<DevelopmentCourseController>();c.courseView=view;c.syntheticInput=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Scenes/LauncherSyntheticWorkspace.json");
  SessionState.SetBool(Key,true);Attach();EditorApplication.isPlaying=true;
 }
 static void Tick(){try{
  AudioListener.pause=true;AudioListener.volume=0;
  if(EditorApplication.timeSinceStartup-started>300)throw new Exception("Generated play timeout stage="+stage+" index="+index+" phase="+controller?.CurrentPhase);
  if(!EditorApplication.isPlaying||Time.frameCount==lastFrame)return;lastFrame=Time.frameCount;
  if(stage==0){
   GeneratedCourseDevelopment.ShowHoldMarkers=Environment.GetEnvironmentVariable("DYNO_CHECK_MARKERS")=="1";
   if(Environment.GetEnvironmentVariable("DYNO_CHECK_SHORT_CODE")=="1"){GeneratedCourseDevelopment.UseShortCourse=true;Environment.SetEnvironmentVariable("DYNO_GENERATED_UPPER",null);}
   controller=UnityEngine.Object.FindFirstObjectByType<DevelopmentCourseController>();if(controller==null)return;fixture=PersonalizedExperiment.FixtureName;controller.HandleCommand(1);stage=1;return;}
  if(controller.CurrentPhase==DevelopmentCourseController.Phase.Error) {
   if(fixture=="insufficient"){Check(!controller.courseView.IsPrepared,"No course on insufficient");Finish(0);return;}
   throw new Exception("Preparation error");
  }
  var run=controller.courseView.ClimbRun;
  if(stage==1){
   Check(controller.CurrentPhase!=DevelopmentCourseController.Phase.Calibrating,"No manual chest confirmation");
   if(controller.CurrentPhase!=DevelopmentCourseController.Phase.Playing)return;
   var plan=(PersonalizedCourse)run.Layout;
   Check(run.VisualsFitted&&controller.courseView.Backdrop.IsBuilt,"Final geometry ready");
   Check(plan.Generated&&plan.EndHeight==-.4f,"Generated fixed endpoint");
   Check(plan.Input.isSynthetic,"Direct game uses bundled dummy with personalized settings enabled");
   PersonalizedExperiment.EditorDefaultFixtureReader=()=>throw new Exception("Restart must retain its input snapshot");
   Environment.SetEnvironmentVariable("DYNO_PERSONALIZED","0");
   Debug.Log("DIRECT_DUMMY_SOURCE_PASS original personalized settings cannot require measurements");
   capturedSeed=plan.Seed;capturedContacts=plan.positions.ToArray();
   Check(Mathf.Abs(plan.GoalHeight-(PersonalizedExperiment.UpperDifficulty?10.584f:5.292f))<.00001f,"Default long / code-only short length");
   CheckMarkers(run,plan);

   Check(controller.courseView.Backdrop.SummitHeight>=run.MinimumSummitHeight,"Summit protection");
   foreach(var pair in plan.Pairs)Check(pair.SurfaceExtra>=pair.MinimumExtra,"Actual B footprint preserves extra reach");
   foreach(int i in Enumerable.Range(0,run.Count))Check(run.Holds[i].GetComponent<OrientedHoldContact>().Distance(run.transform.TransformPoint(plan.positions[i]))<.001f,"Fitted contact");
   StartupInteractionChecks.Verify(run,plan);
   SaveFixture(run,plan);
   route=(Environment.GetEnvironmentVariable("DYNO_PERSONALIZED_ALT")=="1"?plan.AlternateRoute:plan.PrimaryRoute).ToArray();
   palmProbeFrames=0;lastSample=0;stage=7;return;
  }
  if(stage==7){
   var plan=(PersonalizedCourse)run.Layout;double now=Time.realtimeSinceStartupAsDouble;
   int h=palmProbeFrames/2;
   var f=Frame(plan.positions[0],now);f.wrist=Vector3.zero;
   f.measurementPalmKnown=palmProbeFrames%2==1;f.measurementPalm=new Vector3(2,-.1f,.4f);
   if(lastSample==0)lastSample=now;
   run.SetSimulatedHands(h==0?f:default,h==1?f:default);
   if(now-lastSample<.25)return;
   Check(run.Motor.Grips.Held(h)>=0,"Both hands acquire fitted contact despite outside/unknown measured palm");
   Check(run.Motor.Height==0,"Contact-only probe grants no ascent");
   run.SetPaused(true);run.SetPaused(false);run.SetSimulatedHands(default,default);
   if(++palmProbeFrames<4){lastSample=0;return;}
   Debug.Log("BILATERAL_CONTACT_CHECKS_PASS real run LateUpdate: both hands, outside and unknown palm, actual fitted grip, no free ascent");
   if(Environment.GetEnvironmentVariable("DYNO_CONTACT_TEST_ONLY")=="1") {
    Debug.Log("CONTACT_FOCUSED_CHECKS_PASS");SessionState.EraseBool(Key);EditorApplication.update-=Tick;EditorApplication.Exit(0);return;
   }
   stage=2;lastSample=0;hand=new Vector3(0,-.5f,.1f);return;
  }
  if(stage==2){
   var plan=(PersonalizedCourse)run.Layout;double now=Time.realtimeSinceStartupAsDouble;float dt=lastSample==0?0:Mathf.Min((float)(now-lastSample),.035f);lastSample=now;
   if(!paused&&run.Motor.Height>.1f){controller.Pause();paused=true;pauseFrames=12;wait=run.Motor.Height;return;}
   if(pauseFrames>0){Check(run.Motor.Height==wait,"Pause freezes real motor");if(--pauseFrames==0){controller.Resume();grabbed=aligned=false;hand=new Vector3(0,-.5f,.1f);wait=0;}return;}
   int target=route[index].Hold,h=route[index].Hand;var p=plan.positions[target]-Vector3.up*run.Motor.Height;
   if(plan.RuntimeSupportLimited&&index+1<route.Length&&run.Motor.Height>=plan.PullLimitFor(target)-.00001f&&
      run.Motor.Height>(index==0?0:route[index-1].DepartureHeight)+.05f&&plan.Pairs.All(pair=>pair.B!=target||pair.Completed)) {
    Check(route[index].DepartureHeight-run.Motor.Height<.02f,"Only small actual-contact endpoint differences are tolerated");
    run.SetPaused(true);run.SetPaused(false);hand=new Vector3(0,-.5f,.1f);grabbed=aligned=false;index++;wait=0;return;
   }
   if(EditorApplication.timeSinceStartup-lastLog>10){lastLog=EditorApplication.timeSinceStartup;Debug.Log("GENERATED_REPLAY index="+index+" hold="+target+" body="+run.Motor.Height+" end="+route[index].DepartureHeight);}
   if(grabbed&&run.Motor.Grips.Held(h)!=target){run.SetPaused(true);run.SetPaused(false);grabbed=aligned=false;hand=new Vector3(0,-.5f,.1f);wait=0;}
   if(!grabbed){var approach=p;if(!aligned)approach.z=.08f;hand=Vector3.MoveTowards(hand,approach,.55f*dt);if(Vector3.Distance(hand,approach)<.001f)aligned=true;if(run.Motor.Grips.Held(h)==target){grabbed=true;wait=0;}}
   else {
    wait+=dt;float finish=route[index].DepartureHeight;
    if(wait>.10f)hand+=Vector3.down*(Mathf.Min(.20f*dt,Mathf.Max(0,finish-run.Motor.Height)));
    if(run.Motor.Height>=finish-(index+1==route.Length?0:.00001f)){
     run.SetPaused(true);Check(Mathf.Abs(run.Motor.Height-finish)<.0001f,"Real motor departure");run.SetPaused(false);hand=new Vector3(0,-.5f,.1f);grabbed=aligned=false;index++;wait=0;
     if(index==route.Length){Check(run.Motor.Challenge.Complete&&run.Motor.Completed,"All B / ordinary motor complete");Check(!run.IsCompleted,"Last ordinary hold is not summit completion");stage=3;lastSample=0;return;}
    }
   }
   var f=Frame(hand,now);run.SetSimulatedHands(h==0?f:default,h==1?f:default);
  }else if(stage==3){
   double now=Time.realtimeSinceStartupAsDouble;float dt=lastSample==0?0:Mathf.Min((float)(now-lastSample),.035f);lastSample=now;
   var summit=run.AvailableSummit;if(summit==null)return;
   if(summit.Phase!=SummitTopOut.Stage.Automatic&&!summit.Completed){
    left=Vector3.MoveTowards(left,summit.Point(.2f),.55f*dt);right=Vector3.MoveTowards(right,summit.Point(.8f),.55f*dt);
    if(summit.Grips.Held(0)>=0&&summit.Grips.Held(1)>=0){left+=Vector3.down*.2f*dt;right+=Vector3.down*.2f*dt;}
   }
   run.SetSimulatedHands(Frame(left,now),Frame(right,now));
   if(run.IsCompleted){Check(summit.Completed,"Completion only after landing");Check(Mathf.Abs(run.Motor.Height-run.Layout.GoalHeight)<.0001f,"Configured ordinary height");stage=4;}
  }else if(stage==4&&controller.CurrentPhase==DevelopmentCourseController.Phase.Results){
   Check(controller.EndReason==3&&controller.SimulatedEnd,"Actual completion reaches simulated result");GeneratedCourseDevelopment.FixedSeed=capturedSeed==97?1:97;
   Environment.SetEnvironmentVariable("DYNO_GENERATED_SEED",null);
   controller.HandleCommand(6);stage=5;
  }else if(stage==5&&controller.CurrentPhase==DevelopmentCourseController.Phase.Playing){
   Check(run.Motor.Height==0&&!run.IsCompleted&&!run.Motor.Challenge.Complete,"Restart resets height / B / summit");
   var replay=(PersonalizedCourse)run.Layout;
   Check(replay.Seed==capturedSeed&&replay.positions.SequenceEqual(capturedContacts),"Restart preserves captured seed and final contacts despite next-seed change");
   CheckMarkers(run,replay);

   controller.HandleCommand(4);Check(controller.CurrentPhase==DevelopmentCourseController.Phase.Paused,"Rest menu");controller.HandleCommand(3);Check(controller.CurrentPhase==DevelopmentCourseController.Phase.Playing,"Resume menu");
   controller.RequestReturnToTitle(()=>returned=true);stage=6;
  }else if(stage==6&&returned){
   Check(!controller.courseView.IsPrepared&&controller.CurrentPhase==DevelopmentCourseController.Phase.Title,"Acknowledged return clears content");
   PersonalizedExperiment.EditorDefaultFixtureReader=null;returned=false;controller.HandleCommand(1);stage=8;
  }else if(stage==8&&controller.CurrentPhase==DevelopmentCourseController.Phase.Playing){
   var fresh=(PersonalizedCourse)run.Layout;
   Check(fresh.Seed==GeneratedCourseDevelopment.FixedSeed&&fresh.Seed!=capturedSeed,"New game captures a fresh selection");
   CheckMarkers(run,fresh);controller.RequestReturnToTitle(()=>returned=true);stage=9;
  }else if(stage==9&&returned){Finish(0);}
 }catch(Exception e){Debug.LogException(e);Finish(1);}}
 static void CheckMarkers(ExperimentalClimbRun run,PersonalizedCourse plan){
  int labels=run.Holds.Sum(h=>h.GetComponentsInChildren<TextMesh>(true).Count(t=>t.name=="Recommended hand"));
  int guides=run.GetComponentsInChildren<LineRenderer>(true).Count(l=>l.name=="Directional reach guide");
  Check(labels==(GeneratedCourseDevelopment.ShowHoldMarkers?plan.Count:0),"Hold labels follow code-only debug setting");
  Check(guides==(GeneratedCourseDevelopment.ShowHoldMarkers?plan.Pairs.Length:0),"Direction guides follow code-only debug setting");
 }
 static Vector3 left=new Vector3(-.3f,-.5f,.1f),right=new Vector3(.3f,-.5f,.1f);
 static ClimbHandFrame Frame(Vector3 p,double t)=>new ClimbHandFrame{tracked=true,gripKnown=true,squeezed=true,wrist=p,contact=p,measurementPalm=p,measurementPalmKnown=true,sourceTime=t};
 [Serializable] sealed class Fitted {public string schema="dyno-game-terrain-fixture/2",status="Unity final fitted contacts";public int seed;public float goalHeight,minimumSummitHeight;public Vector3 summitEdgeStart,summitEdgeEnd,summitLanding;public Hold[] holds;}
 [Serializable] sealed class Hold {public int id;public string role;public Vector3 contact;public Quaternion orientation;public Vector3[] corners;public Vector3 mount;public float localEndHeight,maxMotorHeight;}
 static void SaveFixture(ExperimentalClimbRun run,PersonalizedCourse p){
  string path=Environment.GetEnvironmentVariable("DYNO_GENERATED_FITTED");if(string.IsNullOrEmpty(path))return;
  var hs=new Hold[run.Count];var scenery=run.Holds[0].transform.parent;
  for(int i=0;i<hs.Length;i++){var contact=run.Holds[i].GetComponent<OrientedHoldContact>();var b=contact.LocalBounds;var corners=new Vector3[8];for(int n=0;n<8;n++)corners[n]=scenery.InverseTransformPoint(contact.transform.TransformPoint(b.center+Vector3.Scale(b.extents,new Vector3((n&1)==0?-1:1,(n&2)==0?-1:1,(n&4)==0?-1:1))));hs[i]=new Hold{id=i,role=p.Roles[i],contact=p.positions[i],orientation=p[i].rotation,corners=corners,mount=p.FacetFor(i).Center,localEndHeight=p.LocalEndHeights[i],maxMotorHeight=p.PullLimitFor(i)};}
  var back=controller.courseView.Backdrop;File.WriteAllText(path,JsonUtility.ToJson(new Fitted{seed=p.Seed,goalHeight=p.GoalHeight,minimumSummitHeight=run.MinimumSummitHeight,summitEdgeStart=back.SummitEdgeStart,summitEdgeEnd=back.SummitEdgeEnd,summitLanding=back.SummitLanding,holds=hs},true));
 }
 static void Finish(int code){PersonalizedExperiment.EditorDefaultFixtureReader=null;if(code==0)Debug.Log("GENERATED_PLAY_PASS fixture="+fixture+" upper="+PersonalizedExperiment.UpperDifficulty+" motor, all B, summit two hands, landing, pause, restart, title acknowledgment");GeneratedCourseDevelopment.FixedSeed=null;GeneratedCourseDevelopment.UseShortCourse=false;GeneratedCourseDevelopment.ShowHoldMarkers=false;SessionState.EraseBool(Key);EditorApplication.update-=Tick;EditorApplication.Exit(code);}
}
#endif
