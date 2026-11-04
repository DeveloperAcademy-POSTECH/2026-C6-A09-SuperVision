using System;
using System.Collections.Generic;
#if !REACH_FEEDBACK_GATE_ONLY
using UnityEngine;
#endif

// Presentation-event deduplication only; it never decides whether a measurement is complete.
// Baseline a late subscriber silently. Thereafter each authoritative milestone sounds once.
public sealed class ReachFeedbackGate {
    string stream,attempt;
    long sequence;
    readonly HashSet<string> seen = new HashSet<string>();
    public bool Observe(string publication,string run,long packet,double generatedAt,string id,string kind,bool visible,double now) {
        if(string.IsNullOrEmpty(publication)||string.IsNullOrEmpty(run)||packet<1||
           double.IsNaN(generatedAt)||double.IsInfinity(generatedAt)||generatedAt>now+.5||now-generatedAt>2)return false;
        if(stream!=publication||attempt!=run) {
            stream=publication;attempt=run;sequence=packet;seen.Clear();
            if(!string.IsNullOrEmpty(id))seen.Add(id);
            return false;
        }
        if(packet<=sequence)return false;
        sequence=packet;
        if(string.IsNullOrEmpty(id)||!seen.Add(id))return false;
        // Old-but-still-displayable packets may restore visuals without replaying sound.
        return visible&&now-generatedAt<=.5&&(kind=="startRecognized"||kind=="movementCompleted"||kind=="recognition");
    }
}

#if !REACH_FEEDBACK_GATE_ONLY
// A quiet spatial earcon at the guide. No voice, background music, or platform UI sound IDs.
public sealed class ReachMeasurementFeedback : IDisposable {
    // Application-lifetime guard survives panel recreation/reactivation.
    static readonly ReachFeedbackGate gate = new ReachFeedbackGate();
    GameObject emitter;
    AudioSource source;
    AudioClip checkClip,completeClip;
    public void Present(ReachSpatialProgressState state,Vector3 position,bool enabled,float volume) {
        if(state==null)return;
        bool play=gate.Observe(state.stream,state.attempt,state.sequence,state.generatedAt,
            state.feedbackID,state.feedbackKind,state.visible,ReachSpatialProgressInbox.Now);
        if(!play||!enabled||volume<=0)return;
        if(source==null) {
            emitter=new GameObject("Reach check feedback (presentation only)");
            source=emitter.AddComponent<AudioSource>();source.playOnAwake=false;
            source.spatialBlend=1;source.dopplerLevel=0;source.rolloffMode=AudioRolloffMode.Linear;
            source.minDistance=.5f;source.maxDistance=5;
            checkClip=Create(false);completeClip=Create(true);
        }
        emitter.transform.position=position;
        source.PlayOneShot(state.feedbackKind=="movementCompleted"?completeClip:checkClip,Mathf.Clamp01(volume));
    }
    public void Move(Vector3 position) {if(emitter!=null)emitter.transform.position=position;}
    static AudioClip Create(bool complete) {
        const int rate=48000;
        const float duration=.28f;
        var samples=new float[(int)(rate*duration)];
        for(int i=0;i<samples.Length;i++) {
            float t=i/(float)rate;
            samples[i]=Tone(t,0,complete?659.25f:523.25f)+Tone(t,.09f,complete?987.77f:783.99f);
        }
        var clip=AudioClip.Create(complete?"Reach movement complete":"Reach start recognized",samples.Length,1,rate,false);
        clip.SetData(samples,0);return clip;
    }
    static float Tone(float time,float onset,float frequency) {
        float t=time-onset;if(t<0||t>.18f)return 0;
        float envelope=Mathf.Min(1,t/.008f)*Mathf.Exp(-t*24)*(1-Mathf.Clamp01((t-.15f)/.03f));
        return Mathf.Sin(2*Mathf.PI*frequency*t)*envelope*.35f;
    }
    public void Dispose() {Release(emitter);Release(checkClip);Release(completeClip);emitter=null;source=null;}
    static void Release(UnityEngine.Object value) {if(value==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(value);else UnityEngine.Object.DestroyImmediate(value);}
}
#endif
