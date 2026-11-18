#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
[UnityEditor.InitializeOnLoad]
public static class TutorialTimerChecks {
 const string GrowthCheck = "DYNO.CheckpointHoldGrowthCheck";
 static ExperimentalClimbRun normalRun, growingRun;
 static double growthCheckDeadline;
 static TutorialTimerChecks() {
  if (UnityEditor.SessionState.GetBool(GrowthCheck,false)) UnityEditor.EditorApplication.update += CheckGrowth;
 }
 public static void RunHoldGrowth() {
  UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
  UnityEditor.SessionState.SetBool(GrowthCheck,true);
  UnityEditor.EditorApplication.EnterPlaymode();
 }
 static void CheckGrowth() {
  if (!UnityEditor.EditorApplication.isPlaying) return;
  try {
   if (normalRun == null) {
    var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
    ExperimentalClimbRun CreateRun(string name, bool growing) {
     var root = new GameObject(name);
     root.SetActive(false);
     var run = root.AddComponent<ExperimentalClimbRun>();
     var scenery = new GameObject("Scenery").transform;
     scenery.SetParent(root.transform,false);
     run.Initialize(prefab,scenery,new FloatingDemoCourse(false,true,false));
     if (growing) run.SetHoldGrowth(.12f);
     root.SetActive(true);
     return run;
    }
    normalRun = CreateRun("Baseline",false);
    growingRun = CreateRun("Reveal",true);
    growthCheckDeadline = UnityEditor.EditorApplication.timeSinceStartup + 30;
    return;
   }
   if (!normalRun.VisualsFitted || !growingRun.VisualsFitted) {
    Check(UnityEditor.EditorApplication.timeSinceStartup < growthCheckDeadline,"Hold fitting timed out");
    return;
   }
   bool sawGrowth = false;
   for (int i=0;i<normalRun.Holds.Count;i++) {
    var baseline = normalRun.Holds[i].transform;
    var growing = growingRun.Holds[i].transform;
    Check(Vector3.Distance(baseline.localScale,growing.localScale) < .0001f,"Growth changed the fitted root size");
    float partial = growing.Find("Visual").localScale.magnitude;
    float original = baseline.Find("Visual").localScale.magnitude;
    Check(partial <= original && !growingRun.IsHoldAvailable(i),"Growing hold exceeds its size or can be grabbed");
    sawGrowth |= partial > 0 && partial < original;
   }
   Check(sawGrowth,"At least one low hold should be growing");
   growingRun.SetHoldGrowth(0);
   foreach(var hold in growingRun.Holds)
    Check(hold.transform.Find("Visual").localScale == Vector3.zero,"Reveal starts at zero");
   growingRun.SetHoldGrowth(1);
   for (int i=0;i<normalRun.Holds.Count;i++) {
    var original = normalRun.Holds[i].transform.Find("Visual").localScale;
    var final = growingRun.Holds[i].transform.Find("Visual").localScale;
    // Feedback can slightly pulse the baseline after its ordinary Update.
    Check(Vector3.Distance(final,original) < original.magnitude * .02f && growingRun.IsHoldAvailable(i),
      "Reveal must restore the normal size and grab availability");
   }
   Debug.Log("HOLD_GROWTH257_PASS fitted scale matches baseline; zero to original visual size");
   UnityEditor.SessionState.EraseBool(GrowthCheck);
   UnityEditor.EditorApplication.Exit(0);
  } catch (Exception failure) {
   Debug.LogException(failure);
   UnityEditor.SessionState.EraseBool(GrowthCheck);
   UnityEditor.EditorApplication.Exit(1);
  }
 }
 static void Set(object target,string name,object value) {
  var flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  var p=target.GetType().GetProperty(name,flags);
  if(p!=null)p.SetValue(target,value);else target.GetType().GetField(name,flags).SetValue(target,value);
 }
 static void Check(bool value,string message){if(!value)throw new Exception(message);}
 public static void Run(){
  var root=new GameObject("Timer fixture");
  try {
   var view=root.AddComponent<PlaceholderCourseView>();var run=root.AddComponent<ExperimentalClimbRun>();
   var controller=root.AddComponent<DevelopmentCourseController>();controller.courseView=view;
   Set(view,"climbRun",run);Set(run,"Layout",new FloatingDemoCourse(false));
   Set(controller,"CurrentPhase",DevelopmentCourseController.Phase.Playing);
   int requests=0;bool completed=false;
   controller.CheckpointTutorialRequestOverride=()=>{requests++;return true;};
   controller.CheckpointTutorialCompleteOverride=()=>completed;
   controller.AdvanceSession(500);Check(controller.RemainingSeconds==180,"Tutorial rock must not consume time");
   var rope=root.AddComponent<DemoRopeTraverse>();var touch=root.AddComponent<CheckpointDioramaTouch>();
   Set(run,"Rope",rope);Set(rope,"CheckpointDiorama",touch);
   controller.AdvanceSession(1);
   Check(requests==1 && controller.CheckpointTutorialBlocking && run.IsPaused && !touch.Accepted,"Summit landing must block gameplay before diorama touch");
   controller.AdvanceSession(500);Check(controller.RemainingSeconds==180,"Popup must not consume time");
   controller.Pause();completed=true;controller.AdvanceSession(10);
   Check(!controller.CheckpointTutorialBlocking && controller.CurrentPhase==DevelopmentCourseController.Phase.Paused && run.IsPaused,"Closing tutorial must preserve manual pause");
   // Avoid normal resume setup: verify the actual timer after ordinary play resumes.
   Set(controller,"CurrentPhase",DevelopmentCourseController.Phase.Playing);controller.AdvanceSession(20);
   Check(controller.RemainingSeconds==180,"Dismissal alone must not start the timer");
   Set(touch,"Accepted",true);controller.AdvanceSession(1);
   Check(controller.RemainingSeconds==179 && !controller.CheckpointTutorialBlocking,"Only diorama touch starts the timer");
   Set(controller,"SystemSuspended",true);controller.AdvanceSession(20);
   Check(controller.RemainingSeconds==179,"System interruption freezes timer");
   Set(controller,"SystemSuspended",false);
   typeof(DevelopmentCourseController).GetMethod("TakePickup",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(controller,new object[]{0,100});
   Check(controller.RemainingSeconds==180,"Time pickup cap is three minutes");
   Debug.Log("TUTORIAL_TIMER257_PASS rock/summit/touch/popup/manual-pause/system-pause/item-cap");
  } finally {UnityEngine.Object.DestroyImmediate(root);}
 }
}
#endif
