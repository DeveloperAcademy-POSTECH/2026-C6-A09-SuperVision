using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.SceneManagement;

namespace SuperVision.Climbing
{
    public enum HoldFeedbackState
    {
        Idle,
        Target,
        Holding,
        Completed
    }

    /// <summary>
    /// Visual and audio reactions only: it never evaluates touches, grips, or hand tracking.
    /// Assign Visual (child), never the hold root with its collider/target transform.
    /// This component is the sole owner of a structured hold's visual state.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ClimbingHold))]
    [DefaultExecutionOrder(300)]
    public sealed class HoldFeedbackController : MonoBehaviour
    {
        [Header("Visual (child only)")]
        [SerializeField] private Transform visualRoot;
        [Tooltip("Shared model surface and state-color settings. Create variants for different hold materials or palettes.")]
        [SerializeField] private HoldVisualProfile visualProfile;
        [SerializeField] private Renderer[] visualRenderers;
        [SerializeField, Min(1f)] private float scaleResponseSpeed = 16f;
        [SerializeField, Range(0f, 0.2f)] private float holdingCompress = 0.08f;
        [SerializeField, Range(0f, 0.2f)] private float completionBounce = 0.10f;
        [SerializeField, Min(0.05f)] private float bounceDuration = 0.24f;

        [Header("State Colors")]
        [SerializeField] private Color idleColor = new Color(0.38f, 0.45f, 0.55f, 1f);
        [SerializeField] private Color targetColor = new Color(1f, 0.72f, 0.28f, 1f);
        [SerializeField] private Color holdingColor = new Color(0.50f, 0.90f, 1f, 1f);
        [SerializeField] private Color completedColor = new Color(0.25f, 0.78f, 0.64f, 1f);

