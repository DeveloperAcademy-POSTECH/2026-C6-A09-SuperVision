#if UNITY_EDITOR
using System;using System.IO;using System.Linq;using UnityEngine;using UnityEditor;using SuperVision.ReachData;using SuperVision.ExperimentalClimb;
public static class GeneratedCourseChecks {
 static int checks;static void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
 public static void Verify(){
  Check(new GeneratedCourseSettings().upper,"Ordinary configuration defaults to long");
  Check(!GeneratedCourseDevelopment.UseShortCourse&&!GeneratedCourseDevelopment.ShowHoldMarkers,"Shipping debug controls are disabled");
  for(int i=0;i<100;i++)Check(new[]{1,7,42,73,97}.Contains(GeneratedCourseDevelopment.NextSeed()),"Random choice stays inside the five authored patterns");
  foreach(string fixture in new[]{"wide","narrow","asymmetric"})foreach(bool upper in new[]{false,true}) {
   var input=ReachWorkspaceReader.Read(Resources.Load<TextAsset>("GeneratedWorkspaces/"+fixture).text);
   foreach(int seed in new[]{1,7,42,73,97,20261031}) {
    var plan=new PersonalizedCourse(input,seed,new GeneratedCourseSettings{upper=upper});
    Check(plan.Pairs.Length==(upper?6:3),"Challenge count grows with length");
    Check(Mathf.Abs(plan.GoalHeight-(upper?10.584f:5.292f))<.00001f,"Configured goal");
    Check(plan.EndHeight==-.4f,"Fixed captured eye minus 40cm");
    Check(plan.Roles.Where((s,i)=>(s=="normal"||s=="option")&&Mathf.Abs(plan.positions[i].x)<.12f).Count()>=6,"Central choices");
    foreach(var pair in plan.Pairs){Check(Vector3.Dot((plan.positions[pair.B]-plan.positions[pair.A]).normalized,pair.UnitDirection)>.99999f,"Preserve A→B direction");Check(pair.Recovery.Length>=1&&pair.Recovery.Length<=2,"One or two recoveries");}
    foreach(var route in new[]{plan.PrimaryRoute,plan.AlternateRoute}) {
     float body=0;int b=0;
     foreach(var step in route) {
      Check(plan.RequiredChallenges[step.Hold]<=b,"Ordered B only");
      if(b<plan.Pairs.Length&&plan.Pairs[b].B==step.Hold)b++;
      Check(step.DepartureHeight>=body&&step.DepartureHeight<=plan.PullLimitFor(step.Hold)+.00001f,"Partial supported departure");
      var query=new AssumedReachRegionReader.PreparedQueries(input.GetArm(step.Hand==0?"left":"right").assumedRegion);
      int samples=Mathf.Max(1,Mathf.CeilToInt((step.DepartureHeight-body)/.003f));
      for(int n=0;n<=samples;n++){var p=plan.positions[step.Hold]-Vector3.up*Mathf.Lerp(body,step.DepartureHeight,n/(float)samples);p.z=-p.z;Check(query.Query(p,input.frame.id).State=="assumedReachable","Supported route");}
      body=step.DepartureHeight;
     }
     Check(b==plan.Pairs.Length&&Mathf.Abs(body-plan.GoalHeight)<.00001f,"All B and exact ordinary goal");
    }
   }
  }
  bool rejected=false;try{new PersonalizedCourse(ReachWorkspaceReader.Read(Resources.Load<TextAsset>("GeneratedWorkspaces/insufficient").text),7,new GeneratedCourseSettings());}catch(InvalidOperationException){rejected=true;}
  Check(rejected,"Insufficient never replaced with dummy");
  Debug.Log("GENERATED_COURSE_CHECKS_PASS checks="+checks);
 }
 public static void Run(){try{Verify();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
#endif
