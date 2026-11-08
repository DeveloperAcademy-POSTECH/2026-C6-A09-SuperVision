#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;
using SuperVision.ExperimentalClimb;

// Called after actual prefab contact fitting by GeneratedCoursePlayChecks.
public static class StartupInteractionChecks {
    sealed class Contact : IClimbContacts {
        public int Count=>2;
        public float Height(int hold)=>hold;
        public float Distance(int hold,Vector3 point)=>hold==0?0:float.PositiveInfinity;
    }
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    public static void Verify(ExperimentalClimbRun run,PersonalizedCourse plan) {
        int[] formerlyLocked=Enumerable.Range(0,plan.Count).Where(i=>!plan.IsAvailable(i)).ToArray();
        Check(formerlyLocked.Length>0,"Fixture has holds beyond uncompleted B");
        foreach(int i in formerlyLocked)
            Check(run.Distance(i,run.transform.InverseTransformPoint(run.Holds[i].transform.parent.TransformPoint(plan.positions[i])))<.001f,"Uncompleted B cannot lock fitted hold contact");
        Check(plan.Pairs.All(p=>!p.Completed),"Contact queries cannot complete challenges");
        Check(float.IsPositiveInfinity(run.Distance(-1,Vector3.zero))&&float.IsPositiveInfinity(run.Distance(plan.Count,Vector3.zero)),"Invalid contact index stays unavailable");
        int target=Enumerable.Range(0,plan.Count).First(i=>plan.PullLimitFor(i)+.30f<plan.GoalHeight);
        float original=plan.PullLimitFor(target),limit=run.RuntimePullLimitFor(target);
        Check(Mathf.Abs(limit-original-.30f)<.00001f,"Runtime adds exactly 30cm without altering planner endpoint");
        var settings=new ClimbPrototypeSettings{autoGrab=true,stableSeconds=0};
        var motor=new VerticalClimbMotor(settings,new PrototypeGripProvider(settings),new Contact(),1,plan.GoalHeight);
        motor.PullLimit=_=>run.RuntimePullLimitFor(target);
        double t=1;float y=0;
        for(int n=0;n<Mathf.CeilToInt((limit+.3f)/.005f)+10;n++) {
            motor.Step(new ClimbHandFrame{tracked=true,gripKnown=true,squeezed=true,wrist=new Vector3(0,y,0),contact=Vector3.zero,sourceTime=t},default,t);
            t+=.02;y-=.005f;
        }
        Check(Mathf.Abs(motor.Height-limit)<.0001f&&motor.Height>original+.299f,"Real motor crosses old endpoint and stops at extended endpoint");
        Check(plan.PullLimitFor(target)==original,"Planner endpoint remains unchanged");
        Check(Enumerable.Range(0,plan.Count).All(i=>run.RuntimePullLimitFor(i)<=plan.GoalHeight),"Runtime allowance never exceeds overall goal");
        Debug.Log("STARTUP_INTERACTION_CHECKS_PASS lockedContacts="+formerlyLocked.Length+" extraPull="+(limit-original));
    }
}
#endif
