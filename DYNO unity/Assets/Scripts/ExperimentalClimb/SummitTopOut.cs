#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Reads grip results through the same replaceable contract as ordinary holds.
    // Owns only the final bilateral pull and the virtual landing trajectory.
    public sealed class SummitTopOut : IClimbContacts
    {
        public const float Width = .6f;
        public float PullDistance => Mathf.Max(.001f,EdgeStart.y-ChestHeight);
        public float ChestHeight {get;}
        public float TravelSeconds {get;}
        public enum Stage { Waiting, Pulling, Automatic, Landed, Jumping }
        public Stage Phase { get; private set; }
        public Vector3 EdgeStart { get; private set; }
        public Vector3 EdgeEnd { get; private set; }
        public Vector3 Offset { get; private set; }
        public float Pull { get; private set; }
        public float Travel { get; private set; }
        public bool Completed => Phase == Stage.Landed;
        public int Count => 1;
        public IClimbGripProvider Grips { get; }
        public event Action<int,Vector3> ContactBegan;
        readonly ClimbPrototypeSettings settings;
        readonly ClimbHandFrame[] previous = new ClimbHandFrame[2];
        readonly bool[] baseline = new bool[2];
        readonly float[] stable = new float[2];
        Vector3 landing;
        Vector3 automaticStart;
        public SummitTopOut(Vector3 start,Vector3 end,Vector3 landingOffset,ClimbPrototypeSettings settings,IClimbGripProvider grips,float chestHeight=-.30f,float travelSeconds=2.5f)
        {
            if(!Finite(chestHeight)||!Finite(travelSeconds)||travelSeconds<=0)throw new ArgumentException("Invalid summit timing");
            ChestHeight=chestHeight;TravelSeconds=travelSeconds;
            this.settings=settings;settings.Validate();Grips=grips;
            EdgeStart=start;EdgeEnd=end;landing=landingOffset;
        }
        // One hand may brush the edge while the other still climbs ordinary holds.
        public void UpdateApproach(Vector3 start,Vector3 end,Vector3 landingOffset)
        {
            if((Grips.Held(0)>=0 && Grips.Held(1)>=0) || Pull!=0 || Phase==Stage.Automatic || Completed)
                throw new InvalidOperationException("Summit already engaged");
            EdgeStart=start;EdgeEnd=end;landing=landingOffset;
        }
        public float Height(int hold)=>EdgeStart.y;
        public Vector3 Point(float t)=>Vector3.Lerp(EdgeStart,EdgeEnd,Mathf.Clamp01(t))+Offset;
        public Func<Vector3,float> SurfaceDistance { private get; set; }
        public float Distance(int hold,Vector3 p)
        {
            if (SurfaceDistance != null) return SurfaceDistance(p);
            // Strict 60cm horizontal extent; padding must not extend beyond either endpoint.
            Vector3 a=Point(0),b=Point(1);
            if(p.x<a.x || p.x>b.x)return float.PositiveInfinity;
            float t=Mathf.Clamp01(Vector3.Dot(p-a,b-a)/(b-a).sqrMagnitude);
            return Mathf.Max(0,Vector3.Distance(p,Vector3.Lerp(a,b,t))-.012f);
        }
        static bool Finite(float f)=>!float.IsNaN(f)&&!float.IsInfinity(f);
        static bool Finite(Vector3 p)=>Finite(p.x)&&Finite(p.y)&&Finite(p.z);
        ClimbMotion Motion(int h,ClimbHandFrame f,double now)
        {
            var m=new ClimbMotion();
            if(!f.tracked || !Finite(f.wrist)||!Finite(f.contact)||double.IsNaN(f.sourceTime)||double.IsInfinity(f.sourceTime)||now<f.sourceTime||now-f.sourceTime>settings.maximumGap)
            {baseline[h]=false;stable[h]=0;return m;}
            if(!baseline[h]){previous[h]=f;baseline[h]=true;stable[h]=0;return m;}
            double dt=f.sourceTime-previous[h].sourceTime;
            if(dt==0){m.valid=stable[h]>=settings.stableSeconds;return m;}
            Vector3 delta=f.wrist-previous[h].wrist;previous[h]=f;
            if(dt<0||dt>settings.maximumGap||delta.magnitude>settings.maximumStep||delta.magnitude/dt>settings.discontinuitySpeed)
            {baseline[h]=false;stable[h]=0;return m;}
            stable[h]+=(float)dt;
            m.valid=stable[h]>=settings.stableSeconds;m.delta=delta;m.downSpeed=Mathf.Max(0,-delta.y/(float)dt);return m;
        }
        bool Pulling(ClimbMotion m)=>m.valid&&m.delta.magnitude>0&&m.downSpeed>=settings.minimumPullSpeed&&-m.delta.y/m.delta.magnitude>=settings.minimumDownFraction;
        // The local demo has an assistive floor. Both long holds border a landable deck.
        public bool JumpEnabled { get; set; }
        public bool JumpOnly { get; set; }
        public bool LaunchPastHolds { get; set; }
        public float HeadHeight { get; set; }
        // HMD/center-eye proxy, not a measured shoulder joint. All distances are metres.
        public const float DefaultEstimatedShoulderDrop = .20f;
        public float EstimatedShoulderDrop { get; set; } = DefaultEstimatedShoulderDrop;
        public float EstimatedShoulderHeight => Finite(HeadHeight) && Finite(EstimatedShoulderDrop) && EstimatedShoulderDrop >= 0
            ? HeadHeight - EstimatedShoulderDrop : float.NaN;
        float chargeReferenceHeight = float.NaN;
        public float ChargeReferenceHeight => chargeStart >= 0 ? chargeReferenceHeight : EstimatedShoulderHeight;
        public const float WeakCharge=.4f, YellowCharge=.9f, FullCharge=1.4f;
        public float MinimumPull { get; set; }
        public float ChargeSeconds { get; private set; }
        public float JumpHeight { get; private set; }
        public float MaximumJumpHeight { get; set; } = 1;
        public const float JumpOvershoot=.08f;
        bool fullJump;
        public bool GaugeVisible => JumpEnabled && chargeStart>=0 && Phase==Stage.Pulling;
        readonly ChargedJumpPull chargedPull=new ChargedJumpPull();
        bool pullArmed;
        float armedHeight;
        float jumpTime;
        Vector3 launchOffset;
        double chargeStart=-1, lastDescent=-1;
        float strokeTier;
        void ClearCharge()
        {
            chargeReferenceHeight=float.NaN; pullArmed=false; chargeStart=-1; ChargeSeconds=0; lastDescent=-1; strokeTier=0;
        }
        public event Action<bool> JumpLaunched;
        void BeginJump(float height)
        {
            launchOffset=Offset; fullJump=height>.5f;
            JumpHeight=Mathf.Min(height,Mathf.Max(0,MaximumJumpHeight)); jumpTime=0;
            Phase=Stage.Jumping; Suspend();
            JumpLaunched?.Invoke(fullJump);
        }
        void Fly(float dt)
        {
            bool full=fullJump;
            jumpTime+=Mathf.Clamp(dt,0,.05f);
            if(!full)
            {
                float t=Mathf.Clamp01(jumpTime/.40f);
                Offset=launchOffset+Vector3.down*(JumpHeight*4*t*(1-t));
                if(t>=1) {Offset=launchOffset; Phase=Stage.Waiting;}
                return;
            }

            // Integrate a brief push from rest, then a constant downward acceleration.
            // The assistive floor receives the player just below the apex.
            const float push=.14f, coast=.50f, settle=.28f, drop=JumpOvershoot;
            var end=LaunchPastHolds ? launchOffset+Vector3.down*JumpHeight : landing;
            float peak=Mathf.Max(0,launchOffset.y-end.y)+drop;
            float liftSpeed=2*peak/(push+coast);
            float rise;
            if(jumpTime<push)
                rise=.5f*(liftSpeed/push)*jumpTime*jumpTime;
            else if(jumpTime<push+coast)
            {
                float t=jumpTime-push;
                rise=liftSpeed*(.5f*push+t-.5f*t*t/coast);
            }
            else
                rise=peak-drop*Mathf.SmoothStep(0,1,(jumpTime-push-coast)/settle);
            float forward=Mathf.SmoothStep(0,1,jumpTime/(push+coast+settle));
            Offset=Vector3.Lerp(launchOffset,end,forward);
            Offset=new Vector3(Offset.x,launchOffset.y-rise,Offset.z);
            if(jumpTime>=push+coast+settle) {Offset=end; Phase=Stage.Landed;}
        }
        public void RebaseAfterRelease()
        {
            Suspend(); Pull=0; Offset=Vector3.zero;
        }
        public void ResetToCheckpoint()
        {
            RebaseAfterRelease();
            Travel=0;JumpHeight=0;jumpTime=0;
            Phase=Stage.Waiting;
        }
        public void Suspend()
        {
            ClearCharge(); Grips.Suspend();for(int h=0;h<2;h++){baseline[h]=false;stable[h]=0;}
        }
        public void Step(ClimbHandFrame left,ClimbHandFrame right,double now,float dt)
        {
            if(Completed)return;
            if(Phase==Stage.Jumping) { Fly(dt); return; }
            if(Phase==Stage.Automatic) {
                if(!Finite(dt)||dt<=0)return;
                Travel=Mathf.Min(TravelSeconds,Travel+Mathf.Min(dt,.05f));
                float t=Travel/TravelSeconds;
                float up=Mathf.SmoothStep(0,1,Mathf.Clamp01(t/.6f));
                float forward=Mathf.SmoothStep(0,1,Mathf.Clamp01((t-.6f)/.4f));
                Offset=new Vector3(0,Mathf.Lerp(automaticStart.y,landing.y,up),Mathf.Lerp(automaticStart.z,landing.z,forward));
                if(Travel>=TravelSeconds){Offset=landing;Phase=Stage.Landed;}
                return;
            }
            var beforeLeft=previous[0]; var beforeRight=previous[1];
            var frames=new[]{left,right};var moves=new[]{Motion(0,left,now),Motion(1,right,now)};
            if(pullArmed)
            {
                var result=chargedPull.Step(left,right,now);
                if(result==ChargedJumpPull.Result.Launch) BeginJump(armedHeight);
                else if(result==ChargedJumpPull.Result.Cancel) { Suspend(); Phase=Stage.Waiting; }
                else if(result==ChargedJumpPull.Result.Waiting && Pulling(moves[0]) && Pulling(moves[1]))
                {
                    // An intentional slow pull on the surface can still climb the ledge.
                    if (Distance(0,left.contact)<=settings.maximumGripSlack && Distance(0,right.contact)<=settings.maximumGripSlack)
                        ApplyOrdinaryPull(moves);
                }
                if(pullArmed && armedHeight>.5f) ChargeSeconds=(float)(now-chargeStart);
                return;
            }
            // Once the stroke starts, the wrists must be allowed to leave the hold.
            // Allow each hand to reach the chest in its own frame.
            if(JumpEnabled && chargeStart>=0 && moves[0].valid && moves[1].valid)
            {
                if(Mathf.Max(moves[0].downSpeed,moves[1].downSpeed)>.06f)
                {
                    // Keep the tier from the beginning of this stroke even if the hands
                    // cross a charge boundary on their way down from the estimated shoulder line.
                    if(lastDescent<0 || now-lastDescent>.10) strokeTier=ChargeSeconds;
                    lastDescent=now;
                }
                if(strokeTier>=WeakCharge &&
                   Mathf.Max(moves[0].downSpeed,moves[1].downSpeed)>=.18f)
                {
                    // Start at the last validated sample, before the fast stroke.
                    // ChargedJumpPull still requires 35mm, two downward samples and
                    // both wrists below the reference; do not discard the first 18mm.
                    chargedPull.Arm(beforeLeft,beforeRight,now,chargeReferenceHeight);
                    chargedPull.Step(left,right,now);
                    armedHeight=strokeTier>=FullCharge?1f:.30f;
                    ChargeSeconds=strokeTier;
                    pullArmed=true;
                    return;
                }
            }
            bool wasBoth=Grips.Held(0)>=0&&Grips.Held(1)>=0;
            for(int h=0;h<2;h++)
            {
                bool wasHeld=Grips.Held(h)>=0;
                Grips.Step(h,frames[h],moves[h],this);
                if(!wasHeld && Grips.Held(h)>=0) ContactBegan?.Invoke(h,frames[h].contact);
            }
            bool both=Grips.Held(0)>=0&&Grips.Held(1)>=0;
            Phase=both?Stage.Pulling:Stage.Waiting;
            if(!both) { ClearCharge(); return; }
            if(JumpEnabled)
            {
                float reference = ChargeReferenceHeight;
                if(Finite(reference) && left.wrist.y>=reference && right.wrist.y>=reference)
                {
                    // Freeze one reference for charge, hysteresis and the entire pull.
                    if(chargeStart<0) { chargeReferenceHeight=reference; chargeStart=now; }
                    ChargeSeconds=(float)(now-chargeStart);
                    if(ChargeSeconds>=FullCharge)
                    {
                        chargedPull.Arm(left,right,now,chargeReferenceHeight);
                        armedHeight=1f;
                        pullArmed=true;
                    }
                }
                else if(!Finite(reference) || Mathf.Min(left.wrist.y,right.wrist.y)<reference-.035f) ClearCharge();
                if(!JumpOnly && moves[0].valid && moves[1].valid && moves[0].delta.y>0 && moves[1].delta.y>0)
                {
                    Pull=Mathf.Max(MinimumPull,Pull-Mathf.Min(moves[0].delta.y,moves[1].delta.y));
                    Offset=Vector3.down*Pull;
                }
            }
            if(!wasBoth||!Pulling(moves[0])||!Pulling(moves[1]))return;
            ApplyOrdinaryPull(moves);
        }
        void ApplyOrdinaryPull(ClimbMotion[] moves)
        {
            if (JumpOnly) return;
            // Common movement, never the sum. A stationary hand cannot earn bilateral rise.
            Pull+=Mathf.Min(-moves[0].delta.y,-moves[1].delta.y);
            Offset=Vector3.down*Pull;
            if(!JumpOnly && Point(.5f).y<=ChestHeight){Phase=LaunchPastHolds?Stage.Landed:Stage.Automatic;automaticStart=Offset;Grips.Suspend();}
        }
    }
}
#endif
