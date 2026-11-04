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
        Check(plan.Pairs.Length==4&&plan.Count==34,"Four upward challenges with recovery holds");
        Check(!PersonalizedCourse.MatchesDirection(Vector3.zero,ReachDirection.Up),"No movement has no direction");
        var duplicate=new PersonalizedCourse(data,20261031,-.4f);
        for(int i=0;i<plan.Count;i++)Check(plan[i].position==duplicate[i].position,"Reproducible course");
        foreach(ReachDirection direction in new[]{ReachDirection.Up,ReachDirection.UpForward})for(int hand=0;hand<2;hand++)
            Check(plan.Pairs.Count(p=>p.Direction==direction&&p.RecommendedHand==hand)==1,"Balanced hand × direction");
        foreach(var pair in plan.Pairs) {
            Check(pair.Direction!=ReachDirection.Forward&&pair.Target.y-pair.PreparationEnd.y>=.18f,"Meaningful upward reach");
            Check(pair.ExitPull>=PersonalizedCourse.MinimumChallengePull&&pair.ExitPull<=.48f,"Long supported B pull");
            Check(pair.Recovery.Length==3,"Three recovery holds per challenge");
            for(int row=0;row<pair.Recovery.Length;row++) {
                int id=pair.Recovery[row];
                Check(!plan.IsAvailable(id),"Recovery locked before B");
                Check(Vector3.Distance(pair.RecoveryStarts[row],plan.LocalTargets[id])<=PersonalizedCourse.RecoveryReach,"Recovery near that hand's prior endpoint");
                Check(Mathf.Abs(plan.ArrivalHeights[id]-(pair.Cap+pair.ExitPull+row*PersonalizedCourse.RecoveryPull))<.0001f,"Recovery after long pull");
                var recoveryRegion=data.GetArm(plan.RecommendedHands[id]==0?"left":"right").assumedRegion;
                for(int sample=0;sample<=20;sample++) {
                    var q=Vector3.Lerp(pair.RecoveryStarts[row],plan.LocalTargets[id],sample/20f);q.z=-q.z;
                    Check(AssumedReachRegionReader.Query(recoveryRegion,q,data.frame.id).State=="assumedReachable","Supported recovery reach");
                }
            }
            Check(PersonalizedCourse.MatchesDirection(pair.Target-pair.ReferenceCenter,pair.Direction),"Target direction in measurement frame");
            Check(PersonalizedCourse.MatchesDirection(pair.Target-pair.PreparationEnd,pair.Direction),"Preparation-to-B movement direction");
            Check(pair.PlannedExtra>=pair.MinimumExtra&&pair.MinimumExtra>=.06f,"Additional reach after conservative contact allowance");
            Check(plan.RecommendedHands[pair.Preparation]==pair.RecommendedHand,"Prepare the B hand, not the A hand");
            Check(Vector3.Distance(plan.LocalTargets[pair.Preparation]-Vector3.up*.12f,pair.PreparationEnd)<.0001f,"Preparation endpoint after its pull");
            var region=data.GetArm(pair.RecommendedHand==0?"left":"right").assumedRegion;
            for(int sample=0;sample<=30;sample++) {
                var point=Vector3.Lerp(pair.PreparationEnd,pair.Target,sample/30f);point.z=-point.z;
                Check(AssumedReachRegionReader.Query(region,point,data.frame.id).State=="assumedReachable","Supported directional reach path");
                var pulled=pair.Target-Vector3.up*pair.ExitPull*(sample/30f);pulled.z=-pulled.z;
                Check(AssumedReachRegionReader.Query(region,pulled,data.frame.id).State=="assumedReachable","Long B pull remains supported");
            }
            Check(Mathf.Abs(plan[pair.A].position.y-pair.Cap-plan.EndHeight)<.0001f,"A contact ends at reference plane");
            Check(plan.RecommendedHands[pair.A]!=plan.RecommendedHands[pair.B],"Opposite recommendations");
            Check(Vector3.Distance(plan[pair.B].position-Vector3.up*pair.Cap,plan.LocalTargets[pair.B])<.0001f,"B is evaluated after A pull");
        }
        var recoveryGate=new ChallengeGate(plan.Pairs);
        recoveryGate.Acquire(plan.Pairs[0].B,1-plan.Pairs[0].RecommendedHand);
        Check(!plan.Pairs[0].Completed&&plan.Pairs[0].Recovery.All(i=>!plan.IsAvailable(i)),"Early B does not unlock recovery");
        var first=plan.Pairs[0];
        Check(Mathf.Abs(recoveryGate.LimitFor(first.Preparation)-first.AStart)<.0001f,"Ordinary holds reserve A stroke");
        recoveryGate.RecordPull(first.A,first.AStart,first.Cap);
        recoveryGate.Acquire(first.B,1-first.RecommendedHand);
        Check(plan.Pairs[0].Recovery.All(plan.IsAvailable),"Either-hand B unlocks its recovery");
        Check(plan.Pairs.Skip(1).SelectMany(p=>p.Recovery).All(i=>!plan.IsAvailable(i)),"Other recovery blocks stay locked");
        for(int i=0;i<plan.Count;i++)for(int j=i+1;j<plan.Count;j++)Check(Vector3.Distance(plan[i].position,plan[j].position)>=.125f,"No overlapping holds");
        foreach(int seed in new[]{7,42,20261104}) {var other=new PersonalizedCourse(data,seed,-.4f);Check(other.Pairs.Length==4,"Four upward challenges across seeds");}
        data.schemaVersion=2;
        bool singleArmRejected=false;try{new PersonalizedCourse(data,1,-.4f);}catch(InvalidOperationException e){singleArmRejected=e.Message.Contains("환측 한쪽");}
        Check(singleArmRejected,"New affected-only protocol explains bilateral experiment requirement");data.schemaVersion=1;
        data.GetArm("left").workflowStatus="notStarted";
        bool rejected=false;try{new PersonalizedCourse(data,1,-.4f);}catch(InvalidOperationException){rejected=true;}Check(rejected,"Missing hand refused");
        data.GetArm("left").workflowStatus="completed";data.GetArm("left").assumedRegion.status="insufficient";
        rejected=false;try{new PersonalizedCourse(data,1,-.4f);}catch(InvalidOperationException){rejected=true;}Check(rejected,"Insufficient region refused");
        var gate=new ChallengeGate(new[]{new ChallengePair{A=0,B=1,AStart=.2f,Cap=.4f},new ChallengePair{A=2,B=3,AStart=.6f,Cap=.8f}});
        gate.Acquire(3);Check(!gate.Pairs[1].Completed,"Future B cannot skip current set");
        gate.Acquire(1);Check(!gate.Pairs[0].Completed,"B needs A pull");
        gate.RecordPull(2,0,.4f);Check(gate.Pairs[0].APullProgress==0,"Other holds cannot earn A progress");
        gate.RecordPull(0,0,.2f);Check(gate.Pairs[0].APullProgress==0,"Early A approach ascent is not reserved stroke");
        gate.RecordPull(0,.2f,.3f);Check(!gate.Pairs[0].AReady&&Mathf.Abs(gate.LimitFor(3)-.3f)<.0001f,"Partial A reserves remaining stroke");
        gate.RecordPull(0,.3f,.4f);Check(gate.Pairs[0].AReady&&!gate.Pairs[0].Completed,"A endpoint alone does not complete B");
        gate.Acquire(1,1);Check(gate.Pairs[0].Completed&&!gate.Complete,"Either hand accepted after A");
        gate.RecordPull(2,.6f,.8f);gate.Acquire(3,0);Check(gate.Complete,"Ordered A then B completes both sets");
        var contacts=new Contacts();var grips=new Grips{hold=2};var settings=new ClimbPrototypeSettings();
        var motor=new VerticalClimbMotor(settings,grips,contacts,3,2) {Challenge=new ChallengeGate(new[]{new ChallengePair{A=0,B=1,AStart=.05f,Cap=.15f}})};
        double now=0;float y=0;Action step=()=>{now+=.02;motor.Step(new ClimbHandFrame{tracked=true,wrist=new Vector3(0,y,0),contact=Vector3.zero,sourceTime=now},default,now);};
        for(int n=0;n<10;n++)step();for(int n=0;n<100;n++){y-=.002f;step();}
        Check(Mathf.Abs(motor.Height-.05f)<.0001f,"Ordinary pull stops at A start");
        grips.hold=1;step();for(int n=0;n<20;n++){y-=.002f;step();}
        Check(!motor.Challenge.Complete&&Mathf.Abs(motor.Height-.05f)<.0001f,"Early B cannot bypass reserved A stroke");
        grips.hold=0;step();for(int n=0;n<20;n++){y-=.002f;step();}
        float partial=motor.Challenge.Pairs[0].APullProgress;
        Check(partial>0&&partial<.1f&&!motor.Challenge.Pairs[0].AReady,"A earns only actual accepted rise");
        y-=1;step();Check(motor.Challenge.Pairs[0].APullProgress==partial,"Discontinuous input earns no A progress");
        motor.Suspend();for(int n=0;n<10;n++)step();
        Check(motor.Challenge.Pairs[0].APullProgress==partial,"Pause/regrab preserves earned A progress");
        for(int n=0;n<100;n++){y-=.002f;step();}
        Check(Mathf.Abs(motor.Height-.15f)<.0001f&&motor.Challenge.Pairs[0].AReady,"A crossing clips to endpoint and enables B");
        grips.hold=1;step();Check(motor.Challenge.Complete,"Fresh B grip after A counts");
        step();Check(Mathf.Abs(motor.Height-.15f)<.0001f,"No accumulated movement after unlocking");
        y-=.002f;step();Check(Mathf.Abs(motor.Height-.152f)<.0001f,"Only fresh pull earns rise");
        // An early B/preparation grip can stay higher than A. The reserved A stroke owns motion.
        var dualGrips=new Grips{hold=1,rightHold=0};var dualGate=new ChallengeGate(new[]{new ChallengePair{A=0,B=1,Cap=.1f}});
        var dualMotor=new VerticalClimbMotor(settings,dualGrips,contacts,3,2){Challenge=dualGate};
        float rightY=0;
        Action dualStep=()=>{now+=.02;dualMotor.Step(new ClimbHandFrame{tracked=true,wrist=Vector3.zero,contact=Vector3.zero,sourceTime=now},new ClimbHandFrame{tracked=true,wrist=new Vector3(0,rightY,0),contact=Vector3.zero,sourceTime=now},now);};
        for(int n=0;n<10;n++)dualStep();
        for(int n=0;n<20;n++){rightY-=.002f;dualStep();}
        Check(dualMotor.Owner==1&&dualGate.Pairs[0].APullProgress>0,"A owns its stroke even below a held preparation/B hold");
        for(int n=0;n<80;n++){rightY-=.002f;dualStep();}
        Check(dualGate.Pairs[0].AReady&&!dualGate.Complete,"Held early B never auto-passes on actual A endpoint");
        dualGrips.hold=-1;dualStep();dualGrips.hold=1;dualStep();Check(dualGate.Complete,"Release and fresh B grip recognized");
        Debug.Log("PERSONALIZED_CHECKS_PASSED checks="+checks+" holds="+plan.Count+" height="+plan.GoalHeight);
    }
    sealed class Contacts:IClimbContacts { public int Count=>4;public float Height(int i)=>i;public float Distance(int i,Vector3 p)=>0; }
    sealed class Grips:IClimbGripProvider {
        public int hold=0,rightHold=-1;public int Held(int hand)=>hand==0?hold:rightHold;public ClimbRelease LastRelease(int hand)=>ClimbRelease.None;
        public void Step(int hand,ClimbHandFrame f,ClimbMotion m,IClimbContacts c){} public void Release(int hand,ClimbRelease reason){if(hand==0)hold=-1;else rightHold=-1;}public void Suspend(){}
    }
    public static void VerifyBatch(){try{AssumedReachRegionChecks.Run(Path.GetFullPath(Path.Combine(Application.dataPath,"../..","Docs/ReachWorkspaceExamples")));Run();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
#endif
