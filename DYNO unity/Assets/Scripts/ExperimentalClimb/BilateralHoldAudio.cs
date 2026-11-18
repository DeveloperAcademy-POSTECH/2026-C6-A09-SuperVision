#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;
using SuperVision.Climbing;
namespace SuperVision.ExperimentalClimb
{
    // Small delay lets a natural two-hand arrival produce one combined sound.
    public sealed class BilateralSoundTiming
    {
        public const double PairWindow=.15;
        int previous, tier; double pending=-1;
        public Action<string> Emit;
        public void Reset(){previous=0;tier=0;pending=-1;}
        public void Step(int mask,double now,bool charging,float seconds)
        {
            int added=mask & ~previous;
            if(mask==0) pending=-1;
            if(added!=0) {
                if(mask==3) {
                    if(previous==0 || (pending>=0 && now-pending<=PairWindow)) Emit?.Invoke("TwoHands");
                    else {if(pending>=0)Emit?.Invoke("OneHand");Emit?.Invoke("SecondHandClick");}
                    pending=-1;
                } else pending=now;
            }
            if(pending>=0 && now-pending>=PairWindow){Emit?.Invoke("OneHand");pending=-1;}
            previous=mask;
            int next=!charging?0:seconds>=SummitTopOut.FullCharge?3:seconds>=SummitTopOut.YellowCharge?2:seconds>=SummitTopOut.WeakCharge?1:0;
            if(next>tier) Emit?.Invoke("Charge"+next);
            tier=next;
        }
    }
    public sealed class BilateralHoldAudio : MonoBehaviour
    {
        readonly BilateralSoundTiming timing=new BilateralSoundTiming();
        AudioSource source, singleSource;
        public HoldFeedbackController StandardFeedback { get; set; }
        AudioSource CreateSource(){
            var value=gameObject.AddComponent<AudioSource>();value.playOnAwake=false;
            value.spatialBlend=.45f;value.minDistance=1.5f;value.maxDistance=10;value.dopplerLevel=0;
            value.rolloffMode=AudioRolloffMode.Logarithmic;
            return value;
        }
        void Awake(){
            source=CreateSource();singleSource=CreateSource();
            timing.Emit=cue=>{
                if(cue=="OneHand") {StandardFeedback?.PlayStandardGripSound(singleSource);return;}
                var clip=Resources.Load<AudioClip>("ClimbingAudio/Bilateral/"+cue);
                if(clip!=null)source.PlayOneShot(clip);
            };
        }
        public void PlayLaunch(bool fullyCharged)
        {
            var clip=Resources.Load<AudioClip>(fullyCharged ? "ClimbingAudio/jump_full" : "ClimbingAudio/jump_weak");
            source.PlayOneShot(clip,.8183f);
        }
        public void Step(int mask,double now, bool charging,float seconds)=>timing.Step(mask,now,charging,seconds);
        public void Reset(){timing.Reset();if(source!=null)source.Stop();if(singleSource!=null)singleSource.Stop();}
        void OnDisable()=>Reset();
    }
    [DefaultExecutionOrder(100)]
    public sealed class CrossHoldAudioObserver : MonoBehaviour
    {
        public ExperimentalClimbRun Run;
        void LateUpdate(){
            if(Run==null || !Run.VisualsFitted)return;
            var jumps=Run.GetComponent<CrossHoldJumps>();
            for(int i=0;i<Run.Count;i++) {
                var hold=Run.Holds[i];if(!hold.IsCrossHold)continue;
                var audio=hold.GetComponent<BilateralHoldAudio>()??hold.gameObject.AddComponent<BilateralHoldAudio>();
                audio.StandardFeedback=hold.GetComponent<HoldFeedbackController>();
                if(Run.IsPaused){audio.Reset();continue;}
                var action=jumps!=null && jumps.SelectedIndex==i?jumps.ActiveAction:null;
                int mask=0;
                for(int h=0;h<2;h++)if(Run.Motor.Grips.Held(h)==i || (action!=null && action.Grips.Held(h)>=0))mask|=1<<h;
                audio.Step(mask,Time.realtimeSinceStartupAsDouble,action!=null && action.GaugeVisible,action?.ChargeSeconds??0);
            }
        }
    }
}
#endif
