using System;
using System.Collections;
using System.Reflection;
using SuperVision.CourseStart;
using UnityEditor;
using UnityEngine;
public static class PreparationPauseChecks
{
 static void Check(bool ok,string label) { if(!ok)throw new Exception(label); }
 static void SetPhase(DevelopmentCourseController c,DevelopmentCourseController.Phase phase) => typeof(DevelopmentCourseController).GetProperty("CurrentPhase").SetValue(c,phase);
 static void SetField(DevelopmentCourseController c,string field,object value) => typeof(DevelopmentCourseController).GetField(field,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(c,value);
 static double Clock(DevelopmentCourseController c) => (double)typeof(DevelopmentCourseController).GetProperty("PreparationNow",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c);
 static int steps;
 static IEnumerator Preparation(DevelopmentCourseController c,DevelopmentCourseController.Phase phase)
 {
  try { SetPhase(c,phase);steps++;yield return null;steps++;yield return null; }
  finally { steps+=10; }
 }
 public static void Run()
 {
  try {
   foreach(var phase in new[]{DevelopmentCourseController.Phase.Preparing,DevelopmentCourseController.Phase.Dissolving,DevelopmentCourseController.Phase.Calibrating,DevelopmentCourseController.Phase.Countdown,DevelopmentCourseController.Phase.Starting}) {
    var root=new GameObject("Preparation pause regression");
    var c=root.AddComponent<DevelopmentCourseController>();c.courseView=root.AddComponent<PlaceholderCourseView>();
    var wrapper=(IEnumerator)typeof(DevelopmentCourseController).GetMethod("RunPreparation",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(c,new object[]{Preparation(c,phase)});
    steps=0;Check(wrapper.MoveNext(),"Start preparation");
    c.HandleCommand(4);Check(c.CurrentPhase==DevelopmentCourseController.Phase.Paused,"Pause button must work before game: "+phase);
    double before=Clock(c);float remaining=c.RemainingSeconds;
    for(int i=0;i<60;i++){Check(wrapper.MoveNext(),"Paused wrapper survives");c.AdvanceSession(1);}
    Check(steps==1,"No preparation/reveal/countdown progress while paused");
    Check(Math.Abs(Clock(c)-before)<.001,"Preparation deadline clock frozen");
    Check(c.RemainingSeconds==remaining,"No game timer consumed");
    c.HandleCommand(3);Check(c.CurrentPhase==phase,"Resume returns to original stage, not Playing");
    Check(wrapper.MoveNext()&&steps==2,"Preparation continues once after resume");
    c.HandleCommand(4);((IDisposable)wrapper).Dispose();Check(steps==12,"Cancelled preparation disposed");
    c.ReturnToTitle();Check(c.CurrentPhase==DevelopmentCourseController.Phase.Title,"Title cleanup");
    UnityEngine.Object.DestroyImmediate(root);
   }
   var normal=new GameObject("Normal pause regression");var controller=normal.AddComponent<DevelopmentCourseController>();controller.courseView=normal.AddComponent<PlaceholderCourseView>();
   SetPhase(controller,DevelopmentCourseController.Phase.Playing);controller.HandleCommand(4);Check(controller.CurrentPhase==DevelopmentCourseController.Phase.Paused,"Playing pause");controller.HandleCommand(3);Check(controller.CurrentPhase==DevelopmentCourseController.Phase.Playing,"Playing resume");
   SetPhase(controller,DevelopmentCourseController.Phase.Dissolving);controller.Pause();Check(controller.CurrentPhase==DevelopmentCourseController.Phase.Dissolving,"Exit transition is not pausable");
   UnityEngine.Object.DestroyImmediate(normal);
   Debug.Log("PREPARATION_PAUSE_CHECKS_PASS all five pre-game stages freeze/resume/cancel; playing preserved");EditorApplication.Exit(0);
  } catch(Exception e) {Debug.LogException(e);EditorApplication.Exit(1);}
 }
}
