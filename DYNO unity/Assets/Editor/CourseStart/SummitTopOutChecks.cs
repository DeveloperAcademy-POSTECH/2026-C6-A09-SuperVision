using System;
using UnityEngine;
using SuperVision.ExperimentalClimb;
public static class SummitTopOutChecks
{
    static void Check(bool ok,string message){if(!ok)throw new Exception("Summit: "+message);}
    public static void Verify()
    {
        foreach(bool touch in new[]{true,false}) {
            var fastSettings=new ClimbPrototypeSettings{autoGrab=touch};
            var fastTop=new SummitTopOut(new Vector3(-.3f,0,.5f),new Vector3(.3f,0,.5f),Vector3.down,fastSettings,new PrototypeGripProvider(fastSettings));
            for(int n=0;n<10;n++) {
                double time=1+n*.02;float y=n<8?0:-(n-7)*.02f;
                ClimbHandFrame Hand(float t)=>new ClimbHandFrame{contact=fastTop.Point(t),wrist=Vector3.up*y,tracked=true,gripKnown=true,squeezed=true,sourceTime=time};
                fastTop.Step(Hand(.2f),Hand(.8f),time,.02f);
            }
            Check(Mathf.Abs(fastTop.Pull-.04f)<.00001f && fastTop.Grips.Held(0)==0 && fastTop.Grips.Held(1)==0,"fast bilateral pull advances without slipping in both grip modes");
        }
        var settings=new ClimbPrototypeSettings{autoGrab=false};
        var top=new SummitTopOut(new Vector3(-.3f,0,.5f),new Vector3(.3f,0,.6f),new Vector3(0,-1.15f,-1.1f),settings,new PrototypeGripProvider(settings));
        Check(float.IsPositiveInfinity(top.Distance(0,new Vector3(.301f,0,.6f))),"outside horizontal band");
        foreach(float t in new[]{0f,.13f,.47f,.89f,1f})Check(top.Distance(0,top.Point(t))==0,"continuous arbitrary edge contact");
        Vector3 l=top.Point(.17f),r=top.Point(.81f);double now=0;
        ClimbHandFrame Frame(Vector3 p,bool tracked,bool grip)=>new ClimbHandFrame{contact=p,wrist=p-Vector3.up*.08f,tracked=tracked,gripKnown=true,squeezed=grip,sourceTime=now};
        void Tick(bool lt=true,bool rt=true,bool lg=true,bool rg=true){now+=.02;top.Step(Frame(l,lt,lg),Frame(r,rt,rg),now,.02f);}
        for(int i=0;i<10;i++)Tick(rt:false);
        Check(top.Grips.Held(0)==0&&top.Pull==0,"one hand cannot start");
        for(int i=0;i<10;i++)Tick();
        Check(top.Phase==SummitTopOut.Stage.Pulling,"both hands acquire arbitrary positions");
        for(int i=0;i<10;i++){l.y-=.002f;r.y-=.004f;Tick();}
        Check(Mathf.Abs(top.Pull-.02f)<.001f,"common downward movement, not sum");
        float saved=top.Pull;Tick(rg:false);
        for(int i=0;i<8;i++){l.y-=.001f;Tick(rg:false);}
        Check(top.Pull==saved,"release preserves progress");
        r+=Vector3.back*.3f;for(int i=0;i<8;i++)Tick(rg:false);
        r=top.Point(.81f);for(int i=0;i<12;i++)Tick();
        Check(top.Pull==saved,"reacquire jump not rewarded");
        top.Suspend();for(int i=0;i<10;i++)Tick();
        Check(top.Pull==saved,"pause baseline reset");
        l=top.Point(.17f);r=top.Point(.81f);for(int i=0;i<12;i++)Tick();
        for(int i=0;i<4;i++)Tick(lt:false);
        Check(top.Pull==saved&&!top.Completed,"tracking loss never advances");
        // Exit blocked region and reapproach, then finish via genuine bilateral samples.
        l+=Vector3.back*.3f;r+=Vector3.back*.3f;for(int i=0;i<10;i++)Tick();
        l=top.Point(.17f);r=top.Point(.81f);for(int i=0;i<12;i++)Tick();
        for(int i=0;i<100 && top.Phase!=SummitTopOut.Stage.Automatic;i++){l.y-=.003f;r.y-=.003f;Tick();}
        Check(top.Phase==SummitTopOut.Stage.Automatic&&!top.Completed,"threshold starts travel, not completion");
        float elapsed=top.Travel;top.Suspend();Check(top.Travel==elapsed,"suspend preserves automatic time");
        for(int i=0;i<70;i++)Tick(lt:false,rt:false);
        Check(!top.Completed&&Mathf.Abs(top.Offset.z)<.001f,"rise before forward, no premature finish");
        for(int i=0;i<65;i++)Tick(lt:false,rt:false);
        Check(top.Completed&&top.Offset==new Vector3(0,-1.15f,-1.1f),"released hands still land after forward movement");
        var end=top.Offset;Tick();Check(top.Offset==end,"completion is idempotent");
        Debug.Log("SUMMIT_TOPOUT_CHECKS_PASSED continuous edge / bilateral / release / tracking / landing");
    }
}
