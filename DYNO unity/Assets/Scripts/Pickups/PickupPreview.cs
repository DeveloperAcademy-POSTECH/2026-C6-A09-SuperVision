using System;
using System.Collections;
using UnityEngine;

namespace SuperVision.Pickups
{
    /// <summary>
    /// Presentation-only pickup. Game rewards are deliberately not applied here;
    /// a later game system can subscribe to Collected and decide what +10 means.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PickupPreview : MonoBehaviour
    {
        public enum Kind { Time, Score }

        [Header("Placeholder reward")]
        [SerializeField] private Kind kind;
        [SerializeField, Min(1)] private int placeholderAmount = 10;

        [Header("Preview animation")]
        [SerializeField, Min(0f)] private float idleBobHeight = .025f;
        [SerializeField, Min(0.01f)] private float idleBobCyclesPerSecond = 1.2f;
        [SerializeField, Min(0.01f)] private float popDuration = .10f;
        [SerializeField, Min(0.01f)] private float vanishDuration = .18f;
        [SerializeField, Range(1f, 2f)] private float popScale = 1.18f;

        [Header("Pickup sound")]
        [SerializeField] private AudioClip collectSound;
        [SerializeField, Range(0f, 1f)] private float collectSoundVolume = .85f;

        Vector3 initialScale;
        Vector3 initialPosition;
        Quaternion initialRotation;
        Coroutine collection;
        static Texture2D softGlowTexture;

        public Kind PickupKind => kind;
        public int PlaceholderAmount => placeholderAmount;
        public bool IsCollecting => collection != null;
        public event Action<PickupPreview> Collected;

        void Awake()
        {
            initialScale = transform.localScale;
            initialPosition = transform.localPosition;
            initialRotation = transform.localRotation;
        }

        void Update()
        {
            if (collection == null)
                transform.localPosition = initialPosition + Vector3.up *
                    (Mathf.Sin(Time.time * Mathf.PI * 2f * idleBobCyclesPerSecond) * idleBobHeight);
        }

        /// <summary>Used by the preview scene; the future hand-contact system can call this too.</summary>
        public void PreviewCollect()
        {
            if (collection == null && gameObject.activeInHierarchy)
            {
                PlayCollectSound();
                CreateGlowBurst();
                collection = StartCoroutine(CollectRoutine());
            }
        }

        public void ResetPreview()
        {
            StopAllCoroutines();
            collection = null;
            transform.localScale = initialScale;
            transform.localPosition = initialPosition;
            transform.localRotation = initialRotation;
            gameObject.SetActive(true);
        }

        IEnumerator CollectRoutine()
        {
            float elapsed = 0f;
            while (elapsed < popDuration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / popDuration);
                transform.localScale = Vector3.Lerp(initialScale, initialScale * popScale, EaseOutBack(progress));
                yield return null;
            }

            elapsed = 0f;
            while (elapsed < vanishDuration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / vanishDuration);
                transform.localScale = Vector3.Lerp(initialScale * popScale, Vector3.zero, progress * progress);
                yield return null;
            }

            Collected?.Invoke(this);
            gameObject.SetActive(false);
            collection = null;
        }

        static float EaseOutBack(float value)
        {
            float x = value - 1f;
            return 1f + 2.70158f * x * x * x + 1.70158f * x * x;
        }

        void PlayCollectSound()
        {
            if (collectSound == null || collectSoundVolume <= 0f)
                return;

            EnsureAudioListener();

            // The pickup hides before a longer sound might end, so the source lives
            // independently and can complete without leaving anything in the scene.
            var soundObject = new GameObject("Pickup collect sound");
            soundObject.transform.position = transform.position;
            var source = soundObject.AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.playOnAwake = false;
            source.PlayOneShot(collectSound, collectSoundVolume);
            Destroy(soundObject, collectSound.length + .1f);
        }

        static void EnsureAudioListener()
        {
            if (UnityEngine.Object.FindFirstObjectByType<AudioListener>() != null)
                return;

            var listenerHost = new GameObject("Pickup audio listener");
            var mainCamera = Camera.main;
            if (mainCamera != null)
                listenerHost.transform.SetPositionAndRotation(mainCamera.transform.position, mainCamera.transform.rotation);
            listenerHost.AddComponent<AudioListener>();
        }

        void CreateGlowBurst()
        {
            var firstRenderer = GetComponentInChildren<Renderer>();
            if (firstRenderer == null || firstRenderer.sharedMaterial == null)
                return;

            Color glowColor = GetGlowColor(firstRenderer.sharedMaterial);
            for (int index = 0; index < 3; index++)
                StartCoroutine(GlowRingRoutine(glowColor, index * .025f));
        }

        static Color GetGlowColor(Material material)
        {
            Color color = Color.white;
            if (material.HasProperty("_BaseColor")) color = material.GetColor("_BaseColor");
            else if (material.HasProperty("_Color")) color = material.color;
            return Color.Lerp(color, Color.white, .85f);
        }

        IEnumerator GlowRingRoutine(Color glowColor, float delay)
        {
            yield return new WaitForSeconds(delay);

            var ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ring.name = "Pickup glow ring";
            ring.transform.position = transform.position;
            var camera = Camera.main;
            if (camera != null)
                ring.transform.rotation = Quaternion.LookRotation(camera.transform.position - ring.transform.position);

            var collider = ring.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);

            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent");
            if (shader == null)
            {
                Destroy(ring);
                yield break;
            }

            var material = new Material(shader) { mainTexture = GetSoftGlowTexture() };
            ring.GetComponent<MeshRenderer>().sharedMaterial = material;

            // All rings finish before the pickup hides itself. Timed destruction is a
            // second safeguard in case the pickup is disabled or reset mid-animation.
            const float duration = .19f;
            Destroy(material, duration + .05f);
            Destroy(ring, duration + .05f);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / duration);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(.16f, 1.55f, EaseOutBack(progress));
                Color color = glowColor;
                color.a = (1f - progress) * (1f - progress) * .8f;
                material.color = color;
                yield return null;
            }
        }

        static Texture2D GetSoftGlowTexture()
        {
            if (softGlowTexture != null)
                return softGlowTexture;

            const int size = 128;
            softGlowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Pickup soft glow",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float horizontal = x / (float)(size - 1) * 2f - 1f;
                float vertical = y / (float)(size - 1) * 2f - 1f;
                float distance = Mathf.Sqrt(horizontal * horizontal + vertical * vertical);

                // A broad Gaussian band has no hard inner or outer boundary, so the
                // expanding circle reads as a diffuse halo rather than a drawn line.
                float band = Mathf.Exp(-Mathf.Pow((distance - .55f) / .16f, 2f) * 2.2f);
                float edgeFade = 1f - Mathf.SmoothStep(.76f, 1f, distance);
                softGlowTexture.SetPixel(x, y, new Color(1f, 1f, 1f, band * edgeFade));
            }

            softGlowTexture.Apply(false, true);
            return softGlowTexture;
        }
    }
}
