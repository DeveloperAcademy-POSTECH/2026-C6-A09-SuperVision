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
        checks=0;
        var root=Path.GetFullPath(Path.Combine(Application.dataPath,"../.."));
        var data=ReachWorkspaceReader.ReadFile(Path.Combine(root,"DYNO unity/Assets/Scenes/PersonalizedSyntheticWorkspace.json"));
        var plan=new PersonalizedCourse(data,20261031,-.4f);
        Check(plan.Pairs.Length==4&&plan.Count>=48&&plan.ChoiceRows.Count==12,"Four upward challenges with three recoveries each");
        Check(!PersonalizedCourse.MatchesDirection(Vector3.zero,ReachDirection.Up),"No movement has no direction");
        var duplicate=new PersonalizedCourse(data,20261031,-.4f);
        for(int i=0;i<plan.Count;i++) {
            Check(plan[i].position==duplicate[i].position&&plan.RequiredChallenges[i]==duplicate.RequiredChallenges[i],"Reproducible placement and gates");
            Check(plan.LocalEndHeights[i]>=plan.EndHeight-.00001f,"No contact passes chest");
            Check(Mathf.Abs(plan[i].position.y-plan.PullLimitFor(i)-plan.LocalEndHeights[i])<.00001f,"Fixed endpoint matches supported boundary");
            var region=data.GetArm(plan.RecommendedHands[i]==0?"left":"right").assumedRegion;
            float pull=plan.PullLimitFor(i)-plan.ArrivalHeights[i];
            Check(pull>0,"Every arrival has remaining pull");
            for(int n=0;n<=20;n++) {
                var p=plan.LocalTargets[i]-Vector3.up*pull*(n/20f);p.z=-p.z;
                Check(AssumedReachRegionReader.Query(region,p,data.frame.id).State=="assumedReachable","Entire allowed stroke supported");
            }
        }
        Check(plan.LocalEndHeights.Any(y=>y>plan.EndHeight+.05f),"Boundary-limited near holds exist");
        foreach(int hand in new[]{0,1}) {
            var ordinary=plan.ChoiceRows.SelectMany(row=>row).Where(i=>plan.RecommendedHands[i]==hand).Select(i=>plan.LocalTargets[i]).ToArray();
            Check(ordinary.Max(p=>p.z)-ordinary.Min(p=>p.z)>.15f,"Both hands have substantial depth variation");
            Check(ordinary.Any(p=>p.z<.25f),"Both hands get nearby choices");
            Check(ordinary.Select(p=>new Vector2(p.x,p.z)).Distinct().Count()>5,"No repetitive fixed hand lane");
        }
        Check(plan.AlternateRoute.Count<plan.PrimaryRoute.Count,"Default course supports skipping complete ordinary steps");
        CheckRoutes(plan);
        foreach(ReachDirection direction in new[]{ReachDirection.Up,ReachDirection.UpForward})for(int hand=0;hand<2;hand++)
            Check(plan.Pairs.Count(p=>p.Direction==direction&&p.RecommendedHand==hand)==1,"Balanced hand and upward direction");
        foreach(var pair in plan.Pairs) {
            Check(pair.Target.y-pair.PreparationEnd.y>=.18f,"Upward reach from chest preparation");
            Check(pair.Target.y-plan.EndHeight>=PersonalizedCourse.MinimumChallengePull,"B provides a substantial chest stroke");
            Check(Mathf.Abs(pair.PreparationEnd.y-plan.EndHeight)<.0001f,"Preparation hand endpoint at chest");
            Check(PersonalizedCourse.MatchesDirection(pair.Target-pair.PreparationEnd,pair.Direction),"Planned preparation direction");
            Check(pair.PlannedExtra>=pair.MinimumExtra,"Additional reach exceeds surface allowance");
            Check(plan.RecommendedHands[pair.A]!=plan.RecommendedHands[pair.B],"Opposite hands recommended only");
            Check(pair.ReferenceHeight==plan.PullLimitFor(pair.A),"Challenge evaluated at A endpoint, not gated by it");
            var bRegion=data.GetArm(pair.RecommendedHand==0?"left":"right").assumedRegion;
            bool earlySupported=false;
            foreach(float shortfall in new[]{.01f,.02f,.04f}) {
                var early=pair.Target+Vector3.up*shortfall;bool supported=true;
                for(int n=0;n<=40;n++) {
                    var q=early-Vector3.up*(early.y-plan.EndHeight)*(n/40f);q.z=-q.z;
                    supported&=AssumedReachRegionReader.Query(bRegion,q,data.frame.id).State=="assumedReachable";
                }
                if(supported)earlySupported=true;
            }
            Check(earlySupported,"B can be reached before the complete A stroke and pulled into recovery");
            float next=plan.PullLimitFor(pair.B);
            for(int row=0;row<3;row++) {
                int id=pair.Recovery[row];
                Check(!plan.IsAvailable(id),"Recovery awaits B acquisition");
                Check(Vector3.Distance(pair.RecoveryStarts[row],plan.LocalTargets[id])<=PersonalizedCourse.RecoveryReach,"Recovery near physical hand endpoint");
                Check(Mathf.Abs(plan.ArrivalHeights[id]-next)<.0001f,"Recovery follows chest endpoint");next=plan.PullLimitFor(id);
                var region=data.GetArm(plan.RecommendedHands[id]==0?"left":"right").assumedRegion;
                for(int n=0;n<=20;n++) {
                    var p=Vector3.Lerp(pair.RecoveryStarts[row],plan.LocalTargets[id],n/20f);p.z=-p.z;
                    Check(AssumedReachRegionReader.Query(region,p,data.frame.id).State=="assumedReachable","Supported recovery connection");
                }
            }
            // Before B, usable holds can never lower B beyond its planned challenge position.
            int block=Array.IndexOf(plan.Pairs,pair);
            foreach(int id in Enumerable.Range(0,plan.Count).Where(i=>plan.RequiredChallenges[i]<=block&&i!=pair.B))
                Check(plan.PullLimitFor(id)<=pair.ReferenceHeight+.0001f,"No pre-B hold lowers challenge beyond reference");
        }
        var gate=new ChallengeGate(plan.Pairs);
        gate.Acquire(plan.Pairs[1].B);Check(!plan.Pairs[1].Completed,"Future B cannot skip current target");
        var first=plan.Pairs[0];gate.Acquire(first.B,1-first.RecommendedHand);
        Check(first.Completed&&first.Recovery.All(plan.IsAvailable),"B without A, either hand, opens recovery");
        Check(plan.Pairs.Skip(1).SelectMany(p=>p.Recovery).All(i=>!plan.IsAvailable(i)),"Other recoveries stay locked");
        Check(plan.IsAvailable(plan.Pairs[1].A)&&!plan.IsAvailable(plan.Pairs[2].A),"Only following block opens");
        int acquired=0;gate.Acquired+=(hold,hand)=>acquired++;gate.Acquire(first.B);Check(acquired==0,"Repeated completed B has no effect");
        foreach(var pair in plan.Pairs.Skip(1))gate.Acquire(pair.B);Check(gate.Complete,"All ordered B targets complete");
        for(int i=0;i<plan.Count;i++)for(int j=i+1;j<plan.Count;j++)Check(Vector3.Distance(plan[i].position,plan[j].position)>=.125f,"No overlapping contacts");
        foreach(int seed in new[]{7,42,20261104}) {var other=new PersonalizedCourse(data,seed,-.4f);Check(other.Pairs.Length==4,"Multiple seeds connect");CheckRoutes(other);}
        CheckMotor();
        data.schemaVersion=2;bool rejected=false;try{new PersonalizedCourse(data,1,-.4f);}catch(InvalidOperationException){rejected=true;}Check(rejected,"Single hand protocol refused");data.schemaVersion=1;
        data.GetArm("left").workflowStatus="notStarted";rejected=false;try{new PersonalizedCourse(data,1,-.4f);}catch(InvalidOperationException){rejected=true;}Check(rejected,"Missing hand refused");
        data.GetArm("left").workflowStatus="completed";data.GetArm("left").assumedRegion.status="insufficient";rejected=false;try{new PersonalizedCourse(data,1,-.4f);}catch(InvalidOperationException){rejected=true;}Check(rejected,"Insufficient region refused");
        Debug.Log("PERSONALIZED_CHECKS_PASSED checks="+checks+" holds="+plan.Count+" height="+plan.GoalHeight);
    }
    static void CheckRoutes(PersonalizedCourse plan) {
        Check(plan.PrimaryRoute.Select(s=>s.Hold).Except(plan.AlternateRoute.Select(s=>s.Hold)).Count()>=plan.ChoiceRows.Count/2,"Different ordinary routes available");
        Check(plan.PrimaryRoute.Count<plan.Count&&plan.AlternateRoute.Count<plan.Count,"Neither route requires all holds");
        foreach(var route in new[]{plan.PrimaryRoute,plan.AlternateRoute}) {
            float height=0;int required=0;
            foreach(var step in route) {
                int i=step.Hold,h=plan.RecommendedHands[i];
                Check(plan.RequiredChallenges[i]<=required,"Route cannot skip required B");
                Check(step.DepartureHeight>height&&step.DepartureHeight<=plan.PullLimitFor(i)+.00001f,"Planned partial departure within fixed limit");
                var region=plan.Input.GetArm(h==0?"left":"right").assumedRegion;
                int count=Mathf.CeilToInt((step.DepartureHeight-height)/.005f);
                for(int n=0;n<=count;n++) {
                    var p=plan.positions[i]-Vector3.up*Mathf.Lerp(height,step.DepartureHeight,n/(float)count);p.z=-p.z;
                    Check(AssumedReachRegionReader.Query(region,p,plan.Input.frame.id).State=="assumedReachable","Route support hold="+i+" height="+height+" point="+p+" departure="+step.DepartureHeight);
                }
                if(required<plan.Pairs.Length&&plan.Pairs[required].B==i)required++;
                height=step.DepartureHeight;
            }
            Check(required==4&&Mathf.Abs(height-plan.GoalHeight)<.00001f,"Both routes reach all B targets and summit");
        }
    }
    static void CheckMotor() {
        var contacts=new Contacts();var grips=new Grips{hold=2};var settings=new ClimbPrototypeSettings();
        var gate=new ChallengeGate(new[]{new ChallengePair{A=0,B=1}});
        var motor=new VerticalClimbMotor(settings,grips,contacts,3,.9f){Challenge=gate,PullLimit=contacts.Height};
        double now=0;float y=0;
        Action step=()=>{now+=.02;motor.Step(new ClimbHandFrame{tracked=true,wrist=new Vector3(0,y,0),contact=Vector3.zero,sourceTime=now},default,now);};
        Action<int> pull=n=>{for(int i=0;i<n;i++){y-=.002f;step();}};
        for(int n=0;n<10;n++)step();pull(100);Check(Mathf.Abs(motor.Height-.05f)<.00001f,"Ordinary contact caps at chest");
        motor.Suspend();grips.hold=2;for(int n=0;n<10;n++)step();pull(25);Check(Mathf.Abs(motor.Height-.05f)<.00001f,"Regrab and pause do not renew allowance");
        grips.hold=0;step();pull(20);float partial=motor.Height;
        Check(partial>.05f&&partial<.2f,"Partial A pull");
        y-=1;step();Check(motor.Height==partial,"Discontinuous input earns nothing");
        motor.Suspend();for(int n=0;n<10;n++)step();grips.hold=1;step();
        Check(gate.Complete&&motor.Height==partial,"Partial A then B immediately accepted, no acquisition jump");
        pull(250);Check(Mathf.Abs(motor.Height-.5f)<.00001f,"B also stops at chest");
        grips.hold=0;step();pull(20);Check(Mathf.Abs(motor.Height-.5f)<.00001f,"Old lower hold cannot lower or raise player");
        grips.hold=3;step();Check(Mathf.Abs(motor.Height-.5f)<.00001f,"No stored overshoot on next grip");pull(220);Check(motor.Completed&&motor.Height==.9f,"Final endpoint completion");
        var dual=new Grips{hold=2,rightHold=0};var dm=new VerticalClimbMotor(settings,dual,contacts,3,.9f){PullLimit=contacts.Height};float leftY=0,rightY=0;
        Action ds=()=>{now+=.02;dm.Step(new ClimbHandFrame{tracked=true,wrist=new Vector3(0,leftY,0),sourceTime=now},new ClimbHandFrame{tracked=true,wrist=new Vector3(0,rightY,0),sourceTime=now},now);};
        for(int n=0;n<10;n++)ds();for(int n=0;n<120;n++){rightY-=.002f;ds();}
        Check(Mathf.Abs(dm.Height-.2f)<.00001f,"Dual support obeys owner chest limit");
        dual.hold=3;ds();float before=dm.Height;ds();Check(dm.Height==before,"Support switch does not reward sample");
        for(int n=0;n<20;n++){leftY-=.002f;ds();}Check(dm.Owner==0&&dm.Height>before,"New support can pull after exhausted hand");
        // Default courses have no endpoint policy injected.
        var ordinary=new VerticalClimbMotor(settings,new Grips{hold=2},contacts,3,.9f);now=0;y=0;
        for(int n=0;n<100;n++){now+=.02;y-=.002f;ordinary.Step(new ClimbHandFrame{tracked=true,wrist=new Vector3(0,y,0),sourceTime=now},default,now);}
        Check(ordinary.Height>.05f,"Non-experiment motor remains uncapped by chest");
    }
    sealed class Contacts:IClimbContacts { public int Count=>4;public float Height(int i)=>new[]{.2f,.5f,.05f,.9f}[i];public float Distance(int i,Vector3 p)=>0; }
    sealed class Grips:IClimbGripProvider {
        public int hold=0,rightHold=-1;public int Held(int hand)=>hand==0?hold:rightHold;public ClimbRelease LastRelease(int hand)=>ClimbRelease.None;
        public void Step(int hand,ClimbHandFrame f,ClimbMotion m,IClimbContacts c){} public void Release(int hand,ClimbRelease reason){if(hand==0)hold=-1;else rightHold=-1;}public void Suspend(){}
    }
    public static void VerifyBatch(){try{AssumedReachRegionChecks.Run(Path.GetFullPath(Path.Combine(Application.dataPath,"../..","Docs/ReachWorkspaceExamples")));Run();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
}
#endif