        [Header("Audio (optional)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip contactClip;
        [SerializeField] private AudioClip successClip;
        [SerializeField, Range(0f, 1f)] private float contactVolume = 0.55f;
        [SerializeField, Range(0f, 1f)] private float successVolume = 0.70f;
        [Tooltip("Builds a short, low contact thud followed by dry resin ticks. The assigned contact clip remains a fallback.")]
        [SerializeField] private bool useProceduralGripSound = true;
        [Tooltip("Uses a short physical settling clatter on completion instead of the assigned success effect.")]
        [SerializeField] private bool useProceduralCompletionSound = true;
        [SerializeField, Range(0.88f, 1.12f)] private float minimumGripPitch = 0.94f;
        [SerializeField, Range(0.88f, 1.12f)] private float maximumGripPitch = 1.04f;
        [Tooltip("Creates a spatial AudioSource for legacy/reusable holds that do not have one assigned.")]
        [SerializeField] private bool createMissingAudioSource = true;

        [Header("Contact Dust (optional)")]
        [Tooltip("A short downward burst played when the hand first starts holding this hold.")]
        [FormerlySerializedAs("successParticles")]
        [SerializeField] private ParticleSystem contactDustParticles;
        [SerializeField] private Texture2D contactDustTexture;
        [Tooltip("Creates a ContactDust child when this hold has no emitter assigned.")]
        [SerializeField] private bool createMissingContactDust = true;

        [Header("Chalk Surface (optional)")]
        [Tooltip("Strength of the chalk blended into the hold material after a successful grab.")]
        [SerializeField, Range(0.1f, 1f)] private float chalkResidueOpacity = 0.70f;
        [Tooltip("Blends chalk into the hold material itself; no particle or overlay mesh is created.")]
        [SerializeField] private bool useChalkSurfaceShader = true;
        [SerializeField, Range(0.03f, 0.18f)] private float chalkSurfaceWidth = 0.085f;
        [SerializeField, Range(0.03f, 0.22f)] private float chalkSurfaceHeight = 0.105f;
        [Tooltip("Stable per-hold rotation applied to the chalk patch.")]
        [SerializeField, Range(0f, 30f)] private float chalkSurfaceRotationVariation = 14f;
        [Tooltip("Keeps the chalk mark visible until this hold or scene is reset.")]
        [SerializeField] private bool keepChalkResidueUntilReset = true;
        [SerializeField, Min(0.5f)] private float chalkResidueLifetime = 4.5f;
        [SerializeField, Range(0.1f, 2f)] private float chalkResidueFadeDuration = 1.1f;

        private Vector3 baseScale = Vector3.one;
        private bool scaleIsValid;
        private HoldFeedbackState state = HoldFeedbackState.Idle;
        private bool availableForActiveHand = true;
        private float completedAt = -100f;
        private float presentationAlpha = 1f;
        private float presentationGrowth = 1f;
        private Color? courseAccent;
        private bool lightWhenHeld;
        private float gripLight, arrivalPulse;
        private bool approachReady, correctNear, wrongNear;
        private const float RestingApproachScale = .6f;
        private float previousApproachTarget = RestingApproachScale;
        private AudioSource approachAudio;
        private AudioClip growClip, shrinkClip;
        private Vector3 approachAnchor, basePosition;
        public float ApproachScale => !approachReady || visualRoot==null ? 1 : visualRoot.localScale.x/baseScale.x;
        public void ConfigureApproachAnchor(Vector3 worldBack)
        {
            if(!lightWhenHeld || visualRoot==null) return;
            basePosition=visualRoot.localPosition;
            approachAnchor=visualRoot.InverseTransformPoint(worldBack);
            approachReady=true;
            if (approachAudio == null && audioSource != null)
            {
                approachAudio = gameObject.AddComponent<AudioSource>();
                approachAudio.playOnAwake = false;
                approachAudio.spatialBlend = audioSource.spatialBlend;
                approachAudio.rolloffMode = audioSource.rolloffMode;
                approachAudio.minDistance = audioSource.minDistance;
                approachAudio.maxDistance = audioSource.maxDistance;
                approachAudio.dopplerLevel = 0f;
                approachAudio.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
                approachAudio.volume = contactVolume;
                growClip = Resources.Load<AudioClip>("ClimbingAudio/ColorHoldGrow");
                shrinkClip = Resources.Load<AudioClip>("ClimbingAudio/ColorHoldShrink");
            }
            visualRoot.localScale=baseScale*.6f;
            visualRoot.localPosition=basePosition+visualRoot.localRotation*Vector3.Scale(baseScale-visualRoot.localScale,approachAnchor);
        }
        public void SetApproach(bool correct,bool wrong) { correctNear=correct; wrongNear=wrong; }
        public void PulseArrival() { arrivalPulse=1; ApplyStateColor(); }
        private float courseVisibility = 1f;
        private MaterialPropertyBlock propertyBlock;
        private Material contactDustMaterial;
        private AudioClip proceduralGripClip;
        private AudioClip proceduralCompletionClip;
        private ClimbingHold climbingHold;
        private bool chalkSurfaceShaderApplied;
        private float chalkResidueShownAt = -100f;
        private Transform dustSimulationFrame;
        private readonly List<ChalkAnchor> chalkAnchors = new List<ChalkAnchor>();
        private readonly List<Material> chalkMaterials = new List<Material>();
        private sealed class ChalkAnchor
        {
            public Renderer renderer;
            public Vector3 center, width, height;
            public bool hasWorldFrame;
            public Matrix4x4 worldFrame;
            public Vector3 worldCenter, tangent, bitangent, normal;
            public Vector4 size;
        }

        /// <summary>Optional unscaled moving course frame; legacy fixed courses use world space.</summary>
        public void ConfigureDustFrame(Transform frame)
        {
            dustSimulationFrame = frame;
            if (contactDustParticles == null) return;
            contactDustParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = contactDustParticles.main;
            main.customSimulationSpace = frame;
            main.simulationSpace = frame != null ? ParticleSystemSimulationSpace.Custom : ParticleSystemSimulationSpace.World;
        }

        private void OnDisable() { ResetFeedback(); }
        private void OnDestroy()
        {
            ReleaseChalkMaterials();
            if (contactDustMaterial != null) Destroy(contactDustMaterial);
            if (proceduralGripClip != null) Destroy(proceduralGripClip);
            if (proceduralCompletionClip != null) Destroy(proceduralCompletionClip);
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        private static readonly int BumpScaleId = Shader.PropertyToID("_BumpScale");
        private static readonly int ParallaxMapId = Shader.PropertyToID("_ParallaxMap");
        private static readonly int ParallaxId = Shader.PropertyToID("_Parallax");
        private static readonly int ChalkMaskId = Shader.PropertyToID("_ChalkMask");
        private static readonly int ChalkStrengthId = Shader.PropertyToID("_ChalkStrength");
        private static readonly int ChalkCenterWsId = Shader.PropertyToID("_ChalkCenterWS");
        private static readonly int ChalkTangentWsId = Shader.PropertyToID("_ChalkTangentWS");
        private static readonly int ChalkBitangentWsId = Shader.PropertyToID("_ChalkBitangentWS");
        private static readonly int ChalkNormalWsId = Shader.PropertyToID("_ChalkNormalWS");
        private static readonly int ChalkSizeId = Shader.PropertyToID("_ChalkSize");

        public HoldFeedbackState State => state;

        /// <summary>Optional per-instance course marker. Model refresh, chalk and grab feedback retain it.</summary>
        public void SetCourseAccent(Color? accent,bool lightWhenHeld=false)
        {
            courseAccent = accent;
            this.lightWhenHeld=lightWhenHeld;
            ApplyStateColor();
        }

        /// <summary>Independent course preview tint; does not interfere with the scene reveal alpha.</summary>
        public void SetCourseVisibility(float visibility)
        {
            visibility = Mathf.Clamp01(visibility);
            if (Mathf.Approximately(courseVisibility, visibility)) return;
            courseVisibility = visibility;
            ApplyStateColor();
        }

        /// <summary>Dims holds that do not match the hand currently selected by the course.</summary>
        public void SetHandAvailability(bool available)
        {
            if (availableForActiveHand == available)
                return;
            availableForActiveHand = available;
            ApplyStateColor();
        }

        /// <summary>
        /// Receives the visual child and shared profile from the placement
        /// component. The hold root itself is never assigned as a visual root.
        /// </summary>
        public void ConfigureForPlacement(Transform newVisualRoot, HoldVisualProfile newVisualProfile)
        {
            visualRoot = newVisualRoot != transform ? newVisualRoot : null;
            visualProfile = newVisualProfile;
            scaleIsValid = visualRoot != null;
            if (scaleIsValid)
                baseScale = visualRoot.localScale;

            if (contactDustTexture == null && visualProfile != null)
                contactDustTexture = visualProfile.ContactDustTexture;

            HideChalkResidue();
            ReleaseChalkMaterials();
            CacheVisualRenderers(true);
            ApplyVisualProfile();
            EnsureChalkSurfaceShader();
            ApplyStateColor();
        }

        private void Awake()
        {
            climbingHold = GetComponent<ClimbingHold>();
            if (visualRoot == transform)
            {
                Debug.LogWarning("[HoldFeedback] Visual Root must be a child: root scaling would change the hold's collider/target.", this);
                visualRoot = null;
            }

            if (visualRoot != null)
            {
                baseScale = visualRoot.localScale;
                scaleIsValid = true;
            }
            // Existing levels may still keep their renderer on the hold root.
            // CacheVisualRenderers supports that legacy layout without scaling
            // the collider or moving its reach target.
            CacheVisualRenderers();

            if (contactDustTexture == null && visualProfile != null)
                contactDustTexture = visualProfile.ContactDustTexture;

            EnsureAudioSource();
            EnsureContactDust();

            ApplyVisualProfile();
            EnsureChalkSurfaceShader();
            ConfigureContactDust();
            HideChalkResidue();
        }

        private void OnEnable()
        {
            ReleaseChalkMaterials();
            state = HoldFeedbackState.Idle;
            completedAt = -100f;
            presentationAlpha = 1f;
            presentationGrowth = 1f;
            if (scaleIsValid && visualRoot != null)
            {
                visualRoot.localScale = baseScale * (approachReady ? .6f : 1f);
                if(approachReady) visualRoot.localPosition=basePosition+visualRoot.localRotation*Vector3.Scale(baseScale-visualRoot.localScale,approachAnchor);
            }
            correctNear=wrongNear=false; gripLight=0;
            ApplyVisualProfile();
            EnsureChalkSurfaceShader();
            ApplyStateColor();
        }

        /// <summary>
        /// Call after replacing the mesh beneath Visual or after changing the
        /// assigned profile at runtime. It never changes the hold root, collider,
        /// or reach target.
        /// </summary>
        [ContextMenu("Refresh Visual Model and Profile")]
        public void RefreshVisualModelAndProfile()
        {
            HideChalkResidue();
            ReleaseChalkMaterials();
            CacheVisualRenderers(true);
            ApplyVisualProfile();
            EnsureChalkSurfaceShader();
            ApplyStateColor();
        }

        public void SetState(HoldFeedbackState next, bool silent = false)
        {
            if (state == next)
                return;

            bool wasHolding = state == HoldFeedbackState.Holding;
            state = next;
            ApplyStateColor();

            if (next == HoldFeedbackState.Holding && !silent)
            {
                PlayGripSound();
                PlayContactDust();
                ShowChalkResidue();
            }

            if (next == HoldFeedbackState.Completed)
                completedAt = silent ? -100f : Time.time;

            if (wasHolding && next != HoldFeedbackState.Holding && !silent)
                PlayReleaseSound();
        }

        public bool ExternalContactAudio { get; set; }

        private void PlayGripSound()
        {
            if (ExternalContactAudio) return;
            PlayStandardGripSound(audioSource);
        }

        // Shared by ordinary holds and one-hand contact on bilateral holds.
        public void PlayStandardGripSound(AudioSource target)
        {
            if (target == null) return;

            AudioClip clip = Resources.Load<AudioClip>("ClimbingAudio/GB2_Grunt") ?? contactClip;
            if (clip == null && useProceduralGripSound)
            {
                if (proceduralGripClip == null)
                    proceduralGripClip = CreateGripSound();
                clip = proceduralGripClip;
            }

            if (clip == null)
                return;

            float low = Mathf.Min(minimumGripPitch, maximumGripPitch);
            float high = Mathf.Max(minimumGripPitch, maximumGripPitch);
            target.pitch = Random.Range(low, high);
            target.PlayOneShot(clip, contactVolume);
        }

        private void PlayReleaseSound()
        {
            if (ExternalContactAudio) return;
            if (audioSource == null)
                return;

            AudioClip clip = Resources.Load<AudioClip>("ClimbingAudio/GB1") ?? successClip;
            if (clip == null && useProceduralCompletionSound)
            {
                if (proceduralCompletionClip == null)
                    proceduralCompletionClip = CreateCompletionClatter();
                clip = proceduralCompletionClip;
            }

            if (clip == null)
                return;

            audioSource.pitch = Random.Range(0.97f, 1.03f);
            audioSource.PlayOneShot(clip, successVolume);
        }

        private void EnsureAudioSource()
        {
            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();
            if (audioSource == null && createMissingAudioSource)
                audioSource = gameObject.AddComponent<AudioSource>();
            if (audioSource == null)
                return;

            // Keep a slight positional cue, but do not let a distant climbing hold
            // disappear under visionOS simulator/device room audio.
            audioSource.volume = 1f;
            audioSource.spatialBlend = 0.45f;
            audioSource.rolloffMode = AudioRolloffMode.Logarithmic;
            audioSource.minDistance = 1.5f;
            audioSource.maxDistance = 10f;
            audioSource.dopplerLevel = 0f;
            audioSource.playOnAwake = false;
        }

        private void EnsureContactDust()
        {
            if (contactDustParticles != null || !createMissingContactDust)
                return;

            GameObject emitter = new GameObject("ContactDust_Runtime");
            emitter.transform.SetParent(transform, false);
            contactDustParticles = emitter.AddComponent<ParticleSystem>();
        }

        // A resin hold should sound physical, not like a UI button: a low palm
        // contact is followed by several quiet, irregular finger/resin ticks.
        // Keeping it synthesized makes the feedback reusable across hold models.
        private static AudioClip CreateGripSound()
        {
            const int sampleRate = 48000;
            const float duration = 0.24f;
            int sampleCount = Mathf.RoundToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];
            uint randomState = 0x9E3779B9u;
            float lowPassedNoise = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float time = i / (float)sampleRate;
                randomState = randomState * 1664525u + 1013904223u;
                float whiteNoise = ((randomState >> 8) & 0x00FFFFFF) / 8388607.5f - 1f;
                lowPassedNoise += (whiteNoise - lowPassedNoise) * 0.12f;

                float palmContact = ResonantTap(time, 0f, 0.28f, 96f, 30f);
                float fingerTickA = ResonantTap(time, 0.025f, 0.105f, 265f, 68f);
                float fingerTickB = ResonantTap(time, 0.052f, 0.072f, 355f, 80f);
                float fingerTickC = ResonantTap(time, 0.086f, 0.044f, 225f, 72f);
                float grit = (whiteNoise - lowPassedNoise) * Mathf.Exp(-time * 52f) * 0.055f;
                float scrapeTime = Mathf.Max(0f, time - 0.012f);
                float scrape = lowPassedNoise * Mathf.Exp(-scrapeTime * 18f) * 0.042f;

                samples[i] = palmContact + fingerTickA + fingerTickB + fingerTickC + grit + scrape;
            }

            NormalizePeak(samples, 0.80f);

            AudioClip clip = AudioClip.Create("Hold_Grip_Runtime", sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateCompletionClatter()
        {
            const int sampleRate = 48000;
            const float duration = 0.15f;
            int sampleCount = Mathf.RoundToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float time = i / (float)sampleRate;
                float settle = ResonantTap(time, 0f, 0.12f, 155f, 52f);
                float tickA = ResonantTap(time, 0.024f, 0.075f, 290f, 78f);
                float tickB = ResonantTap(time, 0.061f, 0.038f, 230f, 70f);
                samples[i] = settle + tickA + tickB;
            }

            NormalizePeak(samples, 0.76f);

            AudioClip clip = AudioClip.Create("Hold_CompletionClatter_Runtime", sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float ResonantTap(float time, float startTime, float volume, float frequency, float damping)
        {
            float localTime = time - startTime;
            if (localTime < 0f)
                return 0f;

            float body = Mathf.Sin(localTime * frequency * Mathf.PI * 2f);
            float overtone = Mathf.Sin(localTime * frequency * 2.08f * Mathf.PI * 2f) * 0.16f;
            return (body + overtone) * Mathf.Exp(-localTime * damping) * volume;
        }

        private static void NormalizePeak(float[] samples, float targetPeak)
        {
            float peak = 0f;
            foreach (float sample in samples)
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            if (peak < 0.0001f)
                return;

            float gain = targetPeak / peak;
            for (int i = 0; i < samples.Length; i++)
                samples[i] = Mathf.Clamp(samples[i] * gain, -1f, 1f);
        }

        public bool OwnsVisualRenderer(Renderer renderer)
        {
            if (renderer == null || visualRenderers == null)
                return false;

            foreach (Renderer visualRenderer in visualRenderers)
            {
                if (visualRenderer == renderer)
                    return true;
            }
            return false;
        }

        /// <summary>Lets presentation fades preserve the current feedback color.</summary>
        public void SetPresentationAlpha(float alpha)
        {
            presentationAlpha = Mathf.Clamp01(alpha);
            ApplyStateColor();
        }

        // Animate only Visual; keep the fitted hold root/contact geometry stable.
        public void SetPresentationGrowth(float amount)
        {
            presentationGrowth = Mathf.Clamp01(amount);
            if (!scaleIsValid || visualRoot == null) return;
            float restingScale = approachReady ? .6f : 1f;
            visualRoot.localScale = baseScale * restingScale * presentationGrowth;
            if (approachReady)
                visualRoot.localPosition = basePosition + visualRoot.localRotation * Vector3.Scale(baseScale - visualRoot.localScale, approachAnchor);
        }

        private void LateUpdate()
        {
            float nextLight=Mathf.MoveTowards(gripLight,lightWhenHeld ? (state==HoldFeedbackState.Holding ? 1 : correctNear ? .65f : 0) : 0,
                Time.unscaledDeltaTime*(state==HoldFeedbackState.Holding ? 12f : 4f));
            if(nextLight!=gripLight || arrivalPulse>0)
            {
                gripLight=nextLight;
                arrivalPulse=Mathf.MoveTowards(arrivalPulse,0,Time.unscaledDeltaTime/.42f);
                ApplyStateColor();
            }
            if (!scaleIsValid || visualRoot == null)
            {
                UpdateChalkResidue();
                return;
            }

            float multiplier = 1f;
            switch (state)
            {
                case HoldFeedbackState.Target:
                    multiplier = 1.015f;
                    break;
                case HoldFeedbackState.Holding:
                    multiplier = 1f - holdingCompress;
                    break;
                case HoldFeedbackState.Completed:
                    multiplier = 1.015f;
                    float t = (Time.time - completedAt) / bounceDuration;
                    if (t >= 0f && t < 1f)
                        multiplier += Mathf.Sin(t * Mathf.PI) * completionBounce;
                    break;
            }

            if (approachReady)
            {
                multiplier = state == HoldFeedbackState.Holding || correctNear ? 1f : wrongNear ? .3f : RestingApproachScale;
                if (multiplier != previousApproachTarget && multiplier != RestingApproachScale &&
                    (correctNear || wrongNear) && presentationGrowth > 0 && presentationAlpha > 0 && approachAudio != null)
                {
                    approachAudio.clip = multiplier == 1f ? growClip : shrinkClip;
                    if (approachAudio.clip != null) approachAudio.Play();
                }
                previousApproachTarget = multiplier;
            }
            float k = 1f - Mathf.Exp(-(approachReady ? 12f : scaleResponseSpeed) * Time.deltaTime);
            visualRoot.localScale = Vector3.Lerp(visualRoot.localScale, baseScale * multiplier * presentationGrowth, k);
            if(approachReady) visualRoot.localPosition=basePosition+visualRoot.localRotation*Vector3.Scale(baseScale-visualRoot.localScale,approachAnchor);
            UpdateChalkResidue();
        }

        private void ApplyStateColor()
        {
            if (visualRenderers == null || visualRenderers.Length == 0)
                return;

            if (propertyBlock == null)
                propertyBlock = new MaterialPropertyBlock();

            Color color = visualProfile != null
                ? visualProfile.GetStateColor(state)
                : state switch
                {
                    HoldFeedbackState.Target => targetColor,
                    HoldFeedbackState.Holding => holdingColor,
                    HoldFeedbackState.Completed => completedColor,
                    _ => idleColor
                };
            if (courseAccent.HasValue)
                color = Color.Lerp(courseAccent.Value, Color.white,
                    state == HoldFeedbackState.Holding ? 0.35f : state == HoldFeedbackState.Completed ? 0.15f : 0f);
            if(lightWhenHeld && courseAccent.HasValue)
                color=Color.Lerp(courseAccent.Value*.55f,courseAccent.Value*1.28f,gripLight);
            color=Color.Lerp(color,Color.white,arrivalPulse*.80f);
            if (!availableForActiveHand)
                color = Color.Lerp(color, new Color(0.10f, 0.12f, 0.14f, 1f), 0.78f);
            color = Color.Lerp(new Color(.27f, .28f, .26f, color.a), color, courseVisibility);
            if(lightWhenHeld) color.a=1;
            color.a *= presentationAlpha;

            foreach (Renderer renderer in visualRenderers)
            {
                if (renderer == null || renderer.sharedMaterial == null)
                    continue;

                Material material = renderer.sharedMaterial;
                if (!material.HasProperty(BaseColorId) && !material.HasProperty(ColorId))
                    continue;

                renderer.GetPropertyBlock(propertyBlock);
                if (material.HasProperty(BaseColorId))
                    propertyBlock.SetColor(BaseColorId, color);
                if (material.HasProperty(ColorId))
                    propertyBlock.SetColor(ColorId, color);
                renderer.SetPropertyBlock(propertyBlock);
            }

        }

        private void CacheVisualRenderers(bool force = false)
        {
            // A designer can explicitly select only the renderers that should
            // react to state colors. Preserve that selection until a deliberate
            // model refresh is requested.
            if (!force && visualRenderers != null && visualRenderers.Length > 0)
                return;

            if (visualRoot == null)
            {
                // Compatibility mode for already-placed holds whose mesh and
                // collider share the root. They receive colors/profile changes;
                // only scale feedback is skipped to keep hit areas stable.
                visualRenderers = GetComponents<Renderer>();
                return;
            }

            visualRenderers = visualRoot.GetComponentsInChildren<Renderer>(true);
        }

        private void ApplyVisualProfile()
        {
            if (visualProfile == null || visualRenderers == null)
                return;

            foreach (Renderer renderer in visualRenderers)
                visualProfile.ApplyMaterials(renderer);
        }

        private void ConfigureContactDust()
        {
            if (contactDustParticles == null)
                return;

            // Runtime-created particle systems begin playing with Unity's default
            // settings. Clear that initial play before assigning duration or any
            // other Main-module values; Unity does not allow duration changes
            // while particles are alive.
            contactDustParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            // The hold mesh faces the player; rotate the cone toward world-down so
            // the burst reads as loose chalk/dust falling from the grip.
            contactDustParticles.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            ParticleSystem.MainModule main = contactDustParticles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.06f;
            main.customSimulationSpace = dustSimulationFrame;
            main.simulationSpace = dustSimulationFrame != null ? ParticleSystemSimulationSpace.Custom : ParticleSystemSimulationSpace.World;
            // Holds are authored at a 0.09 scale. Hierarchy scaling therefore
            // shrinks a 10 cm fleck to around 1 cm, making the burst invisible.
            // Local keeps the particles at a consistent real-world size while
            // still letting the emitter follow the hold.
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.95f, 1.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.005f, 0.020f);
            // Small overlapping flecks read as chalk powder; large billboards
            // read as a single white lump even when the texture is soft.
            main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.011f);
            main.startColor = new Color(1f, 0.98f, 0.93f, 0.62f);
            main.gravityModifier = 0.012f;
            main.maxParticles = 160;

            ParticleSystem.EmissionModule emission = contactDustParticles.emission;
            // EmitParams below is used instead of a serialized burst so each dust
            // fleck has a known world position and downward velocity.
            emission.enabled = false;
            emission.rateOverTime = 0f;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());

            ParticleSystem.ShapeModule shape = contactDustParticles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 15f;
            shape.radius = 0.28f;

            ParticleSystemRenderer dustRenderer =
                contactDustParticles.GetComponent<ParticleSystemRenderer>();
            if (dustRenderer != null)
            {
                dustRenderer.renderMode = ParticleSystemRenderMode.Billboard;
                dustRenderer.sortingOrder = 1;
                ApplyDustTexture(dustRenderer);
            }

            ParticleSystem.VelocityOverLifetimeModule velocity = contactDustParticles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            // A little sideways drift keeps the dust suspended rather than
            // falling as a rigid vertical column.
            velocity.x = new ParticleSystem.MinMaxCurve(-0.036f, 0.036f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.012f, 0.002f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.030f, 0.030f);

            ParticleSystem.NoiseModule noise = contactDustParticles.noise;
            noise.enabled = true;
            noise.separateAxes = true;
            noise.strengthX = new ParticleSystem.MinMaxCurve(0.024f);
            noise.strengthY = new ParticleSystem.MinMaxCurve(0.012f);
            noise.strengthZ = new ParticleSystem.MinMaxCurve(0.020f);
            noise.frequency = 0.50f;

            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.90f, 0.90f, 0.87f), 1f) },
                new[] { new GradientAlphaKey(0.72f, 0f), new GradientAlphaKey(0.22f, 0.70f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = contactDustParticles.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fade);
        }

