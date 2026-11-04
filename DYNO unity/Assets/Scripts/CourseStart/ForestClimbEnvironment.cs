#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections;
using SuperVision.ExperimentalClimb;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperVision.CourseStart
{
    /// <summary>
    /// Designer-owned visual profile for the climbing forest. It lives on
    /// ClimbEnvironmentAnchor in Lv_Forest_ClimbEnvironment.unity.
    /// </summary>
    [AddComponentMenu("SuperVision/Environment/Forest Climb Environment")]
    [DisallowMultipleComponent]
    public sealed class ForestClimbEnvironment : MonoBehaviour
    {
        [Header("Forest sky")]
        [Tooltip("360 equirectangular skybox used while the climbing course is revealed.")]
        [SerializeField] Material skybox;

        [Header("Atmosphere")]
        [SerializeField] bool applyFog;
        [SerializeField] FogMode fogMode = FogMode.Linear;
        [SerializeField] Color fogColor = new Color(.34f, .38f, .32f, 1f);
        [Min(0f), SerializeField] float fogDensity = .01f;
        [SerializeField] float fogStartDistance = 38f;
        [SerializeField] float fogEndDistance = 82f;

        [Header("Ambient light")]
        [SerializeField] bool applyAmbientLight = true;
        [SerializeField] AmbientMode ambientMode = AmbientMode.Trilight;
        [SerializeField] Color ambientSky = new Color(.43f, .47f, .42f, 1f);
        [SerializeField] Color ambientEquator = new Color(.25f, .29f, .23f, 1f);
        [SerializeField] Color ambientGround = new Color(.12f, .14f, .10f, 1f);
        [Min(0f), SerializeField] float ambientIntensity = 1f;

        [Header("Cliff-base placement")]
        [Tooltip("Moves the forest floor vertically so it meets the generated cliff's lowest edge. The terrain's authored scale and X/Z position stay unchanged.")]
        [SerializeField] bool alignFloorToCliffBase = true;
        [Tooltip("Small vertical adjustment after the floor is aligned to the cliff base.")]
        [SerializeField] float floorOffset;

        RenderState original;
        bool isApplied;
        GameObject visualRoot;
        Terrain floorTerrain;
        Coroutine cliffAlignment;

        void OnEnable()
        {
            Apply();
            BindVisuals();
            SetReveal(0f);
        }
        void OnDisable() => Restore();

        public void Apply()
        {
            if (!isApplied)
            {
                original = RenderState.Capture();
                isApplied = true;
            }

            if (skybox != null) RenderSettings.skybox = skybox;
            if (applyFog)
            {
                RenderSettings.fog = true;
                RenderSettings.fogMode = fogMode;
                RenderSettings.fogColor = fogColor;
                RenderSettings.fogDensity = fogDensity;
                RenderSettings.fogStartDistance = fogStartDistance;
                RenderSettings.fogEndDistance = fogEndDistance;
            }
            if (applyAmbientLight)
            {
                RenderSettings.ambientMode = ambientMode;
                RenderSettings.ambientSkyColor = ambientSky;
                RenderSettings.ambientEquatorColor = ambientEquator;
                RenderSettings.ambientGroundColor = ambientGround;
                RenderSettings.ambientIntensity = ambientIntensity;
            }
            DynamicGI.UpdateEnvironment();
        }

        /// <summary>Called by the course transition; the black pre-game screen stays free of forest geometry.</summary>
        public void SetReveal(float value)
        {
            if (visualRoot != null) visualRoot.SetActive(value > .001f);
        }

        public void Restore()
        {
            if (!isApplied) return;
            original.Apply();
            isApplied = false;
            DynamicGI.UpdateEnvironment();
        }

        /// <summary>
        /// Aligns only the visual environment with the generated climbing surface. The climb,
        /// its holds, and its UI are deliberately not changed by this profile.
        /// </summary>
        public void AnchorToCliff(ClimbBackdropView cliff)
        {
            if (cliffAlignment != null) StopCoroutine(cliffAlignment);
            cliffAlignment = StartCoroutine(AlignToCliffWhenBuilt(cliff));
        }

        /// <summary>Places the authored environment beside the course without re-scaling it.</summary>
        public void PlaceAt(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
        }

        IEnumerator AlignToCliffWhenBuilt(ClimbBackdropView cliff)
        {
            while (cliff != null && !cliff.IsBuilt) yield return null;
            if (cliff == null || floorTerrain == null || visualRoot == null) yield break;

            var bounds = cliff.SurfaceMesh.bounds;
            var cliffBase = new Vector3(bounds.center.x, bounds.min.y,
                cliff.DepthAt(bounds.center.x, bounds.min.y));
            var cliffBaseWorld = cliff.transform.TransformPoint(cliffBase);

            if (alignFloorToCliffBase)
            {
                var floorWorldY = FloorHeightAt(cliffBaseWorld);
                visualRoot.transform.position += Vector3.up * (cliffBaseWorld.y - floorWorldY + floorOffset);
            }

            cliffAlignment = null;
        }

        void BindVisuals()
        {
            if (visualRoot != null) return;
            var authoredRoot = transform.Find("Lv_Forest Environment");
            if (authoredRoot == null)
            {
                Debug.LogError("Forest environment scene is missing its 'Lv_Forest Environment' root.", this);
                return;
            }
            visualRoot = authoredRoot.gameObject;
            floorTerrain = visualRoot.GetComponentInChildren<Terrain>(true);
            if (floorTerrain == null)
                Debug.LogError("Forest environment scene is missing Terrain_Blockout.", this);
        }

        float FloorHeightAt(Vector3 worldPosition) => floorTerrain.SampleHeight(worldPosition) + floorTerrain.transform.position.y;

        struct RenderState
        {
            readonly Material skybox;
            readonly bool fog;
            readonly FogMode fogMode;
            readonly Color fogColor;
            readonly float fogDensity, fogStartDistance, fogEndDistance;
            readonly AmbientMode ambientMode;
            readonly Color ambientSky, ambientEquator, ambientGround;
            readonly float ambientIntensity;

            RenderState(Material skybox, bool fog, FogMode fogMode, Color fogColor, float fogDensity,
                float fogStartDistance, float fogEndDistance, AmbientMode ambientMode, Color ambientSky,
                Color ambientEquator, Color ambientGround, float ambientIntensity)
            {
                this.skybox = skybox; this.fog = fog; this.fogMode = fogMode; this.fogColor = fogColor;
                this.fogDensity = fogDensity; this.fogStartDistance = fogStartDistance; this.fogEndDistance = fogEndDistance;
                this.ambientMode = ambientMode; this.ambientSky = ambientSky; this.ambientEquator = ambientEquator;
                this.ambientGround = ambientGround; this.ambientIntensity = ambientIntensity;
            }

            public static RenderState Capture() => new RenderState(RenderSettings.skybox, RenderSettings.fog,
                RenderSettings.fogMode, RenderSettings.fogColor, RenderSettings.fogDensity,
                RenderSettings.fogStartDistance, RenderSettings.fogEndDistance, RenderSettings.ambientMode,
                RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor,
                RenderSettings.ambientGroundColor, RenderSettings.ambientIntensity);

            public void Apply()
            {
                RenderSettings.skybox = skybox; RenderSettings.fog = fog; RenderSettings.fogMode = fogMode;
                RenderSettings.fogColor = fogColor; RenderSettings.fogDensity = fogDensity;
                RenderSettings.fogStartDistance = fogStartDistance; RenderSettings.fogEndDistance = fogEndDistance;
                RenderSettings.ambientMode = ambientMode; RenderSettings.ambientSkyColor = ambientSky;
                RenderSettings.ambientEquatorColor = ambientEquator; RenderSettings.ambientGroundColor = ambientGround;
                RenderSettings.ambientIntensity = ambientIntensity;
            }
        }
    }
}
#endif
