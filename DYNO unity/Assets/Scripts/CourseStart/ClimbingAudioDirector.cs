#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;

namespace SuperVision.CourseStart
{
    /// <summary>
    /// Owns course-wide audio. Hold-local feedback stays on HoldFeedbackController;
    /// this component only manages music, ambience, countdowns, and end-of-run cues.
    /// </summary>
    public sealed class ClimbingAudioDirector : MonoBehaviour
    {
        const string AudioRoot = "ClimbingAudio/";
        AudioSource musicSource;
        AudioSource ambienceSource;
        AudioSource effectsSource;
        float musicVolume = 1f;
        float musicGain=1f;
        AudioClip ropeMusic;
        float effectsVolume = 1f;
        public float EffectsVolume => effectsVolume;

        void Awake()
        {
            musicSource = CreateSource("Climbing BGM", true);
            ambienceSource = CreateSource("Forest ambience", true);
            effectsSource = CreateSource("Gameplay cues", false);
        }

        public void BeginClimb(AudioClip optionalMusic = null, bool forestOnly = false)
        {
            ropeMusic=optionalMusic != null ? optionalMusic : Load("CottageCore");
            musicGain=forestOnly ? 0 : 1;
            if (forestOnly) Stop(musicSource);
            else PlayLoop(musicSource,ropeMusic,.42f*musicVolume);
            PlayLoop(ambienceSource, Load("Forest"), 0.34f * musicVolume);
        }

        public void SetRopeAscent(float metres)
        {
            if (metres <= 0)
            {
                if (musicSource.clip != null) Stop(musicSource);
                musicGain=0;
                return;
            }
            musicGain=Mathf.Max(musicGain,Mathf.SmoothStep(0,1,Mathf.Clamp01(metres/.8f)));
            if (musicSource.clip == null) PlayLoop(musicSource,ropeMusic,0);
            musicSource.volume=.42f*musicVolume*musicGain;
        }

        public void StopClimb()
        {
            Stop(musicSource);
            Stop(ambienceSource);
            Stop(effectsSource);
        }

        public void PauseClimb()
        {
            Pause(musicSource);
            Pause(ambienceSource);
            Pause(effectsSource); // Freeze an in-flight countdown with the preparation timer.
        }

        public void ResumeClimb()
        {
            UnPause(musicSource);
            UnPause(ambienceSource);
            UnPause(effectsSource);
        }

        public void SetVolumes(float music, float effects)
        {
            musicVolume = Mathf.Clamp01(music);
            effectsVolume = Mathf.Clamp01(effects);
            if (musicSource != null) musicSource.volume = 0.42f * musicVolume * musicGain;
            if (ambienceSource != null) ambienceSource.volume = 0.34f * musicVolume;
            if (effectsSource != null) effectsSource.volume = effectsVolume;
        }

        public void PlayStartCountdown() => PlayEffect("StartCountDown", 0.88f);
        public void PlayTimeWarning() => PlayEffect("TimeCount", 0.94f);
        public void PlayOutcome(bool completed) => PlayEffect(completed ? "Completed" : "Uncompleted", completed ? 0.707946f : 0.5f);

        AudioSource CreateSource(string sourceName, bool loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.name = sourceName;
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            return source;
        }

        void PlayEffect(string name, float volume)
        {
            AudioClip clip = Load(name);
            if (clip != null && effectsSource != null)
                effectsSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        static void PlayLoop(AudioSource source, AudioClip clip, float volume)
        {
            if (source == null || clip == null)
                return;
            if (source.clip == clip && source.isPlaying)
            {
                source.volume = volume;
                return;
            }
            source.Stop();
            source.clip = clip;
            source.volume = volume;
            source.Play();
        }

        static void Stop(AudioSource source)
        {
            if (source == null) return;
            source.Stop();
            source.clip = null;
        }

        static void Pause(AudioSource source)
        {
            if (source != null && source.isPlaying)
                source.Pause();
        }

        static void UnPause(AudioSource source)
        {
            if (source != null && source.clip != null)
                source.UnPause();
        }

        static AudioClip Load(string name) => Resources.Load<AudioClip>(AudioRoot + name);
    }
}
#endif
