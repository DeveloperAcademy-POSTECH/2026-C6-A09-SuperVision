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
    static void BottomSample(Run r,int hand,float offset,float pull,bool tracked=true,float sideways=0) {
        r.Time+=.02;r.Wrist+=Vector3.down*pull;
        var f=new ClimbHandFrame{tracked=tracked,sourceTime=r.Time,wrist=r.Wrist,
            contact=r.Point(0)+new Vector3(sideways,RopeClimbMotor.BottomCenterOffset(.2f)+offset-pull,0)};
        r.Motor.Step(hand==0?f:default(ClimbHandFrame),hand==1?f:default(ClimbHandFrame),r.Time,r.Point);
    }
    static void BottomChecks(){
        foreach(int hand in new[]{0,1}) foreach(float offset in new[]{-.08f,0,.08f}) {
            var r=new Run();
            BottomSample(r,hand,offset,0);Check(r.Motor.Hand==hand&&r.Motor.Target==6&&r.Motor.Ascent==0,"bottom acquisition failed or teleported");
            for(int i=0;i<5;i++)BottomSample(r,hand,offset,.02f);
            Check(Math.Abs(r.Motor.Ascent-.1f)<.00001f,"bottom pull failed");
            BottomSample(r,hand,offset,0,false);BottomSample(r,hand,offset,0);Check(r.Motor.Hand==hand&&Math.Abs(r.Motor.Ascent-.1f)<.00001f,"bottom partial regrab failed");
            for(int i=0;i<55;i++)BottomSample(r,hand,offset,.02f);
            Check(r.Motor.Complete,"bottom continuous pull did not finish");
            r.Motor.Reset();BottomSample(r,hand,offset,0,true,.10f);Check(r.Motor.Hand<0,"bottom sideways empty space acquired");
            BottomSample(r,hand,offset,0);BottomSample(r,hand,offset,0,true,.20f);Check(r.Motor.Hand<0&&r.Motor.Ascent==0,"bottom sideways exit failed");
        }
        Console.WriteLine("ROPE_BOTTOM_PASS both hands, full 16cm segment, acquisition without travel, partial regrab, continuous completion, sideways rejection/release");
    }
    static void TopSample(Run r,int hand,float offset,float pull,bool tracked=true,float sideways=0) {
        r.Time+=.02;r.Wrist+=Vector3.down*pull;
        var f=new ClimbHandFrame{tracked=tracked,sourceTime=r.Time,wrist=r.Wrist,
            contact=r.Point(5)+new Vector3(sideways,RopeClimbMotor.TopCenterOffset(.2f)+offset-pull,0)};
        r.Motor.Step(hand==0?f:default(ClimbHandFrame),hand==1?f:default(ClimbHandFrame),r.Time,r.Point);
    }
    static void TopChecks(){
        foreach(int hand in new[]{0,1}) foreach(float offset in new[]{-.06f,0,.06f}) {
            var r=new Run();TopSample(r,hand,offset,0);Check(r.Motor.Hand<0&&r.Motor.Ascent==0,"top cannot skip entire rope");
            r.Stroke(0,0,40);r.Motor.Release();float before=r.Motor.Ascent;
            TopSample(r,hand,offset,0,true,.10f);Check(r.Motor.Hand<0,"top sideways empty space acquired");
            TopSample(r,hand,offset,0);Check(r.Motor.Hand==hand&&r.Motor.Target==7&&r.Motor.Ascent==before,"top acquisition failed or teleported");
            TopSample(r,hand,offset,0,true,.20f);Check(r.Motor.Hand<0&&r.Motor.Ascent==before,"top side exit changed progress");
            TopSample(r,hand,offset,0);
            TopSample(r,hand,offset,.02f);TopSample(r,hand,offset,.02f);
            TopSample(r,hand,offset,0,false);before=r.Motor.Ascent;
            TopSample(r,hand,offset,0);Check(r.Motor.Hand==hand&&r.Motor.Ascent==before,"top partial regrab failed");
            for(int i=0;i<20;i++)TopSample(r,hand,offset,.02f);
            Check(r.Motor.Complete&&r.Motor.Hand<0&&Math.Abs(r.Motor.Ascent-1.2f)<.00001f,"top completion must clamp to same height");
        }
        Console.WriteLine("ROPE_TOP_PASS both hands/full segment, no early skip or acquisition travel, partial regrab, side rejection, completion clamp");
    }
    static void HandoffChecks(){
        foreach (int first in new[]{0,1}) {
            var r = new Run();
            r.Stroke(first,0,5);
            float before = r.Motor.Ascent;
            var lower = new ClimbHandFrame {tracked=true,wrist=r.Wrist,contact=r.Point(0)};
            var upper = new ClimbHandFrame {tracked=true,wrist=Vector3.up*.4f};
            for (int step=0;step<4;step++) {
                r.Time+=.02;
                lower.sourceTime=upper.sourceTime=r.Time;
                upper.contact=r.Point(step==0 ? 0 : 1);
                if (step==1) upper.sourceTime-=.2;
                if (step==3) {
                    upper.wrist+=Vector3.down*.02f;
                    upper.contact+=Vector3.down*.02f;
                }
                r.Motor.Step(first==0 ? lower : upper,first==0 ? upper : lower,r.Time,r.Point);
                Check(r.Motor.Hand==(step<2 ? first : 1-first),"same knot, stale hand or lower hand stole grip");
                Check(Math.Abs(r.Motor.Ascent-before-(step==3 ? .02f : 0))<.00001f,"handoff changed pull distance");
            }
        }
        Console.WriteLine("ROPE_HANDOFF_PASS both directions, same knot, stale hand, no acquisition travel, held lower hand");
    }
    public static void Main(){
        HandoffChecks();
        TopChecks();
        BottomChecks();
        foreach(int target in new[]{0,1}){
            var r=new Run();r.Stroke(0,target,30);
            Check(Math.Abs(r.Motor.Ascent-.6f)<.00001f&&r.Motor.Climbed==3,"long stroke from either knot");
            Check(r.Motor.Hand==0&&r.Motor.Target==target,"60cm must not break grip");
            for(int i=0;i<30;i++)r.Frame(0,target,.02f);
            Check(r.Motor.Complete&&r.Motor.Hand<0,"uninterrupted stroke finishes rope");
        }
        var release=new Run();release.Stroke(0,0,30);
        for(int i=0;i<15;i++)release.Frame(0,0,tracked:false);
        release.Frame(0,3);Check(release.Motor.Hand==0,"all-hands release must reset alternating lock");
        var skip=new Run();skip.Frame(0,2);Check(skip.Motor.Hand<0&&skip.Motor.Ascent==0,"three steps must not acquire");
        skip.Frame(0,1);skip.Frame(0,1,0,repeat:true);Check(skip.Motor.Ascent==0,"repeated frame moved");
        for(int i=0;i<12;i++)skip.Frame(0,1,.02f);
        Check(skip.Motor.Target==1&&Math.Abs(skip.Motor.Ascent-.24f)<.00001f,"grip lost at intermediate knot");
        for(int cycle=0;cycle<3;cycle++){
            for(int i=0;i<5;i++)skip.Frame(0,1,-.02f);
            Check(Math.Abs(skip.Motor.Ascent-.24f)<.00001f,"relaxation lost ascent");
            for(int i=0;i<5;i++)skip.Frame(0,1,.02f);
            Check(Math.Abs(skip.Motor.Ascent-.24f)<.00001f,"oscillation earned duplicate ascent");
        }
        skip.Frame(0,1,.02f);Check(Math.Abs(skip.Motor.Ascent-.26f)<.00001f,"new lowest position must earn travel");
        skip.Frame(0,1,tracked:false);float partial=skip.Motor.Ascent;
        skip.Frame(1,1);Check(skip.Motor.Ascent==partial,"regrab teleported partial stroke");
        for(int i=0;i<30;i++)skip.Frame(1,1,.02f);
        Check(Math.Abs(skip.Motor.Ascent-.86f)<.00001f,"partial regrab long stroke");
        skip.Frame(1,1,tracked:false);
        skip.Stroke(0,4,17);
        Check(skip.Motor.Complete&&Math.Abs(skip.Motor.Ascent-1.2f)<.00001f,"final stroke clamps to summit");
        skip.Motor.Reset();Check(skip.Motor.Ascent==0&&skip.Motor.Hand<0&&skip.Motor.LastHand<0,"checkpoint reset");
        var fast=new Run();fast.Frame(0,0);
        // Valid fast sample plus an initial contact offset exceeded the OLD pre-move radius.
        fast.Time+=.04;fast.Wrist+=Vector3.down*.08f;
        var moving=new ClimbHandFrame{tracked=true,sourceTime=fast.Time,wrist=fast.Wrist,contact=fast.Point(0)+Vector3.down*.16f};
        fast.Motor.Step(moving,default(ClimbHandFrame),fast.Time,fast.Point);
        Check(fast.Motor.Hand==0&&Math.Abs(fast.Motor.Ascent-.08f)<.00001f,"valid pull rejected against old knot position");
        fast.Time+=.02;moving.sourceTime=fast.Time;moving.contact=fast.Point(0)+Vector3.right*.2f;
        fast.Motor.Step(moving,default(ClimbHandFrame),fast.Time,fast.Point);
        Check(fast.Motor.Hand<0&&Math.Abs(fast.Motor.Ascent-.08f)<.00001f,"moving away must release without travel");
        var invalid=new Run();invalid.Frame(0,1);invalid.Frame(0,1,.2f);
        Check(invalid.Motor.Ascent==0&&invalid.Motor.Hand<0,"discontinuity earned travel");
        invalid.Frame(0,1);var stale=new ClimbHandFrame{tracked=true,sourceTime=invalid.Time,wrist=invalid.Wrist,contact=invalid.Point(1)};
        invalid.Motor.Step(stale,default(ClimbHandFrame),invalid.Time+.2,invalid.Point);
        Check(invalid.Motor.Hand<0&&invalid.Motor.Ascent==0,"stale tracking earned travel");
        invalid.Frame(0,1);invalid.Motor.Release();float paused=invalid.Motor.Ascent;invalid.Frame(1,1,.02f);
        Check(invalid.Motor.Ascent==paused,"resume acquisition earned travel");
        Console.WriteLine("ROPE_TWO_STEP_PASS: uninterrupted full-rope pull from first/second knot, no rollback/oscillation credit, range, acquisition, partial release/regrab, alternating hands, last knot, checkpoint, repeated/stale/discontinuous tracking, resume");
    }
}
