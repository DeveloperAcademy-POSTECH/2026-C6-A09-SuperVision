#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections;
using System.Collections.Generic;
using SuperVision.ExperimentalClimb;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperVision.CourseStart
{
    /// <summary>
    /// Designer-owned visual profile for the climbing forest. Put this component on the
    /// ClimbEnvironment prefab; it changes global RenderSettings only while that prefab exists.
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

        [Header("Forest floor")]
        [Tooltip("The terrain data copied from Lv_Forest. Keep its Terrain Layer assets together when moving it.")]
        [SerializeField] TerrainData terrainData;
        [SerializeField] Material terrainMaterial;
        [SerializeField] Vector3 terrainPosition = new Vector3(-60f, 0f, -60f);
        [Min(1f), SerializeField] float terrainPixelError = 5f;

        [Header("Cliff-base placement")]
        [Tooltip("Moves the forest floor vertically so it meets the generated cliff's lowest edge. The terrain's authored scale and X/Z position stay unchanged.")]
        [SerializeField] bool alignFloorToCliffBase = true;
        [Tooltip("Small vertical adjustment after the floor is aligned to the cliff base.")]
        [SerializeField] float floorOffset;

        [Header("Forest lighting")]
        [SerializeField] bool addDirectionalLight = true;
        [SerializeField] Color directionalLightColor = Color.white;
        [Min(0f), SerializeField] float directionalLightIntensity = 2f;
        [SerializeField] Vector3 directionalLightEuler = new Vector3(50f, -30f, 0f);
        [SerializeField] VolumeProfile volumeProfile;

        [Header("Cliff-base rocks")]
        [Tooltip("Natural boulders around the generated cliff. Their X/Z coordinates are relative to the climbing wall; they never create holds or UI.")]
        [SerializeField] ForestRockPlacement[] rocks;

        RenderState original;
        bool isApplied;
        GameObject visualRoot;
        Terrain floorTerrain;
        readonly List<(GameObject rock, ForestRockPlacement placement)> builtRocks = new();
        Coroutine cliffAlignment;

        void OnEnable()
        {
            Apply();
            BuildVisuals();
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

            SnapRocksToFloor();
            cliffAlignment = null;
        }

        void BuildVisuals()
        {
            if (visualRoot != null) return;
            visualRoot = new GameObject("Lv_Forest visuals");
            visualRoot.transform.SetParent(transform, false);

            BuildTerrain();
            BuildLight();
            BuildVolume();
            BuildRocks();
        }

        void BuildTerrain()
        {
            if (terrainData == null) return;
            var terrainObject = Terrain.CreateTerrainGameObject(terrainData);
            terrainObject.name = "Terrain_Blockout";
            terrainObject.transform.SetParent(visualRoot.transform, false);
            terrainObject.transform.localPosition = terrainPosition;
            floorTerrain = terrainObject.GetComponent<Terrain>();
            floorTerrain.heightmapPixelError = terrainPixelError;
            floorTerrain.treeDistance = 5000f;
            floorTerrain.treeBillboardDistance = 50f;
            floorTerrain.treeCrossFadeLength = 5f;
            floorTerrain.treeMaximumFullLODCount = 50;
            floorTerrain.detailObjectDistance = 80f;
            floorTerrain.detailObjectDensity = 1f;
            floorTerrain.basemapDistance = 1000f;
            floorTerrain.shadowCastingMode = ShadowCastingMode.On;
            floorTerrain.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            floorTerrain.drawHeightmap = true;
            floorTerrain.drawInstanced = false;
            floorTerrain.drawTreesAndFoliage = true;
            floorTerrain.materialTemplate = terrainMaterial;
        }

        void BuildLight()
        {
            if (!addDirectionalLight) return;
            var light = new GameObject("Forest Directional Light").AddComponent<Light>();
            light.transform.SetParent(visualRoot.transform, false);
            light.transform.localPosition = new Vector3(0f, 3f, 0f);
            light.transform.localRotation = Quaternion.Euler(directionalLightEuler);
            light.type = LightType.Directional;
            light.color = directionalLightColor;
            light.intensity = directionalLightIntensity;
            light.colorTemperature = 5000f;
            light.useColorTemperature = true;
            light.shadows = LightShadows.Soft;
        }

        void BuildVolume()
        {
            if (volumeProfile == null) return;
            var volume = new GameObject("Forest Global Volume").AddComponent<Volume>();
            volume.transform.SetParent(visualRoot.transform, false);
            volume.isGlobal = true;
            volume.priority = 0f;
            volume.sharedProfile = volumeProfile;
        }

        void BuildRocks()
        {
            if (rocks == null) return;
            builtRocks.Clear();
            foreach (var placement in rocks)
            {
                if (placement.prefab == null) continue;
                // Unity 6 serializes a prefab asset as Object rather than GameObject in this
                // nested data structure. Instantiate it and validate the resulting root here.
                var rock = Instantiate(placement.prefab, visualRoot.transform) as GameObject;
                if (rock == null) continue;
                rock.name = string.IsNullOrWhiteSpace(placement.label) ? placement.prefab.name : placement.label;
                rock.transform.SetLocalPositionAndRotation(placement.position, placement.rotation);
                rock.transform.localScale = placement.scale;
                builtRocks.Add((rock, placement));
            }
        }

        float FloorHeightAt(Vector3 worldPosition) => floorTerrain.SampleHeight(worldPosition) + floorTerrain.transform.position.y;

        void SnapRocksToFloor()
        {
            foreach (var item in builtRocks)
            {
                if (item.rock == null || !item.placement.snapToFloor) continue;
                var position = item.rock.transform.position;
                item.rock.transform.position = new Vector3(position.x,
                    FloorHeightAt(position) + item.placement.floorOffset, position.z);
            }
        }

        [System.Serializable]
        public struct ForestRockPlacement
        {
            public string label;
            [Tooltip("A rock prefab asset. Kept as Object so Unity 6 preserves the reference in this list.")]
            public Object prefab;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
            [Tooltip("Places this rock on the forest floor after the floor has aligned to the cliff.")]
            public bool snapToFloor;
            [Tooltip("Vertical lift above the sampled terrain surface.")]
            public float floorOffset;
        }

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
