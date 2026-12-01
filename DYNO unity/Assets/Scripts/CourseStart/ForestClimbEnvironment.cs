#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections;
using System.Collections.Generic;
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
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class ForestClimbEnvironment : MonoBehaviour
    {
        [Header("Forest sky")]
        [Tooltip("360 equirectangular skybox used while the climbing course is revealed.")]
        [SerializeField] Material skybox;
        [Tooltip("360 sky panorama revealed during rope ascent; independent of the forest skybox.")]
        [SerializeField] Material ascentSkybox;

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

        [Header("Course-floor placement")]
        [Tooltip("Moves the entire forest visual root (terrain, grass, trees, river and props) vertically to the course's fixed floor reference, preserving authored relative placement and scale.")]
        [SerializeField] bool alignFloorToCliffBase = true;
        [Tooltip("Small vertical adjustment after the floor is aligned to the cliff base.")]
        [SerializeField] float floorOffset;

        RenderState original;
        bool isApplied;
        GameObject visualRoot;
        GameObject lightingRoot;
        Terrain floorTerrain;
        Coroutine cliffAlignment;
        Transform courseAnchor;
        Transform authoredDeck;
        Vector3 authoredDeckPosition;
        Quaternion authoredDeckRotation;
        GameObject panoramaDome;
        Mesh panoramaMesh;
        Material panoramaMaterial;
        ForestVisibilityOptimization visibilityOptimization;
        GameObject groundOverlay;
        Material groundOverlayMaterial;
        Mesh groundOverlayMesh;
        readonly List<Renderer> sceneryRenderers = new List<Renderer>();
        readonly List<Volume> sceneryVolumes = new List<Volume>();
        float floorReveal, environmentReveal;
        bool stagingFinalPresentation;
        DYNOCameraGrassInstances[] grassInstances;
        public DYNOCameraGrassInstances.RenderStats GrassRenderStats
        {
            get
            {
                var total = new DYNOCameraGrassInstances.RenderStats();
                if (grassInstances != null)
                    foreach (var grass in grassInstances)
                        if (grass != null)
                        {
                            var stats = grass.LastGameStats;
                            total.clusters += stats.clusters; total.instances += stats.instances; total.draws += stats.draws;
                        }
                return total;
            }
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
        readonly HashSet<Renderer> treeRenderers = new HashSet<Renderer>();
        DYNOCameraTreeInstances[] treeInstances;
        bool debugHideGrass, debugHideTrees;
        float originalTreeDistance, originalDetailDistance;
        public void SetDebugVegetation(bool hideGrass, bool hideTrees)
        {
            if (debugHideGrass == hideGrass && debugHideTrees == hideTrees) return;
            debugHideGrass = hideGrass; debugHideTrees = hideTrees;
            UpdateVisualVisibility();
        }
#endif
        UnityEngine.Rendering.Universal.UniversalAdditionalCameraData gradingCamera;
        bool previousPostProcessing;

        void UpdateGrading(bool visible)
        {
            var camera = visible && Camera.main != null
                ? Camera.main.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() : null;
            if (camera == gradingCamera) return;
            if (gradingCamera != null) gradingCamera.renderPostProcessing = previousPostProcessing;
            gradingCamera = camera;
            if (camera != null) { previousPostProcessing = camera.renderPostProcessing; camera.renderPostProcessing = true; }
        }

        void OnEnable()
        {
            Apply();
            BindVisuals();
            SetFloorReveal(0f);
            SetEnvironmentReveal(0f);
        }
        void OnDisable()
        {
            if (skyIslands != null) skyIslands.SetAscent(0);
            skyIslandFrameCaptured = false;
            Restore();
        }
        void OnDestroy()
        {
            if (panoramaDome != null) Destroy(panoramaDome);
            if (panoramaMesh != null) Destroy(panoramaMesh);
            if (panoramaMaterial != null) Destroy(panoramaMaterial);
            if (groundOverlay != null) Destroy(groundOverlay);
            if (groundOverlayMaterial != null) Destroy(groundOverlayMaterial);
            if (groundOverlayMesh != null) Destroy(groundOverlayMesh);
        }

        ExperimentalClimbRun demoRun;
        SkyIslandBackdrop skyIslands;
        Vector3 skyIslandOrigin;
        Quaternion skyIslandRotation;
        bool skyIslandFrameCaptured;
        void UpdateSkyIslands(float ascent)
        {
            if (skyIslands == null)
            {
                var prefab = Resources.Load<GameObject>("SkyIslands/Backdrop");
                if (prefab == null) return;
                skyIslands = Instantiate(prefab, transform).GetComponent<SkyIslandBackdrop>();
            }
            if (!skyIslandFrameCaptured)
            {
                skyIslandOrigin = Camera.main.transform.position;
                var forward = Vector3.ProjectOnPlane(demoRun.transform.forward, Vector3.up);
                skyIslandRotation = forward.sqrMagnitude > .001f
                    ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
                skyIslandFrameCaptured = true;
            }
            // Outside the descending/hidden forest root. Looking around does not drag the islands.
            skyIslands.transform.SetPositionAndRotation(skyIslandOrigin, skyIslandRotation);
            skyIslands.SetAscent(ascent);
        }

        public void BindSkyCourse(ExperimentalClimbRun run)
        {
            demoRun = run;
            skyIslandFrameCaptured = false;
        }
        void LateUpdate()
        {
            UpdateGrading(environmentReveal >= .999f);
            if (courseAnchor != null)
                PlaceAt(courseAnchor.position);
            if(demoRun!=null && panoramaDome!=null && environmentReveal>=.999f && Camera.main!=null)
            {
                var skyRope=demoRun.SkyTransitionRope;
                float ascent=Mathf.Clamp01((skyRope?.TransitionAscent ?? 0)/(skyRope?.Length ?? 1));
                panoramaMaterial.SetFloat("_SkyAscent",ascent);
                UpdateSkyIslands(ascent);
                // At rest the authored skybox is the sole forest background. The rope
                // layer contains only clouds/sky, with coverage driven by actual ascent.
                bool cloudsVisible=ascent>0;
                if(panoramaDome.activeSelf!=cloudsVisible) panoramaDome.SetActive(cloudsVisible);
                panoramaDome.transform.position=Camera.main.transform.position;
                // The cloud transition changes the sky colour while its apparent distance stays constant.
                panoramaDome.transform.localScale=Vector3.one*80;
                if(visualRoot.activeSelf!=(ascent<.5f)) visualRoot.SetActive(ascent<.5f);
                return;
            }
            if (skyIslands != null) skyIslands.SetAscent(0);
            if (panoramaDome == null || environmentReveal <= .001f || Camera.main == null) return;
#if !(UNITY_VISIONOS && !UNITY_EDITOR)
            if (environmentReveal >= .999f) return;
#endif
            panoramaDome.transform.position = Camera.main.transform.position;
        }

        public void Apply()
        {
            if (lightingRoot != null) lightingRoot.SetActive(true);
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

        /// <summary>Compatibility path for old callers; new choreography uses the two stages below.</summary>
        public void SetReveal(float value)
        {
            SetFloorReveal(value);
            SetEnvironmentReveal(value);
        }

        /// <summary>Fades a Terrain_Blockout-shaped floor proxy in before exposing the real terrain.</summary>
        public void SetFloorReveal(float value)
        {
            floorReveal = Mathf.Clamp01(value);
            BindVisuals();
            EnsureGroundOverlay();
            UpdateVisualVisibility();
        }

        /// <summary>Fades the sky and forest only after the floor has begun to settle in.</summary>
        public void SetEnvironmentReveal(float value)
        {
            environmentReveal = Mathf.Clamp01(value);
            EnsurePanoramaDome();
            if (panoramaMaterial != null)
            {
                panoramaMaterial.SetFloat("_SkyAscent",0);
                panoramaMaterial.SetFloat("_Reveal", Mathf.SmoothStep(0, 1, environmentReveal));
            }
            // At either endpoint, the normal skybox provides the same image. Leaving the
            // transparent dome enabled at full reveal submits a second panoramic draw for
            // every uncovered pixel, so keep it only for the actual cross-fade interval.
            if (panoramaDome != null)
            {
#if UNITY_VISIONOS && !UNITY_EDITOR
                // PlaceholderCourseView now dissolves to Unity's native Skybox/Panoramic
                // renderer. Do not draw the transparent dome as a second, differently
                // colour-managed copy of the EXR image.
                panoramaDome.SetActive(false);
#else
                panoramaDome.SetActive(environmentReveal > .001f && environmentReveal < .999f);
#endif
            }
            UpdateVisualVisibility();
        }

        /// <summary>
        /// Primes the first real forest render while the entry veil is fully opaque.
        /// Renderer, instanced-grass and grading activation are intentionally spread
        /// across frames; all are ready before the veil starts to open.
        /// </summary>
        public IEnumerator PrewarmFinalPresentation(System.Action<float> setEnvironmentReveal,
            int rendererBatchSize = 24, int grassClusterBatchSize = 8)
        {
            BindVisuals();
            if (visualRoot == null || setEnvironmentReveal == null) yield break;

            rendererBatchSize = Mathf.Max(1, rendererBatchSize);
            grassClusterBatchSize = Mathf.Max(1, grassClusterBatchSize);
            stagingFinalPresentation = true;
            try
            {
                SetSceneryVisible(false);
                SetGrassVisible(false);
                SetVolumesVisible(false);

                // Terrain and its tree/detail system get their own frames before
                // static meshes, rather than sharing the first scenery submission.
                SetFloorReveal(1f);
                setEnvironmentReveal(.80f);
                yield return null;
                setEnvironmentReveal(.86f);
                yield return null;

                // At .95 the normal path would enable every renderer at once.
                // Enable exactly the same renderers in bounded batches instead.
                setEnvironmentReveal(.95f);
                // The first draw with a material can still create a Metal pipeline
                // even when its shader library was compiled at build time.
                var seenMaterials = new HashSet<Material>();
                var sharedMaterials = new List<Material>();
                int submitted = 0;
                foreach (var renderer in sceneryRenderers)
                {
                    if (renderer == null) continue;
                    renderer.enabled = CanShow(renderer);
                    if (!renderer.enabled) continue;
                    renderer.GetSharedMaterials(sharedMaterials);
                    bool firstUse = false;
                    foreach (var material in sharedMaterials)
                        firstUse |= material != null && seenMaterials.Add(material);
                    submitted++;
                    if (firstUse || submitted >= rendererBatchSize)
                    {
                        submitted = 0;
                        yield return null;
                    }
                }
                if (submitted > 0) yield return null;

                // Allocate and submit the grass progressively. This keeps the first
                // DrawMeshInstanced calls behind the veil and caps each frame's work.
                int maximumClusters = 0;
                if (grassInstances != null)
                    foreach (var grass in grassInstances)
                        if (grass != null)
                        {
                            grass.Visible = CanShowGrass();
                            grass.VisibleClusterLimit = 0;
                            if (grass.Visible) maximumClusters = Mathf.Max(maximumClusters, grass.ClusterCount);
                            // Each component allocates its batch cache on the next
                            // camera render; do not make every grass field allocate
                            // during the same frame.
                            yield return null;
                        }
                for (int limit = grassClusterBatchSize; limit < maximumClusters; limit += grassClusterBatchSize)
                {
                    foreach (var grass in grassInstances) if (grass != null) grass.VisibleClusterLimit = limit;
                    yield return null;
                }
                if (grassInstances != null)
                    foreach (var grass in grassInstances) if (grass != null) grass.VisibleClusterLimit = -1;
                yield return null;

                // Grade last because enabling it changes every visible pixel.
                setEnvironmentReveal(.98f);
                foreach (var volume in sceneryVolumes)
                {
                    if (volume == null) continue;
                    volume.enabled = true;
                    yield return null;
                }
                setEnvironmentReveal(1f);
                yield return null;
            }
            finally
            {
                stagingFinalPresentation = false;
                UpdateVisualVisibility();
            }
        }

        public void Restore()
        {
            if (lightingRoot != null) lightingRoot.SetActive(false);
            UpdateGrading(false);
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
        public void PlaceAt(Vector3 position)
        {
            // Native Terrain renders in world-aligned axes even if its Transform is
            // rotated. Rotate neither it nor its authored companion meshes/instances:
            // otherwise the grass/river move onto a different painted heightmap patch.
            // The climbing wall keeps the captured head yaw in its separate course root.
            transform.SetPositionAndRotation(position, Quaternion.identity);
        }

        /// <summary>Keeps the additive scene aligned with the currently generated course.</summary>
        public void FollowCourse(Transform anchor)
        {
            courseAnchor = anchor;
            if (courseAnchor != null)
            {
                PlaceAt(courseAnchor.position);
                AlignDeckToCourse(courseAnchor);
            }
        }

        void AlignDeckToCourse(Transform anchor)
        {
            if (authoredDeck == null) return;
            var forward = Vector3.ProjectOnPlane(anchor.forward, Vector3.up);
            if (forward.sqrMagnitude < .0001f) return;
            var yaw = Quaternion.LookRotation(forward.normalized, Vector3.up);
            authoredDeck.localPosition = yaw * authoredDeckPosition;
            authoredDeck.localRotation = yaw * authoredDeckRotation;
        }

        IEnumerator AlignToCliffWhenBuilt(ClimbBackdropView cliff)
        {
            while (cliff != null && !cliff.IsBuilt) yield return null;
            if (cliff == null || floorTerrain == null || visualRoot == null) yield break;

            var floorReferenceWorld = cliff.transform.TransformPoint(cliff.FloorReference);

            if (alignFloorToCliffBase)
            {
                var floorWorldY = FloorHeightAt(floorReferenceWorld);
                // All authored scenery shares this offset, including the parent's matrix
                // used by instanced grass. Never move Terrain_Blockout independently.
                visualRoot.transform.position += Vector3.up * (floorReferenceWorld.y - floorWorldY + floorOffset);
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
            authoredDeck = authoredRoot.Find("DYNO_WoodDeck_Center");
            if (authoredDeck != null)
            {
                authoredDeckPosition = authoredDeck.localPosition;
                authoredDeckRotation = authoredDeck.localRotation;
            }
            grassInstances = visualRoot.GetComponentsInChildren<DYNOCameraGrassInstances>(true);
            floorTerrain = visualRoot.GetComponentInChildren<Terrain>(true);
#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
            treeInstances = visualRoot.GetComponentsInChildren<DYNOCameraTreeInstances>(true);
            foreach (Transform tree in visualRoot.transform) {
                if (!tree.name.StartsWith("tree_01_fuller", System.StringComparison.Ordinal) &&
                    !tree.name.StartsWith("tree_02", System.StringComparison.Ordinal)) continue;
                foreach (var renderer in tree.GetComponentsInChildren<Renderer>(true)) treeRenderers.Add(renderer);
            }
            if (floorTerrain != null) { originalTreeDistance = floorTerrain.treeDistance; originalDetailDistance = floorTerrain.detailObjectDistance; }
#endif
            if (floorTerrain == null)
                Debug.LogError("Forest environment scene is missing Terrain_Blockout.", this);

            visibilityOptimization = GetComponent<ForestVisibilityOptimization>();
            if (visibilityOptimization == null)
                visibilityOptimization = gameObject.AddComponent<ForestVisibilityOptimization>();
            visibilityOptimization.Configure(visualRoot, floorTerrain);
            foreach (var renderer in visualRoot.GetComponentsInChildren<Renderer>(true))
                sceneryRenderers.Add(renderer);
            foreach (var volume in visualRoot.GetComponentsInChildren<Volume>(true))
                sceneryVolumes.Add(volume);
            SeparateLightingFromScenery();
        }

        void SeparateLightingFromScenery()
        {
            // Hiding the forest halfway up the rope must not remove the light or
            // global grade from the still-visible course, characters and sky.
            lightingRoot = new GameObject("Forest lighting and grading");
            lightingRoot.transform.SetParent(transform, false);
            foreach (var light in visualRoot.GetComponentsInChildren<Light>(true))
                light.transform.SetParent(lightingRoot.transform, true);
            foreach (var volume in sceneryVolumes)
                if (volume != null && volume.isGlobal)
                    volume.transform.SetParent(lightingRoot.transform, true);
        }

        float FloorHeightAt(Vector3 worldPosition) => floorTerrain.SampleHeight(worldPosition) + floorTerrain.transform.position.y;

        void EnsurePanoramaDome()
        {
            if (panoramaDome != null || skybox == null) return;
            var texture = skybox.GetTexture("_MainTex");
            var shader = Resources.Load<Shader>("ForestPanoramaFade");
            if (texture == null || shader == null) return;
            panoramaDome = new GameObject("Forest panorama reveal");
            panoramaDome.name = "Forest panorama reveal";
            panoramaDome.transform.SetParent(transform, true);
            panoramaDome.transform.localScale = Vector3.one * 80;
            panoramaMesh = CreatePanoramaMesh();
            panoramaDome.AddComponent<MeshFilter>().sharedMesh = panoramaMesh;
            panoramaMaterial = new Material(shader);
            panoramaMaterial.SetTexture("_MainTex", texture);
            var skyTexture = ascentSkybox != null ? ascentSkybox.GetTexture("_MainTex") : null;
            panoramaMaterial.SetFloat("_HasSkyPanorama", skyTexture != null ? 1 : 0);
            if (skyTexture != null)
            {
                panoramaMaterial.SetTexture("_SkyTex", skyTexture);
                panoramaMaterial.SetFloat("_SkyRotationDegrees", ascentSkybox.GetFloat("_Rotation"));
                panoramaMaterial.SetColor("_SkyTint", ascentSkybox.GetColor("_Tint"));
                panoramaMaterial.SetFloat("_SkyExposure", ascentSkybox.GetFloat("_Exposure"));
            }
            panoramaMaterial.SetFloat("_RotationDegrees", skybox.HasProperty("_Rotation") ? skybox.GetFloat("_Rotation") : 0);
            // Keep the authored tint and exposure. The ascent shader handles its
            // Skybox/Panoramic HDR decoding and colour-space compensation separately.
            var tint = skybox.HasProperty("_Tint") ? skybox.GetColor("_Tint") : Color.white;
            panoramaMaterial.SetColor("_Tint", tint);
            panoramaMaterial.SetFloat("_Exposure", skybox.HasProperty("_Exposure") ? skybox.GetFloat("_Exposure") : 1);
            panoramaMaterial.SetFloat("_Reveal", 0);
            panoramaDome.AddComponent<MeshRenderer>().sharedMaterial = panoramaMaterial;
            if (Camera.main != null) panoramaDome.transform.position = Camera.main.transform.position;
        }

        // The Unity primitive sphere has only 24×16 segments. Equirectangular sampling
        // from its interpolated directions visibly breaks into coarse blocks in the
        // visionOS compositor, so use a still-small but smooth 128×64 inward panorama.
        static Mesh CreatePanoramaMesh()
        {
            const int longitudeSegments = 128;
            const int latitudeSegments = 64;
            int columns = longitudeSegments + 1;
            var vertices = new Vector3[columns * (latitudeSegments + 1)];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[longitudeSegments * latitudeSegments * 6];

            for (int latitude = 0; latitude <= latitudeSegments; latitude++)
            {
                float theta = Mathf.PI * latitude / latitudeSegments;
                float sinTheta = Mathf.Sin(theta);
                float cosTheta = Mathf.Cos(theta);
                for (int longitude = 0; longitude <= longitudeSegments; longitude++)
                {
                    float phi = Mathf.PI * 2f * longitude / longitudeSegments;
                    int vertex = latitude * columns + longitude;
                    vertices[vertex] = new Vector3(
                        sinTheta * Mathf.Cos(phi), cosTheta, sinTheta * Mathf.Sin(phi));
                    // Match Skybox/Panoramic's longitude origin and latitude direction.
                    uvs[vertex] = new Vector2(longitude / (float)longitudeSegments + .5f,
                        1f - latitude / (float)latitudeSegments);
                }
            }

            int index = 0;
            for (int latitude = 0; latitude < latitudeSegments; latitude++)
            for (int longitude = 0; longitude < longitudeSegments; longitude++)
            {
                int current = latitude * columns + longitude;
                int next = current + columns;
                triangles[index++] = current;
                triangles[index++] = current + 1;
                triangles[index++] = next;
                triangles[index++] = current + 1;
                triangles[index++] = next + 1;
                triangles[index++] = next;
            }

            var mesh = new Mesh { name = "High-density forest panorama dome" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        void EnsureGroundOverlay()
        {
            if (groundOverlay != null || floorTerrain == null || floorTerrain.terrainData == null) return;
            var shader = Resources.Load<Shader>("ForestGroundFade");
            if (shader == null) return;
            var data = floorTerrain.terrainData;
            // Do not use a flat quad here. This mesh samples Terrain_Blockout's own heightmap,
            // so the wave that grows out from the user's feet already has the authored hills
            // and slopes. The actual Terrain takes over only after the two overlap.
            groundOverlay = new GameObject("Terrain_Blockout foot reveal");
            groundOverlay.transform.SetParent(floorTerrain.transform, false);
            var meshFilter = groundOverlay.AddComponent<MeshFilter>();
            var meshRenderer = groundOverlay.AddComponent<MeshRenderer>();
            groundOverlayMesh = BuildTerrainRevealMesh(data, 97);
            meshFilter.sharedMesh = groundOverlayMesh;
            groundOverlayMaterial = new Material(shader);
            if (data.terrainLayers != null && data.terrainLayers.Length > 0 && data.terrainLayers[0] != null)
                groundOverlayMaterial.SetTexture("_BaseMap", data.terrainLayers[0].diffuseTexture);
            groundOverlayMaterial.SetFloat("_Opacity", 0);
            meshRenderer.sharedMaterial = groundOverlayMaterial;
        }

        static Mesh BuildTerrainRevealMesh(TerrainData data, int resolution)
        {
            int count = Mathf.Max(2, resolution);
            var vertices = new Vector3[count * count];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[(count - 1) * (count - 1) * 6];
            for (int z = 0; z < count; z++)
            for (int x = 0; x < count; x++)
            {
                float u = x / (float)(count - 1);
                float v = z / (float)(count - 1);
                int index = z * count + x;
                vertices[index] = new Vector3(u * data.size.x, data.GetInterpolatedHeight(u, v) + .025f, v * data.size.z);
                uvs[index] = new Vector2(u, v);
            }
            int triangle = 0;
            for (int z = 0; z < count - 1; z++)
            for (int x = 0; x < count - 1; x++)
            {
                int a = z * count + x;
                int b = a + 1;
                int c = a + count;
                triangles[triangle++] = a; triangles[triangle++] = c; triangles[triangle++] = b;
                triangles[triangle++] = b; triangles[triangle++] = c; triangles[triangle++] = c + 1;
            }
            var mesh = new Mesh { name = "Terrain_Blockout_FootRevealMesh" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        void UpdateVisualVisibility()
        {
            if (visualRoot == null) return;
            bool active = floorReveal > .001f || environmentReveal > .001f;
            if (lightingRoot != null && lightingRoot.activeSelf != active) lightingRoot.SetActive(active);
            UpdateGrading(environmentReveal >= .999f);
            if (!stagingFinalPresentation)
            {
                SetGrassVisible(environmentReveal > .88f);
                SetSceneryVisible(environmentReveal > .88f);
                SetVolumesVisible(environmentReveal >= .999f);
            }
            if (visualRoot.activeSelf != active) visualRoot.SetActive(active);
            if (!active) return;

            // The Terrain_Blockout-shaped mesh starts at the user's feet and grows outward.
            // Once it covers the same heightmap, the authored Terrain takes over underneath.
            float terrainReveal = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.84f, .93f, floorReveal));
            float overlayOut = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.85f, 1, floorReveal));
            if (groundOverlay != null) groundOverlay.SetActive(overlayOut > .001f);
            if (groundOverlayMaterial != null)
            {
                groundOverlayMaterial.SetFloat("_Opacity", overlayOut);
                groundOverlayMaterial.SetFloat("_Reveal", floorReveal);
                var data = floorTerrain != null ? floorTerrain.terrainData : null;
                var eyePosition = Camera.main != null ? Camera.main.transform.position : transform.position;
                var localFoot = floorTerrain != null ? floorTerrain.transform.InverseTransformPoint(eyePosition) : Vector3.zero;
                if (data != null)
                    groundOverlayMaterial.SetVector("_RevealCenter", new Vector4(
                        Mathf.Clamp01(localFoot.x / Mathf.Max(.001f, data.size.x)),
                        Mathf.Clamp01(localFoot.z / Mathf.Max(.001f, data.size.z)), 0, 0));
            }
            if (floorTerrain != null)
            {
                floorTerrain.drawHeightmap = terrainReveal > .001f;
                floorTerrain.drawTreesAndFoliage = environmentReveal > .72f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
                floorTerrain.treeDistance = debugHideTrees ? 0 : originalTreeDistance;
                floorTerrain.detailObjectDistance = debugHideGrass ? 0 : originalDetailDistance;
#endif
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
            if (treeInstances != null) foreach (var trees in treeInstances) if (trees != null) trees.enabled = !debugHideTrees;
#endif
        }

        bool CanShow(Renderer renderer)
        {
            if (renderer == null) return false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
            if (debugHideTrees && treeRenderers.Contains(renderer)) return false;
#endif
            return true;
        }

        void SetSceneryVisible(bool visible)
        {
            foreach (var renderer in sceneryRenderers) if (renderer != null) renderer.enabled = visible && CanShow(renderer);
        }

        void SetGrassVisible(bool visible)
        {
            if (grassInstances == null) return;
            foreach (var grass in grassInstances) if (grass != null)
            {
                grass.Visible = visible && CanShowGrass();
                grass.VisibleClusterLimit = -1;
            }
        }

        bool CanShowGrass()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
            return !debugHideGrass;
#else
            return true;
#endif
        }

        void SetVolumesVisible(bool visible)
        {
            // Use the designer's grade only once fully immersed; mixed-space entry/exit
            // retains its existing colour path and camera settings are restored on teardown.
            foreach (var volume in sceneryVolumes) if (volume != null) volume.enabled = visible;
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
