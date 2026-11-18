using System;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEngine;

// Exercise real bilateral grip and motion history at two input rates.
public static class JumpInputChecks
{
    static void VerifyFullPull(int rate)
    {
        var gesture=new ChargedJumpPull();
        ClimbHandFrame Frame(float y,double t) => new ClimbHandFrame {
            wristKnown=true, tracked=true, sourceTime=t, wrist=Vector3.up*y
        };
        var dt=1d/rate;
        gesture.Arm(Frame(.08f,0),Frame(.08f,0),0,0);
        bool fired=false;
        for(int i=1;i<rate*1.6;i++)
        {
            double t=i*dt;
            var left=Frame(Mathf.Max(-.04f,.08f-(float)t*.5f),t);
            var right=Frame(Mathf.Max(-.04f,.08f-Mathf.Max(0,(float)t-.33f)*.36f),t);
            right.tracked=false; // Distal finger invisible, wrist still valid.
            if(t>.36 && t<.46) right.wristKnown=false;
            var result=gesture.Step(left,right,t);
            if(result==ChargedJumpPull.Result.Cancel) throw new Exception("Short dropout cancelled green");
            if(result==ChargedJumpPull.Result.Launch)
            {
                if(right.wrist.y>-.015f || left.wrist.y>-.015f) throw new Exception("Early single-hand fire");
                fired=true; break;
            }
        }
        if(!fired) throw new Exception("Staggered head crossing failed");
        gesture.Arm(Frame(.08f,0),Frame(.08f,0),0,0);
        var loss=ChargedJumpPull.Result.Waiting;
        for(int i=1;i<rate;i++) {loss=gesture.Step(default,default,i*dt); if(loss==ChargedJumpPull.Result.Cancel) break;
            if(loss==ChargedJumpPull.Result.Launch) throw new Exception("Tracking loss launched");}
        if(loss!=ChargedJumpPull.Result.Cancel) throw new Exception("Stale green retained");
    }
    static void VerifyCompletedHandLoss(int rate)
    {
        var gesture=new ChargedJumpPull();
        ClimbHandFrame Frame(float y,double t) => new ClimbHandFrame {
            tracked=true,wristKnown=true,sourceTime=t,wrist=Vector3.up*y
        };
        gesture.Arm(Frame(.08f,0),Frame(.08f,0),0,0);
        bool cancelled=false;
        for(int i=1;i<=rate;i++) {
            double time=(double)i/rate;
            var left=Frame(Mathf.Max(-.04f,.08f-(float)time*.5f),time);
            if(time>.30) { left.tracked=false; left.wristKnown=false; }
            var result=gesture.Step(left,Frame(.08f,time),time);
            if(result==ChargedJumpPull.Result.Cancel) { cancelled=true; break; }
            if(result==ChargedJumpPull.Result.Launch) throw new Exception("Missing hand launched");
        }
        if(!cancelled) throw new Exception("Completed first hand bypassed the tracking-loss timeout");
    }
    public static void Run()
    {
        foreach(int rate in new[]{60,90})
        {
            VerifyCompletedHandLoss(rate);
            VerifyFullPull(rate);
            var settings=new ClimbPrototypeSettings();
            var action=new SummitTopOut(new Vector3(-.3f,.35f,.45f),new Vector3(.3f,.35f,.45f),
                new Vector3(0,-1,-1),settings,new PrototypeGripProvider(settings));
            action.JumpEnabled=true;
            action.EstimatedShoulderDrop=0; // Preserve the legacy head-line motion regression.
            double now=1;
            float wrist=-.15f, dt=1f/rate;
            void Tick(float downSpeed,bool right=true,bool outside=false)
            {
                now+=dt; wrist-=downSpeed*dt;
                var left=new ClimbHandFrame{tracked=true,contact=action.Point(.2f),wrist=new Vector3(-.1f,wrist,.4f),sourceTime=now};
                var other=left;other.contact=action.Point(.8f);other.tracked=right;
                if(outside) other.contact+=Vector3.back*.3f;
                action.Step(left,other,now,dt);
            }
            for(int i=0;i<rate*2;i++) Tick(0);
            if(action.GaugeVisible || action.ChargeSeconds>0) throw new Exception("Hands below head charged");
            for(int i=0;i<rate*.36f;i++) Tick(-.7f);
            for(int i=0;i<rate*.08f;i++) Tick(0);
            // Start the fast stroke before the first .4s segment is full.
            for(int i=0;i<rate*.3f;i++) Tick(.36f);
            if(action.Phase!=SummitTopOut.Stage.Pulling || action.Pull<.1f) throw new Exception("Early pull misclassified");
            float high=action.Pull;
            for(int i=0;i<rate*.2f;i++) Tick(-.3f);
            if(action.Pull>high-.05f) throw new Exception("Bilateral lowering failed");
            float low=action.Pull;
            Tick(0,false);
            if(action.ChargeSeconds!=0 || action.GaugeVisible || action.Pull!=low) throw new Exception("Release did not freeze the floor/reset charge");
            // Touch mode requires exiting the old contact after tracking loss.
            for(int i=0;i<rate*.2f;i++) Tick(0,true,true);
            for(int i=0;i<rate*3.2f;i++) Tick(0);
            if(action.ChargeSeconds<1.4f) throw new Exception("Reacquisition failed");
            for(int i=0;i<rate*.25f;i++) Tick(.12f);
            if(action.Phase!=SummitTopOut.Stage.Pulling || action.Pull<=low) throw new Exception("Slow charged pull became jump");
            action.Suspend();
            if(action.ChargeSeconds!=0) throw new Exception("Pause retained charge");
        }
        Debug.Log("JUMP_INPUT_CHECKS_PASS early pull, speed, lowering, release, pause at 60/90Hz");
    }
}
