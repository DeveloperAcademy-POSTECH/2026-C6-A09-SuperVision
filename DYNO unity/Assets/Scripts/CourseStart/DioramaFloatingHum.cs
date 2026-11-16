#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
namespace SuperVision.CourseStart
{
    // A quiet, local floating sound; never attached to measurement or gameplay input.
    [DefaultExecutionOrder(200)]
    public sealed class DioramaFloatingHum : MonoBehaviour
    {
        public float gain=.14f, fadeSeconds=.35f;
        // Audio sample time is the visual clock too, so looping and pause cannot drift.
        public float PlaybackSeconds => source != null && source.clip != null
            ? (float)source.timeSamples / source.clip.frequency : 0f;
        public bool HasPulseClock => source != null && source.clip != null;
        AudioSource source;
        Transform anchor;
        DevelopmentCourseController controller;
        ClimbingAudioDirector director;
        bool floating=true, paused;
        float envelope;
        public void Initialize(Transform target){
            anchor=target;
            controller=GetComponentInParent<DevelopmentCourseController>();
            director=GetComponentInParent<ClimbingAudioDirector>();
            source=gameObject.AddComponent<AudioSource>();
            source.clip=Resources.Load<AudioClip>("ClimbingAudio/DioramaHum");
            source.playOnAwake=false;source.loop=true;source.volume=0;
            source.spatialBlend=1;source.dopplerLevel=0;
            source.rolloffMode=AudioRolloffMode.Linear;source.minDistance=.25f;source.maxDistance=2.5f;
            if(source.clip!=null)source.Play();
        }
        public void SetFloating(bool value){floating=value;}
        void LateUpdate(){
            if(source==null)return;
            if(anchor!=null)transform.position=anchor.position;
            bool pause=controller!=null && (controller.CurrentPhase==DevelopmentCourseController.Phase.Paused || controller.SystemSuspended);
            if(pause!=paused){if(pause)source.Pause();else source.UnPause();paused=pause;}
            if(paused)return;
            envelope=Mathf.MoveTowards(envelope,floating?1:0,Time.unscaledDeltaTime/Mathf.Max(.01f,fadeSeconds));
            source.volume=Mathf.Clamp01(gain)*envelope*(director!=null?director.EffectsVolume:1);
            if(!floating && envelope<=0 && source.isPlaying)source.Stop();
        }
        public void Stop(){floating=false;envelope=0;if(source!=null)source.Stop();}
        void OnDisable(){Stop();}
        void OnDestroy(){Stop();}
    }
}
#endif