        private void PlayContactDust()
        {
            if (contactDustParticles == null)
                return;

            if (!contactDustParticles.gameObject.activeSelf)
                contactDustParticles.gameObject.SetActive(true);

            contactDustParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            contactDustParticles.Play(true);

            // Spawn just in front of the hold so the dust cannot begin inside the
            // mesh. The particle simulation itself is in world space, so gravity
            // and velocity are consistently downward regardless of wall rotation.
            Camera viewCamera = Camera.main;
            Vector3 origin = contactDustParticles.transform.position;
            if (viewCamera != null)
            {
                Vector3 towardViewer = viewCamera.transform.position - origin;
                if (towardViewer.sqrMagnitude > 0.0001f)
                    origin += towardViewer.normalized * 0.035f;
            }
            else
                origin += contactDustParticles.transform.forward * 0.035f;

            EmitChalk(contactDustParticles, dustSimulationFrame, origin, 120);
        }

        // Long holds share the same chalk artwork, lifetime, and motion space.
        public ParticleSystem CreateTouchDust(Transform parent, Transform frame)
        {
            var emitter=Instantiate(contactDustParticles,parent,false);
            emitter.name="Long hold touch dust";
            emitter.gameObject.layer=parent.gameObject.layer;
            emitter.gameObject.SetActive(true);
            emitter.transform.localScale=Vector3.one;
            emitter.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=emitter.main;
            main.customSimulationSpace=frame;
            main.simulationSpace=ParticleSystemSimulationSpace.Custom;
            emitter.GetComponent<ParticleSystemRenderer>().forceRenderingOff=false;
            return emitter;
        }

