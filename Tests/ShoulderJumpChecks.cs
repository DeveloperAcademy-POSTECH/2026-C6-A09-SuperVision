using System;
using UnityEngine;
using SuperVision.ExperimentalClimb;
public static class ShoulderJumpChecks
{
    static int checks;
    static void Check(bool value,string label) { if(!value) throw new Exception(label); checks++; }
    sealed class Trial
    {
        public SummitTopOut action;
        public double now;
        public float dt, left, right;
        public Trial(int rate,float head,float drop,float height)
        {
            dt=1f/rate;left=right=height;
            var settings=new ClimbPrototypeSettings();
            action=new SummitTopOut(new Vector3(-.3f,.35f,.45f),new Vector3(.3f,.35f,.45f),
                new Vector3(0,-1,-1),settings,new PrototypeGripProvider(settings));
            action.JumpEnabled=true;action.HeadHeight=head;action.EstimatedShoulderDrop=drop;
        }
        public void Tick(bool tracked=true)
        {
            now+=dt;
            action.Step(new ClimbHandFrame{tracked=tracked,wristKnown=tracked,sourceTime=now,wrist=new Vector3(-.1f,left,.4f),contact=action.Point(.2f)},
                new ClimbHandFrame{tracked=tracked,wristKnown=tracked,sourceTime=now,wrist=new Vector3(.1f,right,.4f),contact=action.Point(.8f)},now,dt);
        }
        public void Hold(float seconds) { for(int i=0;i<(int)(seconds/dt);i++) Tick(); }
    }
    public static void Main()
    {
        JumpInputChecks.Run(); // Legacy motion/dropout/pause regressions with zero offset.
        foreach(int rate in new[]{60,90})
        foreach(float head in new[]{0f,1.5f})
        foreach(float drop in new[]{.15f,.20f,.30f})
        {
            float line=head-drop;
            var t=new Trial(rate,head,drop,line+.06f);
            t.Hold(.5f);
            Check(t.action.ChargeSeconds>0 && t.left<head,"Below-head shoulder pose charges");
            Check(Math.Abs(t.action.ChargeReferenceHeight-line)<.00001f,"Head minus configurable offset");
            t.action.HeadHeight=head-.3f;t.action.EstimatedShoulderDrop=.4f;
            t.Hold(1.2f);
            Check(Math.Abs(t.action.ChargeReferenceHeight-line)<.00001f,"Reference frozen throughout charge");
            Check(t.action.Phase==SummitTopOut.Stage.Pulling,"Holding cannot launch");
            for(int i=0;i<rate*.16f;i++){t.left-=.5f*t.dt;t.Tick();}
            Check(t.action.Phase==SummitTopOut.Stage.Pulling,"One-hand pull cannot launch");
            for(int i=0;i<rate*.08f;i++){t.right-=.5f*t.dt;t.Tick();}
            Check(t.action.Phase!=SummitTopOut.Stage.Jumping,"35mm travel alone cannot bypass reference crossing");
            bool fired=false;
            for(int i=0;i<rate*.16f;i++) {t.right-=.5f*t.dt;t.Tick();if(t.action.Phase==SummitTopOut.Stage.Jumping){fired=true;break;}}
            Check(fired && t.right<=line-.015f,"Both wrists cross frozen shoulder line after 35mm travel");
            var band=new Trial(rate,head,drop,line+.01f);band.Hold(.3f);
            for(int i=0;i<rate*.6f;i++){band.left-=.05f*band.dt;band.right-=.05f*band.dt;band.Tick();}
            Check(band.action.ChargeSeconds>0,"20mm below reference retains charge hysteresis");
            for(int i=0;i<rate*.6f;i++){band.left-=.05f*band.dt;band.right-=.05f*band.dt;band.Tick();}
            Check(band.action.ChargeSeconds==0,"More than 35mm below reference clears unarmed charge");
            var below=new Trial(rate,head,drop,line-.05f);below.Hold(2);
            Check(below.action.ChargeSeconds==0,"Below shoulder cannot charge");
            var lost=new Trial(rate,head,drop,line+.02f);lost.Hold(1.7f);
            for(int i=0;i<rate*.6f;i++)lost.Tick(false);
            Check(lost.action.ChargeSeconds==0 && lost.action.Phase!=SummitTopOut.Stage.Jumping,"Loss cancels without jump");
            var reset=new Trial(rate,head,drop,line+.02f);reset.Hold(.5f);reset.action.Suspend();
            reset.action.HeadHeight=head+.1f;reset.action.EstimatedShoulderDrop=drop;
            reset.left=reset.right=line+.12f;reset.Hold(.5f);
            Check(Math.Abs(reset.action.ChargeReferenceHeight-(line+.1f))<.00001f,"New charge captures fresh reference");
        }
        foreach(float invalid in new[]{float.NaN,float.PositiveInfinity,-.1f}) {
            var t=new Trial(60,0,invalid,.02f);t.Hold(2);
            Check(t.action.ChargeSeconds==0,"Invalid estimate never charges");
        }
        var badHead=new Trial(60,float.NaN,.2f,0);badHead.Hold(2);
        Check(badHead.action.ChargeSeconds==0,"Unknown head height cannot charge");
        Console.WriteLine("SHOULDER_JUMP_CHECKS_PASS checks="+checks);
    }
}
