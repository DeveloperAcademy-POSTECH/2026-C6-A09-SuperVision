using System;
using UnityEngine;
using SuperVision.ExperimentalClimb;
public static class SummitChestChecks
{
    static int checks;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
    static void Main()
    {
        foreach(float start in new[]{-.1f,.1f,.4f}) {
            var settings=new ClimbPrototypeSettings{autoGrab=false};
            var top=new SummitTopOut(new Vector3(-.3f,start,.5f),new Vector3(.3f,start,.5f),new Vector3(0,-1.2f,-1),settings,new PrototypeGripProvider(settings));
            double time=0;Vector3 left=top.Point(.2f),right=top.Point(.8f);
            Action<bool,bool> tick=(lt,rt)=>{
                time+=.02;
                top.Step(new ClimbHandFrame{tracked=lt,gripKnown=true,squeezed=true,contact=left,wrist=left,sourceTime=time},
                    new ClimbHandFrame{tracked=rt,gripKnown=true,squeezed=true,contact=right,wrist=right,sourceTime=time},time,.02f);
            };
            for(int n=0;n<10;n++)tick(true,false);
            Check(top.Pull==0,"One hand holds without moving");
            for(int n=0;n<10;n++)tick(true,true);
            for(int n=0;n<20;n++){left.y-=.002f;tick(true,true);}
            Check(top.Pull==0,"Stationary second hand prevents rise");
            // Re-align the held hand smoothly before the common pull.
            for(int n=0;n<20;n++){left.y+=.002f;tick(true,true);}
            for(int n=0;n<75;n++){left.y-=.002f;right.y-=.002f;tick(true,true);}
            Check(top.Phase!=SummitTopOut.Stage.Automatic,"15cm alone no longer starts automatic travel");
            for(int n=0;n<400&&top.Phase!=SummitTopOut.Stage.Automatic;n++){
                left.y-=.002f;right.y-=.002f;tick(true,true);
                if(top.Point(.5f).y>-.3f)Check(top.Phase!=SummitTopOut.Stage.Automatic,"No entry above chest");
            }
            Check(top.Phase==SummitTopOut.Stage.Automatic&&top.Point(.5f).y<=-.3f,"Chest crossing starts automatic travel");
            Check(Math.Abs(top.Pull-(start+.3f))<.003f,"Required pull follows actual starting edge height");
            Check(!top.Completed,"Crossing is not completion");
            float travel=top.Travel;top.Suspend();Check(top.Travel==travel,"Pause preserves automatic travel");
            for(int n=0;n<130;n++)tick(false,false);
            Check(top.Completed&&top.Offset==new Vector3(0,-1.2f,-1),"Released hands still land");
        }
        var s=new ClimbPrototypeSettings();
        var approach=new SummitTopOut(new Vector3(-.3f,3,.5f),new Vector3(.3f,3,.5f),Vector3.down,s,new PrototypeGripProvider(s));
        approach.UpdateApproach(new Vector3(-.5f,.2f,.3f),new Vector3(.1f,.2f,.3f),Vector3.down);
        Check(approach.Point(0)==new Vector3(-.5f,.2f,.3f),"Approach follows full moving edge before acquisition");
        Check(approach.ChestHeight==-.3f,"Chest reference remains fixed when edge changes");
        Console.WriteLine("SUMMIT_CHEST_CHECKS_PASSED checks="+checks);
    }
}