        public static void EmitChalk(ParticleSystem emitter, Transform frame, Vector3 origin, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 spread = Random.insideUnitSphere * 0.032f;
                ParticleSystem.EmitParams dust = new ParticleSystem.EmitParams
                {
                    position = origin + spread,
                    velocity = new Vector3(
                        UnityEngine.Random.Range(-0.048f, 0.048f),
                        UnityEngine.Random.Range(-0.015f, 0.008f),
                        UnityEngine.Random.Range(-0.042f, 0.042f)),
                    startLifetime = UnityEngine.Random.Range(0.95f, 1.45f),
                    startSize = UnityEngine.Random.Range(0.004f, 0.011f),
                    startColor = new Color(1f, 0.98f, 0.93f, 0.70f)
                };
                if (frame != null)
                {
                    dust.position = frame.InverseTransformPoint(dust.position);
                    dust.velocity = frame.InverseTransformVector(dust.velocity);
                }
                emitter.Emit(dust, 1);
            }
        }

        private void ApplyDustTexture(ParticleSystemRenderer dustRenderer)
        {
            Material sourceMaterial = visualProfile != null && visualProfile.ContactDustMaterial != null
                ? visualProfile.ContactDustMaterial
                : dustRenderer.sharedMaterial;
            if (contactDustTexture == null || sourceMaterial == null)
                return;

            if (contactDustMaterial == null)
            {
                contactDustMaterial = new Material(sourceMaterial)
                {
                    name = "ContactDust_Runtime"
                };

                if (contactDustMaterial.HasProperty(BaseMapId))
                    contactDustMaterial.SetTexture(BaseMapId, contactDustTexture);
                if (contactDustMaterial.HasProperty(MainTexId))
                    contactDustMaterial.SetTexture(MainTexId, contactDustTexture);
            }

            dustRenderer.sharedMaterial = contactDustMaterial;
        }

        private void ShowChalkResidue()
        {
            ShowChalkSurfaceResidue();
        }

        private bool ShowChalkSurfaceResidue()
        {
            if (!useChalkSurfaceShader || visualProfile == null || visualProfile.ChalkContactTexture == null ||
                !EnsureChalkSurfaceShader())
                return false;

            Camera viewCamera = Camera.main;
            Vector3 visualCenter = GetVisualCenter();
            Vector3 normal = viewCamera != null ? viewCamera.transform.position - visualCenter : transform.forward;
            if (normal.sqrMagnitude < 0.0001f)
                normal = transform.forward;
            normal.Normalize();

            Vector3 point = TryGetVisualBounds(out Bounds visualBounds)
                ? EstimateVisualSurfacePoint(visualBounds, normal)
                : visualCenter;
            if (TryProjectToHoldSurface(point, out Vector3 hitPoint, out Vector3 hitNormal) &&
                Vector3.Dot(hitPoint - visualCenter, normal) >= Vector3.Dot(point - visualCenter, normal) - 0.004f)
            {
                point = hitPoint;
                normal = hitNormal;
            }

            Vector3 tangent = viewCamera != null ? viewCamera.transform.right : transform.right;
            tangent = Vector3.ProjectOnPlane(tangent, normal).normalized;
            if (tangent.sqrMagnitude < 0.0001f)
                tangent = transform.right;
            Vector3 bitangent = Vector3.Cross(normal, tangent).normalized;
            Quaternion rotation = Quaternion.AngleAxis(GetChalkSurfaceRotationRadians() * Mathf.Rad2Deg, normal);
            tangent = rotation * tangent;
            bitangent = rotation * bitangent;

            chalkAnchors.Clear();
            foreach (Renderer renderer in visualRenderers)
            {
                if (renderer == null || !renderer.enabled || renderer is ParticleSystemRenderer)
                    continue;
                chalkAnchors.Add(new ChalkAnchor {
                    renderer = renderer,
                    center = renderer.transform.InverseTransformPoint(point),
                    width = renderer.transform.InverseTransformVector(tangent * chalkSurfaceWidth),
                    height = renderer.transform.InverseTransformVector(bitangent * chalkSurfaceHeight)
                });
                if (propertyBlock == null)
                    propertyBlock = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetTexture(ChalkMaskId, visualProfile.ChalkContactTexture);
                propertyBlock.SetFloat(ChalkStrengthId, chalkResidueOpacity);
                propertyBlock.SetVector(ChalkCenterWsId, point);
                propertyBlock.SetVector(ChalkTangentWsId, tangent);
                propertyBlock.SetVector(ChalkBitangentWsId, bitangent);
                propertyBlock.SetVector(ChalkNormalWsId, normal);
                propertyBlock.SetVector(ChalkSizeId, new Vector4(chalkSurfaceWidth, chalkSurfaceHeight, 0f, 0f));
                renderer.SetPropertyBlock(propertyBlock);
            }

            chalkResidueShownAt = Time.time;
            return true;
        }

        private bool EnsureChalkSurfaceShader()
        {
            if (chalkSurfaceShaderApplied)
                return true;

            Shader shader = Resources.Load<Shader>("HoldChalkSurface");
            if (shader == null || visualRenderers == null || visualRenderers.Length == 0)
                return false;

            foreach (Renderer renderer in visualRenderers)
            {
                if (renderer == null || renderer is ParticleSystemRenderer)
                    continue;
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null) continue;
                    materials[i] = new Material(materials[i]) { shader = shader };
                    ApplyHoldSurfaceDetail(materials[i]);
                    chalkMaterials.Add(materials[i]);
                }
                renderer.materials = materials;
            }
            chalkSurfaceShaderApplied = true;
            return true;
        }

        private static void ApplyHoldSurfaceDetail(Material material)
        {
            if (material == null)
                return;

            Texture2D normal = Resources.Load<Texture2D>("HoldTextures/grey_plaster_nor_gl_2k");
            Texture2D height = Resources.Load<Texture2D>("HoldTextures/grey_plaster_bump_2k");
            if (normal != null)
            {
                material.SetTexture(BumpMapId, normal);
                material.SetFloat(BumpScaleId, 0.35f);
            }
            if (height != null)
            {
                material.SetTexture(ParallaxMapId, height);
                material.SetFloat(ParallaxId, 0.006f);
            }
        }

        private void ReleaseChalkMaterials()
        {
            foreach (Material material in chalkMaterials)
                if (material != null)
                    Destroy(material);
            chalkMaterials.Clear();
            chalkSurfaceShaderApplied = false;
        }


        private static Vector3 EstimateVisualSurfacePoint(Bounds bounds, Vector3 normal)
        {
            Vector3 extent = bounds.extents;
            float distance = Mathf.Abs(normal.x) * extent.x +
                             Mathf.Abs(normal.y) * extent.y +
                             Mathf.Abs(normal.z) * extent.z;
            return bounds.center + normal * distance;
        }

        readonly List<Collider> chalkColliders = new List<Collider>();

        private bool TryProjectToHoldSurface(Vector3 target, out Vector3 point, out Vector3 normal)
        {
            Camera viewCamera = Camera.main;
            Vector3 rayOrigin = viewCamera != null ? viewCamera.transform.position : target + transform.forward * 2f;
            Vector3 direction = target - rayOrigin;
            float distance = direction.magnitude;
            point = Vector3.zero;
            normal = Vector3.forward;
            if (distance < 0.0001f)
                return false;

            direction /= distance;
            // Refresh only when stamping chalk, using a reusable list. This also catches
            // nested model replacements and colliders added since the preceding stamp.
            GetComponentsInChildren(true, chalkColliders);
            var ray = new Ray(rayOrigin, direction);
            float closestDistance = float.PositiveInfinity;
            bool tied = false;
            foreach (Collider collider in chalkColliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy ||
                    collider.gameObject.scene.GetPhysicsScene() != Physics.defaultPhysicsScene ||
                    !collider.Raycast(ray, out var hit, distance + 2f))
                    continue;
                if (hit.distance == closestDistance) { tied = true; continue; }
                if (hit.distance > closestDistance) continue;
                tied = false;
                closestDistance = hit.distance;
                point = hit.point;
                normal = hit.normal;
            }
            // RaycastAll's order is unspecified. Retain its existing tie choice for
            // overlapping equal-distance surfaces instead of choosing by hierarchy order.
            if (tied)
            {
                closestDistance = float.PositiveInfinity;
                foreach (var hit in Physics.RaycastAll(rayOrigin, direction, distance + 2f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider == null ||
                        !(hit.collider.transform == transform || hit.collider.transform.IsChildOf(transform)) ||
                        hit.distance >= closestDistance) continue;
                    closestDistance = hit.distance; point = hit.point; normal = hit.normal;
                }
            }
            return closestDistance < float.PositiveInfinity;
        }


        private Vector3 GetVisualCenter()
        {
            return TryGetVisualBounds(out Bounds visualBounds)
                ? visualBounds.center
                : visualRoot != null ? visualRoot.position : transform.position;
        }

        private bool TryGetVisualBounds(out Bounds bounds)
        {
            bool hasBounds = false;
            bounds = new Bounds();
            if (visualRenderers == null)
                return false;

            foreach (Renderer renderer in visualRenderers)
            {
                if (renderer == null || !renderer.enabled)
                    continue;
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                    bounds.Encapsulate(renderer.bounds);
            }
            return hasBounds;
        }


        private float GetChalkSurfaceRotationRadians()
        {
            string id = climbingHold != null ? climbingHold.HoldId : gameObject.name;
            int hash = 17;
            foreach (char character in id)
                hash = hash * 31 + character;
            float normalized = Mathf.Repeat(hash * 0.6180339f, 1f);
            return Mathf.Lerp(-chalkSurfaceRotationVariation, chalkSurfaceRotationVariation, normalized) * Mathf.Deg2Rad;
        }

        private void UpdateChalkResidue()
        {
            if (!chalkSurfaceShaderApplied || chalkResidueShownAt < 0f) return;
            // Renderer-local anchors also follow model compression/bounce and parent rotation.
            for (int i = 0; i < chalkAnchors.Count; i++)
            {
                var anchor = chalkAnchors[i];
                if (anchor.renderer == null) continue;
                var frame = anchor.renderer.transform;
                var world = frame.localToWorldMatrix;
                bool basisChanged = !anchor.hasWorldFrame || !SameChalkBasis(world, anchor.worldFrame);
                // Transform matrices are affine. The nine basis elements were already
                // checked above; only translation remains, avoiding a second full comparison.
                if (basisChanged || world.m03 != anchor.worldFrame.m03 ||
                    world.m13 != anchor.worldFrame.m13 || world.m23 != anchor.worldFrame.m23)
                {
                    // Keep the existing TransformPoint/TransformVector calculations.
                    // Translation changes the center, but not the chalk's surface basis.
                    if (basisChanged)
                    {
                        var width = frame.TransformVector(anchor.width);
                        var height = frame.TransformVector(anchor.height);
                        anchor.tangent = width.normalized;
                        anchor.bitangent = height.normalized;
                        anchor.normal = Vector3.Cross(width, height).normalized;
                        anchor.size = new Vector4(width.magnitude, height.magnitude, 0, 0);
                    }
                    anchor.worldCenter = frame.TransformPoint(anchor.center);
                    anchor.worldFrame = world;
                    anchor.hasWorldFrame = true;
                }
                // Other presentation code owns color/opacity and preserves these chalk
                // fields. Keep its values and restore our basis if the block was cleared.
                anchor.renderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetVector(ChalkCenterWsId, anchor.worldCenter);
                if (basisChanged || !propertyBlock.GetVector(ChalkSizeId).Equals(anchor.size))
                {
                    propertyBlock.SetVector(ChalkTangentWsId, anchor.tangent);
                    propertyBlock.SetVector(ChalkBitangentWsId, anchor.bitangent);
                    propertyBlock.SetVector(ChalkNormalWsId, anchor.normal);
                    propertyBlock.SetVector(ChalkSizeId, anchor.size);
                }
                anchor.renderer.SetPropertyBlock(propertyBlock);
            }
            if (keepChalkResidueUntilReset) return;
            float elapsed = Time.time - chalkResidueShownAt;
            if (elapsed >= chalkResidueLifetime)
            {
                HideChalkResidue();
                return;
            }

            float fadeStart = Mathf.Max(0f, chalkResidueLifetime - chalkResidueFadeDuration);
            float alpha = elapsed <= fadeStart
                ? chalkResidueOpacity
                : chalkResidueOpacity * (1f - Mathf.InverseLerp(fadeStart, chalkResidueLifetime, elapsed));
            SetChalkSurfaceStrength(alpha);
        }

        private static bool SameChalkBasis(Matrix4x4 a, Matrix4x4 b) =>
            a.m00 == b.m00 && a.m01 == b.m01 && a.m02 == b.m02 &&
            a.m10 == b.m10 && a.m11 == b.m11 && a.m12 == b.m12 &&
            a.m20 == b.m20 && a.m21 == b.m21 && a.m22 == b.m22;

        private void HideChalkResidue()
        {
            chalkResidueShownAt = -100f;
            chalkAnchors.Clear();
            SetChalkSurfaceStrength(0f);
        }

        private void SetChalkSurfaceStrength(float strength)
        {
            if (!chalkSurfaceShaderApplied || visualRenderers == null)
                return;

            foreach (Renderer renderer in visualRenderers)
            {
                if (renderer == null)
                    continue;
                if (propertyBlock == null)
                    propertyBlock = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetFloat(ChalkStrengthId, strength);
                renderer.SetPropertyBlock(propertyBlock);
            }
        }

        /// <summary>Restores this hold for an in-place course restart.</summary>
        public void ResetFeedback()
        {
            if (contactDustParticles != null)
                contactDustParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            previousApproachTarget = RestingApproachScale;
            if (approachAudio != null) approachAudio.Stop();
            state = HoldFeedbackState.Idle;
            completedAt = -100f;
            presentationAlpha = 1f;
            presentationGrowth = 1f;
            availableForActiveHand = true;
            HideChalkResidue();
            if (scaleIsValid && visualRoot != null)
            {
                visualRoot.localScale = baseScale * (approachReady ? .6f : 1f);
                if(approachReady) visualRoot.localPosition=basePosition+visualRoot.localRotation*Vector3.Scale(baseScale-visualRoot.localScale,approachAnchor);
            }
            correctNear=wrongNear=false; gripLight=0;
            ApplyStateColor();
        }
    }
}
