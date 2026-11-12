#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Derived from ClimbCore / DualClimbCore in the local experiment. Fixed gain 1;
    // no falling, no alternating-hand gate, no lateral/depth movement in issue #23.
    public sealed class VerticalClimbMotor
    {
        readonly ClimbPrototypeSettings settings;
        readonly IClimbGripProvider grips;
        readonly IClimbContacts contacts;
        readonly ClimbHandFrame[] previous = new ClimbHandFrame[2];
        readonly bool[] baseline = new bool[2];
        readonly float[] stable = new float[2];
        readonly int[] observedHeld = {-1,-1};
        public ChallengeGate Challenge { get; set; }
        public Func<int,float> PullLimit { get; set; }
        public event Action<int,float,float> Pulled;
        float LimitFor(int hold)
        {
            float ceiling = hold == FinalHold ? GoalHeight + SummitApproachRise : GoalHeight;
            return Mathf.Min(ceiling, PullLimit?.Invoke(hold) ?? float.PositiveInfinity);
        }
        public float SummitApproachRise { get; private set; }
        public void SetSummitApproachRise(float rise)
        {
            if (!Finite(rise) || rise < 0) throw new ArgumentOutOfRangeException(nameof(rise));
            SummitApproachRise = rise;
        }
        public float Height { get; private set; }
        public int Owner { get; private set; } = -1;
        public bool Completed { get; private set; }
        public bool KeepContactsAtGoal { get; set; }
        public float GoalHeight { get; }
        public int FinalHold { get; }
        public IClimbGripProvider Grips => grips;
        public VerticalClimbMotor(ClimbPrototypeSettings settings, IClimbGripProvider grips, IClimbContacts contacts, int finalHold,float goalHeight)
        {
            settings.Validate();
            if(finalHold<0 || finalHold>=contacts.Count || !Finite(goalHeight) || goalHeight<=0) throw new ArgumentException("Invalid goal");
            this.settings=settings;this.grips=grips;this.contacts=contacts;FinalHold=finalHold;GoalHeight=goalHeight;
        }
        static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
        static bool Finite(Vector3 p)=>Finite(p.x)&&Finite(p.y)&&Finite(p.z);
        ClimbMotion Motion(int h,ClimbHandFrame current,double now)
        {
            var result=new ClimbMotion();
            bool fresh=current.tracked && Finite(current.wrist) && Finite(current.contact) && !double.IsNaN(current.sourceTime) && !double.IsInfinity(current.sourceTime) &&
                now>=current.sourceTime && now-current.sourceTime<=settings.maximumGap;
            if(!fresh) { baseline[h]=false;stable[h]=0;return result; }
            if(!baseline[h]) { previous[h]=current;baseline[h]=true;stable[h]=0;return result; }
            double gap=current.sourceTime-previous[h].sourceTime;
            // Repeated XR frames earn nothing. Preserve a valid grip until that frame goes stale.
            if(gap==0) { result.valid=stable[h]>=settings.stableSeconds;return result; }
            Vector3 delta=current.wrist-previous[h].wrist;previous[h]=current;
            if(gap<0 || gap>settings.maximumGap || delta.magnitude>settings.maximumStep || delta.magnitude/gap>settings.discontinuitySpeed)
            { stable[h]=0;baseline[h]=false;return result; }
            stable[h]+=(float)gap;
            if(stable[h]<settings.stableSeconds) return result;
            result.valid=true;result.delta=delta;result.downSpeed=Mathf.Max(0,-delta.y/(float)gap);return result;
        }
        public void Suspend()
        {
            grips.Suspend();Owner=-1;
            for(int h=0;h<2;h++){baseline[h]=false;stable[h]=0;observedHeld[h]=-1;}
        }
        public void ResetToCheckpoint()
        {
            Completed=false;
            ResumeFromLauncher(0);
        }
        public void ResumeFromSummit(float height)
        {
            Suspend(); Completed=false; Height=Mathf.Max(0,height);
        }
        public void ResumeFromLauncher(float height)
        {
            Suspend();
            Height=Mathf.Clamp(height,0,GoalHeight);
        }
        public void Step(ClimbHandFrame left,ClimbHandFrame right,double now)
        {
            if(Completed && !KeepContactsAtGoal) return;
            var frames=new[]{left,right};var moves=new[]{Motion(0,left,now),Motion(1,right,now)};
            var oldHeld=new[]{grips.Held(0),grips.Held(1)};
            for(int h=0;h<2;h++)grips.Step(h,frames[h],moves[h],contacts);
            for(int h=0;h<2;h++) {
                int held=grips.Held(h);
                if(held>=0&&held!=observedHeld[h])Challenge?.Acquire(held,h);
                observedHeld[h]=held;
            }
            int old=Owner;
            int selected=old>=0&&grips.Held(old)>=0?old:-1;
            for(int h=0;h<2;h++) if(grips.Held(h)>=0 && (selected<0 || contacts.Height(grips.Held(h))>contacts.Height(grips.Held(selected))+.01f)) selected=h;
            // A depleted support must not block a remaining stroke on the other hand.
            if(selected>=0 && LimitFor(grips.Held(selected))<=Height+.00001f)
                for(int h=0;h<2;h++)if(grips.Held(h)>=0&&LimitFor(grips.Held(h))>Height+.00001f)selected=h;
            Owner=selected;
            if(Owner<0 || old!=Owner || oldHeld[Owner]!=grips.Held(Owner)) return; // Never reward the acquisition/support-switch sample.
            int other=1-Owner;
            if(grips.Held(other)>=0 && contacts.Height(grips.Held(other))<=contacts.Height(grips.Held(Owner))) {grips.Release(other,ClimbRelease.SupportChanged);observedHeld[other]=grips.Held(other);}
            var move=moves[Owner];
            if(!move.valid || move.downSpeed<settings.minimumPullSpeed || move.delta.magnitude<=0 || -move.delta.y/move.delta.magnitude<settings.minimumDownFraction) return;
            float before=Height;
            Height=Mathf.Max(before,Mathf.Min(LimitFor(grips.Held(Owner)),Height-move.delta.y));
            if(Height>before)Pulled?.Invoke(grips.Held(Owner),before,Height);
            if((Challenge==null?grips.Held(Owner)==FinalHold:Challenge.Complete) && Height>=GoalHeight) Completed=true;
        }
    }
}
#endif
