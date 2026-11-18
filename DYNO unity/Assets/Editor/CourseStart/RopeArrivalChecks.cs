using System;
using System.Collections.Generic;
using UnityEngine;
using SuperVision.ExperimentalClimb;

// Runs against both real prepared maps, without substituting grip geometry.
public static class RopeArrivalChecks
{
    sealed class Probe
    {
        public DemoRopeTraverse rope;
        public int hand,phase;
        public double since;
        public float ascent;
        public Vector3 frame,hold,point,wrist;
        public bool complete;
    }
    static readonly Dictionary<int,Probe> probes=new();
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static Vector3 Contact(ExperimentalClimbRun run,int id)
    {
        var hold=run.Holds[id];var b=hold.GetComponent<OrientedHoldContact>().LocalBounds;
        var p=b.center;p.z=b.min.z;
        return hold.transform.TransformPoint(p);
    }
    static ClimbHandFrame Frame(Transform frame,Vector3 point,double now)=>new ClimbHandFrame {
        tracked=true,sourceTime=now,contact=frame.InverseTransformPoint(point),wrist=frame.InverseTransformPoint(point)
    };
    public static bool Drive(ExperimentalClimbRun root,double now)
    {
        for(var run=root;run?.Rope!=null;run=run.Rope.MainRun)
        {
            var rope=run.Rope;int id=rope.GetInstanceID();
            if(!probes.TryGetValue(id,out var p))
            {
                if(rope.Phase!=DemoRopeTraverse.Stage.Climb || rope.Ascent<rope.Length-.17f)continue;
                p=new Probe{rope=rope,hand=run==root?0:1,since=now,ascent=rope.Ascent};probes.Add(id,p);
            }
            if(p.complete)continue;
            var main=rope.MainRun;
            if(p.phase<4)
            {
                Require(rope.Phase==DemoRopeTraverse.Stage.Climb&&main.IsPaused,"Invalid arrival input started the next map");
                var position=Contact(main,p.phase==3?1:0);
                if(p.phase==0)position+=Vector3.right*.4f;
                var f=Frame(run.transform,position,now+(p.phase==1?-.3:p.phase==2?.3:0));
                run.SetSimulatedHands(p.hand==0?f:default,p.hand==1?f:default);
                if(now-p.since>.16){p.phase++;p.since=now;}
                return true;
            }
            if(p.phase==4)
            {
                if(p.frame==Vector3.zero){p.frame=main.transform.position;p.hold=main.Holds[0].transform.position;}
                var world=Contact(main,0);
                var f=Frame(run.transform,world,now);var m=Frame(main.transform,world,now);
                run.SetSimulatedHands(p.hand==0?f:default,p.hand==1?f:default);
                main.SetSimulatedHands(p.hand==0?m:default,p.hand==1?m:default);
                if(rope.Phase==DemoRopeTraverse.Stage.Main)
                {
                    Require(rope.Ascent<rope.Length-.1f&&Mathf.Abs(rope.Ascent-p.ascent)<.0001f,"Handoff credited unused rope travel");
                    Require(Vector3.Distance(main.transform.position,p.frame)<.0001f&&Vector3.Distance(main.Holds[0].transform.position,p.hold)<.0001f,"Handoff teleported the destination");
                    Require(!main.IsPaused&&main.Motor.Grips.Held(p.hand)==0&&main.Motor.Height==0,"Handoff lost the arrival grip or earned motion");
                    Require(rope.GrippedHand<0,"Rope still owns the hand after arrival");
                    p.point=m.contact;p.wrist=m.wrist;p.phase=5;p.since=now;
                }
                Require(now-p.since<2,"Arrival hold failed to acquire before rope completion");
                return true;
            }
            float pull=Mathf.Min(.05f,(float)(now-p.since)*.2f);
            var moving=new ClimbHandFrame{tracked=true,sourceTime=now,contact=p.point+Vector3.down*pull,wrist=p.wrist+Vector3.down*pull};
            main.SetSimulatedHands(p.hand==0?moving:default,p.hand==1?moving:default);
            if(now-p.since>.4)
            {
                Require(main.Motor.Grips.Held(p.hand)==0&&Mathf.Abs(main.Motor.Height-.05f)<.002f,"First ordinary pull failed after rope handoff");
                Require(Mathf.Abs(main.MovingRoot.localPosition.y+.05f)<.002f,"Ordinary scenery did not follow the pull");
                Debug.Log($"ROPE_ARRIVAL_HANDOFF_PASS count={rope.KnotCount} hand={p.hand} remaining={rope.Length-rope.Ascent:F3} noTeleport, noAcquisitionTravel, retainedGrip, 5cmPull, rejectsFarStaleFutureOtherHold");
                p.complete=true;
                return false;
            }
            return true;
        }
        return false;
    }
    public static void Complete()
    {
        Require(probes.Count==2,"Both rope arrivals must be exercised");
        foreach(var p in probes.Values)Require(p.complete,"Arrival test did not finish");
        probes.Clear();
    }
}
