using System;
using UnityEngine;
using SuperVision.ExperimentalClimb;
class RopeTwoStepChecks {
    static void Check(bool ok,string what){if(!ok)throw new Exception(what);}
    sealed class Run {
        public RopeClimbMotor Motor=new RopeClimbMotor(6,.2f);
        public double Time=1;
        public Vector3 Wrist;
        public Vector3 Point(int i)=>Vector3.up*(i*.2f-Motor.Ascent);
        public void Frame(int hand,int target,float pull=0,bool tracked=true,bool repeat=false){
            if(!repeat){Time+=.02;Wrist+=Vector3.down*pull;}
            var f=new ClimbHandFrame{tracked=tracked,sourceTime=Time,wrist=Wrist,contact=Point(target)+Vector3.down*pull};
            Motor.Step(hand==0?f:default(ClimbHandFrame),hand==1?f:default(ClimbHandFrame),Time,Point);
        }
        public void Stroke(int hand,int target,int samples){
            float before=Motor.Ascent;Frame(hand,target);
            Check(Motor.Target==target&&Motor.Ascent==before,"acquisition moves body or rejects reachable knot");
            for(int i=0;i<samples;i++)Frame(hand,target,.02f);
        }
    }
    public static void Main(){
        foreach(int step in new[]{1,2}){
            var r=new Run();r.Stroke(0,step-1,step*10);
            Check(Math.Abs(r.Motor.Ascent-step*.2f)<.00001f&&r.Motor.Climbed==step,"stroke travel");
            Check(r.Motor.LastHand==0&&r.Motor.Hand<0,"stroke releases and alternates");
            r.Frame(0,step);Check(r.Motor.Hand<0,"same hand bypassed alternating rule");
            r.Frame(1,step);Check(r.Motor.Hand==1,"opposite hand rejected");
        }
        var release=new Run();release.Stroke(0,0,10);
        for(int i=0;i<15;i++)release.Frame(0,0,tracked:false);
        release.Frame(0,1);Check(release.Motor.Hand==0,"all-hands release must reset alternating lock");
        var skip=new Run();skip.Frame(0,2);Check(skip.Motor.Hand<0&&skip.Motor.Ascent==0,"three steps must not acquire");
        skip.Frame(0,1);skip.Frame(0,1,0,repeat:true);Check(skip.Motor.Ascent==0,"repeated frame moved");
        for(int i=0;i<12;i++)skip.Frame(0,1,.02f);
        Check(skip.Motor.Target==1&&Math.Abs(skip.Motor.Ascent-.24f)<.00001f,"two-step grip lost at intermediate knot");
        skip.Frame(0,1,tracked:false);float partial=skip.Motor.Ascent;
        skip.Frame(1,1);Check(skip.Motor.Ascent==partial,"regrab teleported partial stroke");
        for(int i=0;i<8;i++)skip.Frame(1,1,.02f);
        Check(Math.Abs(skip.Motor.Ascent-.4f)<.00001f,"partial two-step completion");
        skip.Stroke(0,3,20);skip.Stroke(1,5,20);
        Check(skip.Motor.Complete&&Math.Abs(skip.Motor.Ascent-1.2f)<.00001f,"final two-step landing");
        skip.Motor.Reset();Check(skip.Motor.Ascent==0&&skip.Motor.Hand<0&&skip.Motor.LastHand<0,"checkpoint reset");
        var last=new Run();last.Stroke(0,1,20);last.Stroke(1,3,20);last.Stroke(0,4,10);last.Stroke(1,5,10);
        Check(last.Motor.Complete,"last single step");
        var invalid=new Run();invalid.Frame(0,1);invalid.Frame(0,1,.2f);
        Check(invalid.Motor.Ascent==0&&invalid.Motor.Hand<0,"discontinuity earned travel");
        invalid.Frame(0,1);var stale=new ClimbHandFrame{tracked=true,sourceTime=invalid.Time,wrist=invalid.Wrist,contact=invalid.Point(1)};
        invalid.Motor.Step(stale,default(ClimbHandFrame),invalid.Time+.2,invalid.Point);
        Check(invalid.Motor.Hand<0&&invalid.Motor.Ascent==0,"stale tracking earned travel");
        invalid.Frame(0,1);invalid.Motor.Release();float paused=invalid.Motor.Ascent;invalid.Frame(1,1,.02f);
        Check(invalid.Motor.Ascent==paused,"resume acquisition earned travel");
        Console.WriteLine("ROPE_TWO_STEP_PASS: 1/2 steps, range, acquisition, partial release/regrab, alternating hands, last knot, checkpoint, repeated/stale/discontinuous tracking, resume");
    }
}
