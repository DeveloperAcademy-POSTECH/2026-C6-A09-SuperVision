#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
public static class TutorialTimerChecks {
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
