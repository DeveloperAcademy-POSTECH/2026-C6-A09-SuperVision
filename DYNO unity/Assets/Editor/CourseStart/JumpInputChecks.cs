using System;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEngine;

// Exercise real bilateral grip and motion history at two input rates.
public static class JumpInputChecks
{
    public static void Run()
    {
        foreach(int rate in new[]{60,90})
        {
            var settings=new ClimbPrototypeSettings();
            var action=new SummitTopOut(new Vector3(-.3f,.35f,.45f),new Vector3(.3f,.35f,.45f),
                new Vector3(0,-1,-1),settings,new PrototypeGripProvider(settings));
            action.JumpEnabled=true;
            double now=1;
            float wrist=0, dt=1f/rate;
            void Tick(float downSpeed,bool right=true)
            {
                now+=dt; wrist-=downSpeed*dt;
                var left=new ClimbHandFrame{tracked=true,contact=action.Point(.2f),wrist=new Vector3(-.1f,wrist,.4f),sourceTime=now};
                var other=left;other.contact=action.Point(.8f);other.tracked=right;
                action.Step(left,other,now,dt);
            }
            for(int i=0;i<rate*.65f;i++) Tick(0);
            // Begin the fast stroke before .8s, continue over that boundary.
            for(int i=0;i<rate*.3f;i++) Tick(.36f);
            if(action.Phase!=SummitTopOut.Stage.Pulling || action.Pull<.1f) throw new Exception("Early pull misclassified");
            float high=action.Pull, charge=action.ChargeSeconds;
            for(int i=0;i<rate*.2f;i++) Tick(-.3f);
            if(action.Pull>high-.05f || action.ChargeSeconds<=charge) throw new Exception("Bilateral lowering failed");
            float low=action.Pull;
            Tick(0,false);
            if(action.ChargeSeconds!=0 || action.GaugeVisible || action.Pull!=low) throw new Exception("Release did not freeze the floor/reset charge");
            for(int i=0;i<rate*3.2f;i++) Tick(0);
            for(int i=0;i<rate*.25f;i++) Tick(.12f);
            if(action.Phase!=SummitTopOut.Stage.Pulling || action.Pull<=low) throw new Exception("Slow charged pull became jump");
            action.Suspend();
            if(action.ChargeSeconds!=0) throw new Exception("Pause retained charge");
        }
        Debug.Log("JUMP_INPUT_CHECKS_PASS early pull, speed, lowering, release, pause at 60/90Hz");
    }
}
