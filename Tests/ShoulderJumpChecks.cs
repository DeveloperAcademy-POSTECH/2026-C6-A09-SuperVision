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
        JumpInputChecks.Run();
        foreach(int rate in new[]{60,90})
        foreach(float head in new[]{0f,1.5f})
        foreach(float drop in new[]{.15f,.20f,.30f})
        {
            float line=head-drop;
            var t=new Trial(rate,head,drop,line+.06f);
            t.Hold(.5f);
            Check(t.action.ChargeSeconds>0 && t.left<head,"Shoulder pose below head charges");
            Check(Math.Abs(t.action.ChargeReferenceHeight-line)<.00001f,"Head minus offset");
            t.action.HeadHeight=head-.3f;t.action.EstimatedShoulderDrop=.4f;t.Hold(1.2f);
            Check(Math.Abs(t.action.ChargeReferenceHeight-line)<.00001f,"Reference frozen during charge");
            Check(t.action.Phase==SummitTopOut.Stage.Pulling,"Holding cannot launch");
            for(int i=0;i<rate*.16f;i++){t.left-=.5f*t.dt;t.Tick();}
            Check(t.action.Phase==SummitTopOut.Stage.Pulling,"One hand cannot launch");
            for(int i=0;i<rate*.08f;i++){t.right-=.5f*t.dt;t.Tick();}
            Check(t.action.Phase!=SummitTopOut.Stage.Jumping,"35mm alone cannot bypass reference crossing");
            bool fired=false;
            for(int i=0;i<rate*.16f;i++) {t.right-=.5f*t.dt;t.Tick();if(t.action.Phase==SummitTopOut.Stage.Jumping){fired=true;break;}}
            Check(fired && t.right<=line-.015f,"Both hands cross frozen reference");
            var band=new Trial(rate,head,drop,line+.01f);band.Hold(.3f);
            for(int i=0;i<rate*.6f;i++){band.left-=.05f*band.dt;band.right-=.05f*band.dt;band.Tick();}
            Check(band.action.ChargeSeconds>0,"20mm hysteresis retains charge");
            for(int i=0;i<rate*.6f;i++){band.left-=.05f*band.dt;band.right-=.05f*band.dt;band.Tick();}
            Check(band.action.ChargeSeconds==0,"35mm exit clears unarmed charge");
            var below=new Trial(rate,head,drop,line-.05f);below.Hold(2);
            Check(below.action.ChargeSeconds==0,"Below shoulder cannot charge");
            var lost=new Trial(rate,head,drop,line+.02f);lost.Hold(1.7f);
            for(int i=0;i<rate*.6f;i++)lost.Tick(false);
            Check(lost.action.ChargeSeconds==0 && lost.action.Phase!=SummitTopOut.Stage.Jumping,"Loss cancels");
            var reset=new Trial(rate,head,drop,line+.02f);reset.Hold(.5f);reset.action.Suspend();
            reset.action.HeadHeight=head+.1f;reset.left=reset.right=line+.12f;reset.Hold(.5f);
            Check(Math.Abs(reset.action.ChargeReferenceHeight-(line+.1f))<.00001f,"New charge recaptures reference");
        }
        foreach(int rate in new[]{30,60,90})
        foreach(bool jumpOnly in new[]{false,true})
        foreach(bool full in new[]{false,true})
        {
            var shortPull=new Trial(rate,0,.2f,-.18f);
            shortPull.action.JumpOnly=jumpOnly;
            shortPull.Hold(full?1.8f:.75f);
            bool fired=false;
            for(int n=0;n<rate/2;n++) {
                shortPull.left=shortPull.right=Mathf.Max(-.23f,shortPull.left-.5f*shortPull.dt);
                shortPull.Tick();
                if(shortPull.action.Phase==SummitTopOut.Stage.Jumping) { fired=true; break; }
            }
            Check(fired && Math.Abs(shortPull.action.JumpHeight-(full?1f:.3f))<.001f,
                "Short bilateral 5cm stroke must not discard its first movement rate="+rate+" cross="+jumpOnly);
        }
        foreach(float invalid in new[]{float.NaN,float.PositiveInfinity,-.1f}) {
            var t=new Trial(60,0,invalid,.02f);t.Hold(2);Check(t.action.ChargeSeconds==0,"Invalid offset blocks charge");
        }
        var badHead=new Trial(60,float.NaN,.2f,0);badHead.Hold(2);Check(badHead.action.ChargeSeconds==0,"Invalid head blocks charge");
        Console.WriteLine("SHOULDER_JUMP_CHECKS_PASS checks="+checks);
    }
}
