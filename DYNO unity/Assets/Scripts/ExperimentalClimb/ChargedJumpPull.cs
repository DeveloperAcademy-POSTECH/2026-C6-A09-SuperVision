#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    // Once armed, acquisition is complete. Observe two short downward wrist paths;
    // finger contact, a particular chest height and simultaneous updates are unnecessary.
    public sealed class ChargedJumpPull
    {
        public enum Result { Waiting, Drawing, Launch, Cancel }
        const float BelowReferenceMargin=.015f, MinimumTravel=.035f;
        float referenceAtCharge;
        readonly Hand[] hands={new Hand(),new Hand()};
        double started;
        sealed class Hand
        {
            public Vector3 origin,previous;
            public double sample,lastSeen;
            public float drop;
            public bool continuous,started,done;
            public int downwardSamples;

            public void Arm(ClimbHandFrame frame,double now)
            {
                origin=previous=frame.wrist;
                sample=frame.sourceTime; lastSeen=now;
                drop=0; continuous=true; started=done=false; downwardSamples=0;
            }

            public bool Read(ClimbHandFrame f,double now,float reference)
            {
                if((!f.tracked && !f.wristKnown) || !(now>=f.sourceTime && now-f.sourceTime<=.12))
                {
                    continuous=false;
                    return now-lastSeen<=.4 || done;
                }
                if (float.IsNaN(f.wrist.sqrMagnitude) || float.IsInfinity(f.wrist.sqrMagnitude))
                    return false;
                if(f.sourceTime==sample) return now-lastSeen<=.4;
                var offset=f.wrist-origin;
                if(offset.x*offset.x+offset.z*offset.z>.38f*.38f || offset.y>.18f || now-lastSeen>.4) return false;
                var delta=previous-f.wrist;
                double dt=f.sourceTime-sample;
                if(dt<=0) return false;
                if(continuous && dt<=.12)
                {
                    // A discontinuous pose is never jump evidence.
                    if(delta.magnitude>.25f || delta.magnitude/dt>7) return false;
                    drop=Mathf.Max(0,drop+delta.y);
                    if(delta.y>.0001f) downwardSamples++;
                    if(drop>.012f && delta.y/dt>=.15) started=true;
                    done=drop>=MinimumTravel && f.wrist.y<=reference-BelowReferenceMargin && downwardSamples>=2;
                }
                else
                {
                    done=false;
                    // Rebase at the returning wrist. No distance credit across a gap.
                    if(offset.y>-.01f) { drop=0; downwardSamples=0; started=false; }
                }
                continuous=true; previous=f.wrist; sample=f.sourceTime; lastSeen=now;
                return true;
            }
        }
        public void Arm(ClimbHandFrame left,ClimbHandFrame right,double now,float reference)
        {
            referenceAtCharge=reference;
            hands[0].Arm(left,now); hands[1].Arm(right,now);
            started=-1;
        }
        public Result Step(ClimbHandFrame left,ClimbHandFrame right,double now)
        {
            if(!hands[0].Read(left,now,referenceAtCharge) || !hands[1].Read(right,now,referenceAtCharge)) return Result.Cancel;
            if(started<0 && (hands[0].started || hands[1].started)) started=now;
            if(started>=0 && now-started>2) return Result.Cancel;
            if(started>=0 && hands[0].done && hands[1].done) return Result.Launch;
            if(started>=0 || !left.tracked || !right.tracked) return Result.Drawing;
            return Result.Waiting;
        }
    }
}
#endif
