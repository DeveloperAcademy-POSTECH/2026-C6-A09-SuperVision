#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using SuperVision.ReachData;
using SuperVision.ExperimentalClimb;
public static class PersonalizedCourseChecks {
    static int checks;
    static void Check(bool condition,string label){if(!condition)throw new Exception(label);checks++;}
    public static void Run() {
        var root=Path.GetFullPath(Path.Combine(Application.dataPath,"../.."));
        var data=ReachWorkspaceReader.ReadFile(Path.Combine(root,"DYNO unity/Assets/Scenes/PersonalizedSyntheticWorkspace.json"));
        var plan=new PersonalizedCourse(data,20261031,-.4f);
        Check(plan.Pairs.Length==6&&plan.Count==32,"Six challenges and twenty ordinary holds");
        Check(!PersonalizedCourse.MatchesDirection(Vector3.zero,ReachDirection.Up),"No movement has no direction");
        var duplicate=new PersonalizedCourse(data,20261031,-.4f);
        for(int i=0;i<plan.Count;i++)Check(plan[i].position==duplicate[i].position,"Reproducible course");
        foreach(ReachDirection direction in Enum.GetValues(typeof(ReachDirection)))for(int hand=0;hand<2;hand++)
            Check(plan.Pairs.Count(p=>p.Direction==direction&&p.RecommendedHand==hand)==1,"Balanced hand × direction");
        foreach(var pair in plan.Pairs) {
            Check(PersonalizedCourse.MatchesDirection(pair.Target-pair.ReferenceCenter,pair.Direction),"Target direction in measurement frame");
            Check(PersonalizedCourse.MatchesDirection(pair.Target-pair.PreparationEnd,pair.Direction),"Preparation-to-B movement direction");
            Check(pair.PlannedExtra>=pair.MinimumExtra&&pair.MinimumExtra>=.06f,"Additional reach after conservative contact allowance");
            Check(plan.RecommendedHands[pair.Preparation]==pair.RecommendedHand,"Prepare the B hand, not the A hand");
            Check(Vector3.Distance(plan.LocalTargets[pair.Preparation]-Vector3.up*.12f,pair.PreparationEnd)<.0001f,"Preparation endpoint after its pull");
            var region=data.GetArm(pair.RecommendedHand==0?"left":"right").assumedRegion;
            for(int sample=0;sample<=30;sample++) {
                var point=Vector3.Lerp(pair.PreparationEnd,pair.Target,sample/30f);point.z=-point.z;
                Check(AssumedReachRegionReader.Query(region,point,data.frame.id).State=="assumedReachable","Supported directional reach path");
            }
            Check(Mathf.Abs(plan[pair.A].position.y-pair.Cap-plan.EndHeight)<.0001f,"A contact ends at reference plane");
            Check(plan.RecommendedHands[pair.A]!=plan.RecommendedHands[pair.B],"Opposite recommendations");
            Check(Vector3.Distance(plan[pair.B].position-Vector3.up*pair.Cap,plan.LocalTargets[pair.B])<.0001f,"B is evaluated after A pull");
        }
        for(int i=0;i<plan.Count;i++)for(int j=i+1;j<plan.Count;j++)Check(Vector3.Distance(plan[i].position,plan[j].position)>=.125f,"No overlapping holds");
        foreach(int seed in new[]{7,42,20261104}) {var other=new PersonalizedCourse(data,seed,-.4f);Check(other.Pairs.Length==6,"Six directions across seeds");}
        data.schemaVersion=2;
        bool singleArmRejected=false;try{new PersonalizedCourse(data,1,-.4f);}catch(InvalidOperationException e){singleArmRejected=e.Message.Contains("환측 한쪽");}
        Check(singleArmRejected,"New affected-only protocol explains bilateral experiment requirement");data.schemaVersion=1;
        data.GetArm("left").workflowStatus="notStarted";
        bool rejected=false;try{new PersonalizedCourse(data,1,-.4f);}catch(InvalidOperationException){rejected=true;}Check(rejected,"Missing hand refused");
        data.GetArm("left").workflowStatus="completed";data.GetArm("left").assumedRegion.status="insufficient";
        rejected=false;try{new PersonalizedCourse(data,1,-.4f);}catch(InvalidOperationException){rejected=true;}Check(rejected,"Insufficient region refused");
        var gate=new ChallengeGate(new[]{new ChallengePair{A=0,B=1,Cap=.1f},new ChallengePair{A=2,B=3,Cap=.5f}});
        gate.Acquire(3);Check(gate.Limit==.1f&&!gate.Complete,"Future B acquisition cannot skip earlier cap");
        gate.Acquire(0);Check(gate.Limit==.1f,"A regrab cannot extend cap");gate.Acquire(1);Check(gate.Complete,"Early B accepted without A pull");
        var contacts=new Contacts();var grips=new Grips();var settings=new ClimbPrototypeSettings();
        var motor=new VerticalClimbMotor(settings,grips,contacts,3,2) {Challenge=new ChallengeGate(new[]{new ChallengePair{A=0,B=1,Cap=.1f}})};
        double now=0;float y=0;Action step=()=>{now+=.02;motor.Step(new ClimbHandFrame{tracked=true,wrist=new Vector3(0,y,0),contact=Vector3.zero,sourceTime=now},default,now);};
        for(int n=0;n<10;n++)step();for(int n=0;n<100;n++){y-=.002f;step();}
        Check(Mathf.Abs(motor.Height-.1f)<.0001f,"Cap clips pull crossing");
        motor.Suspend();for(int n=0;n<10;n++)step();for(int n=0;n<10;n++){y-=.002f;step();}
        Check(Mathf.Abs(motor.Height-.1f)<.0001f,"Pause/regrab preserves cap");
        grips.hold=1;step();Check(motor.Challenge.Complete,"Either-hand B counts");
        step();Check(Mathf.Abs(motor.Height-.1f)<.0001f,"No accumulated movement after unlocking");
        y-=.002f;step();Check(Mathf.Abs(motor.Height-.102f)<.0001f,"Only fresh pull earns rise");
        Debug.Log("PERSONALIZED_CHECKS_PASSED checks="+checks+" holds="+plan.Count+" height="+plan.GoalHeight);
    }
    sealed class Contacts:IClimbContacts { public int Count=>4;public float Height(int i)=>i;public float Distance(int i,Vector3 p)=>0; }
    sealed class Grips:IClimbGripProvider {
        public int hold=0;public int Held(int hand)=>hand==0?hold:-1;public ClimbRelease LastRelease(int hand)=>ClimbRelease.None;
        public void Step(int hand,ClimbHandFrame f,ClimbMotion m,IClimbContacts c){} public void Release(int hand,ClimbRelease reason){}public void Suspend(){}
    }
    public static void VerifyBatch(){try{Run();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
#endif
