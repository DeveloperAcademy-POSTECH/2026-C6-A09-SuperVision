#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using System.Collections.Generic;
using System;
using SuperVision.Climbing;
using SuperVision.ExperimentalClimb;
using SuperVision.VirtualGloves;
namespace SuperVision.CourseStart
{
    // Experimental course data, background and teammate-owned hold instances stay separate.
    public sealed class PlaceholderCourseView : MonoBehaviour
    {
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_DevelopmentForestFlags();
#endif
        public Material material;
        public Material gloveMaterial;
        public GameObject holdPrefab;
        // Optional gap items (Prefabs/Pickups). Missing prefabs simply place nothing.
        public GameObject timePickupPrefab, scorePickupPrefab;
        public GameObject leftGlovePrefab, rightGlovePrefab;
        public VirtualGlovePresenter Gloves { get; private set; }
        public SuperVision.ReachAmplification.ReachAmplificationLink Amplification { get; private set; }
        public string PersonalizedWorkspaceJSON;
        public GeneratedCourseSettings generatedSettings = new GeneratedCourseSettings();
        public DemoTerrain Demo { get; set; }
        public bool LongDemoReach { get; set; }
        [Tooltip("Lower only the jump charge/pull reference by this HMD-to-estimated-shoulder offset (metres). Hold placement is unchanged.")]
        [Range(0f, .5f)] public float estimatedShoulderDrop = SummitTopOut.DefaultEstimatedShoulderDrop;
        public int courseSeed = 20261031;
        public ClimbLayoutSettings courseSettings = new ClimbLayoutSettings();
        public bool showDevelopmentWall;
        public CliffStyle cliffStyle = new CliffStyle();
        public ClimbGroundStyle groundStyle = new ClimbGroundStyle();
        [Tooltip("Visual footing width in metres, independent of the descending scenery.")]
        public float userFootplateWidth=.72f, userFootplateSurfaceOffset=.02f;
        [Tooltip("Move the visual footplate backward along the captured course heading (metres).")]
        public float userFootplateBackOffset=.15f;
        UserFootplate userFootplate;
        bool showFootplate = true;

        public void SetFootplatePreference(bool visible)
        {
            if (showFootplate == visible) return;
            showFootplate = visible;
            RefreshFootplateVisibility();
        }

        void RefreshFootplateVisibility()
        {
            if (userFootplate != null) userFootplate.SetVisible(showFootplate && floorReveal > .001f);
        }
        public ClimbBackdropView Backdrop { get; private set; }
        [Tooltip("Designer-authored forest scene loaded additively for each climbing course.")]
        public string environmentSceneName = ForestEnvironmentScene.Name;
        public Transform EnvironmentRoot { get; private set; }
        ForestClimbEnvironment forestEnvironment;
        ForestEnvironmentLoad environmentLoad;
        CourseEntryTiming entryTiming;
        ExperimentalClimbRun climbRun;
        readonly List<GameObject> spawnedHolds = new List<GameObject>();
        readonly Dictionary<GameObject, Vector3> holdBaseScales = new Dictionary<GameObject, Vector3>();
        readonly List<HoldRevealGate> holdRevealGates = new List<HoldRevealGate>();
        bool holdVisualsActivated;
        public ExperimentalClimbRun ClimbRun => climbRun;
        GameObject content;
        readonly List<(Material material, Color color)> colors = new List<(Material, Color)>();
        Camera camera;
        CameraClearFlags previousFlags;
        Color previousBackground;
        // Layer 31 is intentionally unused by the project. During the entry sequence it is
        // excluded from the camera rather than relying only on Renderer.enabled: hold model
        // swaps can create a renderer for one frame before a component gets to hide it.
        const int IntroHiddenHoldLayer = 31;
        const float NativeSkyboxCutover = .48f;
        int previousCameraCullingMask;
        bool hasPreviousCameraCullingMask;
        GameObject entryVeil;
        Material entryVeilMaterial;
        bool nativeSkyboxShown;
        public float RevealProgress { get; private set; }
        float floorReveal, cliffReveal, holdReveal, environmentReveal;
        public bool IsPrepared => content != null;
        public bool IsEnvironmentReady => forestEnvironment != null && EnvironmentRoot != null;
        public DYNOCameraGrassInstances.RenderStats GrassRenderStats => forestEnvironment != null ? forestEnvironment.GrassRenderStats : default;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
        public void SetDebugVegetation(bool hideGrass, bool hideTrees) => forestEnvironment?.SetDebugVegetation(hideGrass, hideTrees);
#endif
        /// <summary>True only after the activated hold models have finished their one-time sizing and contact fitting.</summary>
        public bool AreHoldVisualsReady => climbRun != null && climbRun.VisualsFitted;
        /// <summary>Head/yaw frame captured for head-relative UI such as the minimap.</summary>
        public Pose PlacementPose { get; private set; }
        /// <summary>World pose used by the climb, whose base is fixed to the captured floor.</summary>
        public Pose CoursePose { get; private set; }
        public float GroundWorldY { get; private set; }

        // ClimbingHold creates its selected model beneath Visual in Start. This gate
        // uses forceRenderingOff instead of renderer.enabled, so it never revives a
        // placeholder renderer that the hold model-swap intentionally disabled.
        sealed class HoldRevealGate : MonoBehaviour
        {
            bool visible;
            int hiddenLayer;
            int visibleLayer;
            public void ConfigureLayers(int hidden, int shown)
            {
                hiddenLayer = hidden;
                visibleLayer = shown;
                Apply();
            }
            public void SetVisible(bool value) { visible = value; Apply(); }
            void Awake() => Apply();
            void OnTransformChildrenChanged() => Apply();
            void LateUpdate() => Apply();
            void Apply()
            {
                int layer = visible ? visibleLayer : hiddenLayer;
                foreach (var child in GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = layer;
                foreach (var renderer in GetComponentsInChildren<Renderer>(true))
                    if (!(renderer is ParticleSystemRenderer)) renderer.forceRenderingOff = !visible;
            }
        }

        // Kept for editor fixtures and call sites that intentionally do not have AR floor data.
        public void Prepare(Pose placement, int measuredHand = -1) => Prepare(new CourseHeadSample {
            valid = true, hasHorizontalForward = true, pose = placement
        }, measuredHand);

        public void Prepare(CourseHeadSample placement, int measuredHand = -1, PersonalizedCourse preparedPlan = null, FloatingReachInput floatingReach = null)
        {
            // A placement-only preload has no course to retire. Keep its disk work.
            if (content != null) Clear();
            camera = Camera.main;
            if (camera != null) {
                previousFlags = camera.clearFlags; previousBackground = camera.backgroundColor;
                previousCameraCullingMask = camera.cullingMask;
                hasPreviousCameraCullingMask = true;
                camera.cullingMask &= ~(1 << IntroHiddenHoldLayer);
                camera.clearFlags = CameraClearFlags.SolidColor;
                // The opening is deliberately mixed. Preserve the real room instead of
                // replacing it with an abrupt opaque-black compositor frame.
#if UNITY_VISIONOS && !UNITY_EDITOR
                camera.backgroundColor = Color.clear;
#else
                camera.backgroundColor = Color.black;
#endif
                // This is also created in the editor so the transition can be reviewed
                // outside a device build. It starts completely transparent.
                CreateEntryVeil();
            }
            content = new GameObject("Development placeholder course");
            content.transform.SetParent(transform, false);
            if (holdPrefab == null) throw new InvalidOperationException("Hold_Base prefab missing");
            IClimbLayout layout;
            if (Demo != DemoTerrain.None)
                layout = floatingReach != null ? floatingReach.PreparedCourse(LongDemoReach) : new FloatingDemoCourse(LongDemoReach);
            else if (preparedPlan != null)
                layout = preparedPlan;
            else if (string.IsNullOrWhiteSpace(PersonalizedWorkspaceJSON))
                layout = new SeededClimbLayout(courseSeed, courseSettings);
            else
            {
                var generated = new PersonalizedCourse(SuperVision.ReachData.ReachWorkspaceReader.Read(PersonalizedWorkspaceJSON), courseSeed, generatedSettings);
                PersonalizedExperiment.ValidateMapping(PersonalizedWorkspaceJSON, generated);
                layout = generated;
            }
            // Align the generated cliff's lowest edge to the captured real floor. This keeps
            // the starting holds coherent with the user while removing the floating gap.
            float cliffBaseLocalY = layout.Bounds.min.y - cliffStyle.bottomMargin;
            GroundWorldY = placement.hasFloor
                ? placement.floorY
                : placement.pose.position.y - Mathf.Clamp(groundStyle.eyeClearance, .8f, 1.4f);
            var coursePosition = placement.pose.position;
            coursePosition.y = Demo == DemoTerrain.None ? GroundWorldY - cliffBaseLocalY : placement.pose.position.y;
            PlacementPose = placement.pose;
            CoursePose = new Pose(coursePosition, placement.pose.rotation);
            content.transform.SetPositionAndRotation(CoursePose.position, CoursePose.rotation);
            var footplatePrefab=Resources.Load<GameObject>("PlayerMiniDeck");
            if(footplatePrefab!=null){
                userFootplate=Instantiate(footplatePrefab).AddComponent<UserFootplate>();
                userFootplate.Initialize(content.transform,placement.pose.position,GroundWorldY,placement.pose.rotation,
                    userFootplateWidth,userFootplateSurfaceOffset,userFootplateBackOffset);
            }else Debug.LogWarning("PlayerMiniDeck prefab missing; run Tools/SuperVision/Bake user MiniDeck.");
            var scenery = new GameObject("Climb moving scenery").transform;
            scenery.SetParent(content.transform, false);
            var wall = new GameObject("Procedural cliff");
            wall.transform.SetParent(scenery, false);
            Backdrop = wall.AddComponent<ClimbBackdropView>();
            climbRun = content.AddComponent<ExperimentalClimbRun>();
            climbRun.estimatedShoulderDrop=estimatedShoulderDrop;
            climbRun.pickupPrefabs = new[] { timePickupPrefab, scorePickupPrefab };
            climbRun.Initialize(holdPrefab, scenery, layout, cliffStyle.mountOverlap);
            if(userFootplate!=null)userFootplate.Bind(climbRun);
            if(measuredHand>=0)climbRun.AffectedHand=measuredHand;
            if(layout is PersonalizedCourse personalized)content.AddComponent<ChallengePresentation>().Initialize(climbRun,personalized,material);
            // The additive forest has no camera, AR session or XR Origin.
            if (string.IsNullOrWhiteSpace(environmentSceneName))
                throw new InvalidOperationException("Forest environment scene name is missing.");
            Backdrop.Demo = Demo;
            Backdrop.Configure(climbRun, cliffStyle, showDevelopmentWall, groundStyle);
            climbRun.EnableSummit(Backdrop);
            // Do not merely hide active holds: a model swap can submit a renderer during its
            // first lifecycle frame. Their roots stay inactive until the dedicated hold phase.
            // The reveal phase activates them already camera-hidden, lets them fit, then shows
            // them from bottom to top.
            foreach(var hold in climbRun.Holds) {
                spawnedHolds.Add(hold.gameObject);
                SetLayerRecursively(hold.gameObject, IntroHiddenHoldLayer);
                // The model variant is instantiated directly below Visual. Listening at
                // that node makes the gate apply in the same hierarchy-change frame.
                var visual = hold.transform.Find("Visual") ?? hold.transform;
                var gate = visual.gameObject.AddComponent<HoldRevealGate>();
                gate.ConfigureLayers(IntroHiddenHoldLayer, 0);
                holdRevealGates.Add(gate);
                hold.gameObject.SetActive(false);
            }
            if (leftGlovePrefab != null && rightGlovePrefab != null)
            {
                Gloves = content.AddComponent<VirtualGlovePresenter>();
                Gloves.Initialize(leftGlovePrefab, rightGlovePrefab, gloveMaterial != null ? gloveMaterial : material);
                // #44: paretic glove amplified toward the measured reach boundary (device only).
                if (Demo == DemoTerrain.None || floatingReach != null)
                {
                    Amplification = content.AddComponent<SuperVision.ReachAmplification.ReachAmplificationLink>();
                    Transform amplificationFrame = content.transform;
                    if (measuredHand >= 0 || Demo != DemoTerrain.None)
                    {
                        // The measured palm boundary is head-relative; the course root is floor-aligned.
                        amplificationFrame = new GameObject("Measured reach frame").transform;
                        amplificationFrame.SetParent(content.transform, false);
                        amplificationFrame.SetPositionAndRotation(PlacementPose.position, PlacementPose.rotation);
                    }
                    Amplification.Initialize(amplificationFrame, climbRun, material, PersonalizedWorkspaceJSON, measuredHand);
                    Gloves.SetMapping(Amplification);
                }
            }
            SetReveal(0);
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
            PlacementDiagnostics.Mark("course-before-placement");
#endif
            PreloadEnvironment(entryTiming);
            if (environmentLoad != null) {
                environmentLoad.Activate();
                StartCoroutine(BindAuthoredEnvironment(environmentLoad));
            }
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
            PlacementDiagnostics.Mark("course-after-placement");
#endif
        }
        GameObject Add(PrimitiveType type, Transform parent, Color color)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.transform.SetParent(parent, false);
            var renderer = obj.GetComponent<Renderer>();
            if (material != null) renderer.material = material;
            colors.Add((renderer.material, color));
            renderer.material.color = Color.black;
            return obj;
        }
        // Legacy single-progress entry point retained for editor fixtures and external tools.
        public void SetReveal(float value)
        {
            SetFloorReveal(value);
            SetCliffReveal(value);
            SetHoldReveal(value);
            SetEnvironmentReveal(value);
        }

        public void SetFloorReveal(float value)
        {
            floorReveal = Mathf.Clamp01(value);
            RefreshFootplateVisibility();
            forestEnvironment?.SetFloorReveal(floorReveal);
        }

        public void SetCliffReveal(float value)
        {
            cliffReveal = Mathf.Clamp01(value);
            RevealProgress = cliffReveal;
            Backdrop?.SetReveal(cliffReveal);
            foreach (var item in colors) if (item.material != null) item.material.color = Color.Lerp(Color.black, item.color, cliffReveal);
        }

        public void SetHoldReveal(float value)
        {
            holdReveal = Mathf.Clamp01(value);
            if (climbRun == null) return;
            // This is deliberately deferred until the cliff is complete. Activating the
            // GameObjects earlier was the remaining source of the first-frame hold flash.
            if (holdReveal > .0001f && !holdVisualsActivated)
                PrimeHoldReveal();
            if (!climbRun.VisualsFitted)
            {
                for (int index = 0; index < spawnedHolds.Count; index++)
                {
                    if (spawnedHolds[index] != null) SetLayerRecursively(spawnedHolds[index], IntroHiddenHoldLayer);
                    if (index < holdRevealGates.Count && holdRevealGates[index] != null)
                        holdRevealGates[index].SetVisible(false);
                }
                return;
            }
            float bottom = climbRun.Layout.Bounds.min.y;
            float top = Mathf.Max(bottom + .01f, climbRun.Layout.Bounds.max.y);
            for (int index = 0; index < spawnedHolds.Count; index++)
            {
                var hold = spawnedHolds[index];
                if (hold == null) continue;
                if (!holdBaseScales.TryGetValue(hold, out var baseScale))
                {
                    baseScale = hold.transform.localScale;
                    holdBaseScales.Add(hold, baseScale);
                }
                float height = climbRun.Layout == null ? 0 : climbRun.Layout[index].position.y;
                float order = Mathf.InverseLerp(bottom, top, height);
                // Each hold uses a short overlapping window, producing a continuous
                // bottom-to-top wave instead of individual on/off pops.
                float local = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(order * .64f, order * .64f + .36f, holdReveal));
                if (Demo != DemoTerrain.None)
                {
                    var feedback = hold.GetComponent<HoldFeedbackController>();
                    feedback.SetPresentationAlpha(local);
                    feedback.SetPresentationGrowth(Mathf.Lerp(.28f, 1, local));
                }
                hold.transform.localScale = Demo == DemoTerrain.None ? baseScale * Mathf.Lerp(.28f, 1, local) : baseScale;
                // This is the first place a hold is ever returned to the camera-visible
                // layer. It makes the final hold sweep immune to transient model renders.
                SetLayerRecursively(hold, local > .001f ? 0 : IntroHiddenHoldLayer);
                if (index < holdRevealGates.Count && holdRevealGates[index] != null)
                    holdRevealGates[index].SetVisible(local > .001f);
            }
        }

        /// <summary>
        /// Activates hold roots strictly for model fitting while keeping every renderer outside
        /// the camera. The controller waits for <see cref="AreHoldVisualsReady"/> before
        /// starting the visible bottom-to-top animation, so slower model variants cannot miss
        /// their whole reveal window.
        /// </summary>
        public void PrimeHoldReveal()
        {
            if (climbRun == null || holdVisualsActivated) return;
            holdVisualsActivated = true;
            for (int index = 0; index < spawnedHolds.Count; index++)
            {
                var holdRoot = spawnedHolds[index];
                if (holdRoot == null) continue;
                SetLayerRecursively(holdRoot, IntroHiddenHoldLayer);
                if (index < holdRevealGates.Count && holdRevealGates[index] != null)
                    holdRevealGates[index].SetVisible(false);
                holdRoot.SetActive(true);
            }
        }

        static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null) return;
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = layer;
        }

        public void SetEnvironmentReveal(float value)
        {
            environmentReveal = Mathf.Clamp01(value);
#if UNITY_VISIONOS && !UNITY_EDITOR
            if (camera != null) {
                // Switch the authored Skybox/Panoramic only while the transition veil is
                // fully covering it. The veil itself owns all visible fade/wipe opacity.
                nativeSkyboxShown = environmentReveal >= NativeSkyboxCutover;
                camera.clearFlags = nativeSkyboxShown ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                camera.backgroundColor = nativeSkyboxShown ? Color.black : Color.clear;
            }
#else
            if (camera != null && forestEnvironment != null)
                camera.clearFlags = environmentReveal > .001f ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
#endif
            forestEnvironment?.SetEnvironmentReveal(environmentReveal);
        }

        /// <summary>Stages the first forest render behind the opaque entry veil.</summary>
        public System.Collections.IEnumerator PrewarmEnvironmentPresentation()
        {
            if (forestEnvironment != null)
                // This wrapper owns visionOS' native Skybox camera cutover. Passing
                // it into the forest staging path keeps the prepared background
                // visible once the opaque veil starts opening.
                yield return forestEnvironment.PrewarmFinalPresentation(SetEnvironmentReveal);
        }

        /// <summary>
        /// Expands an off-white cover from the centre of each eye. The world remains
        /// hidden while this grows, so its render state can be committed atomically.
        /// </summary>
        public void CoverWithEntryVeil(float value)
        {
            // First let a small centre become white, then let that white expand. Raising
            // opacity for the entire cover duration made the radial motion imperceptible
            // and left the last frames feeling like a full-screen flash.
            float centreOpacity = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .38f, value));
            SetEntryVeilWipe(value, 1, centreOpacity);
        }

        /// <summary>Reveals the already-complete climbing world from the centre outward.</summary>
        public void RevealThroughEntryVeil(float value) => SetEntryVeilWipe(value, -1, 1);

        public void HideEntryVeil()
        {
            if (entryVeilMaterial == null) return;
            entryVeilMaterial.SetFloat("_Opacity", 0);
            if (entryVeil != null) entryVeil.SetActive(false);
        }

        void SetEntryVeilWipe(float value, float direction, float opacity)
        {
            if (entryVeilMaterial == null) return;
            if (entryVeil != null && !entryVeil.activeSelf) entryVeil.SetActive(true);
            entryVeilMaterial.SetFloat("_Opacity", Mathf.Clamp01(opacity));
            entryVeilMaterial.SetFloat("_WipeProgress", Mathf.Clamp01(value));
            entryVeilMaterial.SetFloat("_WipeDirection", direction);
        }
        public void SetPaused(bool paused) { if (climbRun != null) climbRun.SetPaused(paused); }
        /// <summary>
        /// Restores the original camera and retires the course. During the return-to-room
        /// transition, keep the camera-attached veil alive long enough to uncover the
        /// restored room from its centre.
        /// </summary>
        public void Clear(bool preserveEntryVeil = false)
        {
            environmentLoad?.Cancel();
            environmentLoad = null;
            if (content == null) return;
            if (camera != null) {
                camera.clearFlags = previousFlags;
                camera.backgroundColor = previousBackground;
                if (hasPreviousCameraCullingMask) camera.cullingMask = previousCameraCullingMask;
                camera = null;
            }
            hasPreviousCameraCullingMask = false;
            if (!preserveEntryVeil) DisposeEntryVeil();
            nativeSkyboxShown = false;
            forestEnvironment?.Restore();
            foreach (var item in colors) if (item.material != null) Destroy(item.material);
            colors.Clear(); spawnedHolds.Clear(); holdBaseScales.Clear(); holdRevealGates.Clear(); holdVisualsActivated = false; if (climbRun != null) { climbRun.SetPaused(true); climbRun.enabled = false; climbRun = null; } RevealProgress = 0;
            floorReveal = cliffReveal = holdReveal = environmentReveal = 0;
            if (Gloves != null) { Gloves.enabled = false; Gloves = null; }
            Amplification = null; // destroyed with content; OnDestroy resets the Swift amplifier
            if(userFootplate!=null)userFootplate.SetVisible(false);
            userFootplate=null;
            Destroy(content); content = null; Backdrop = null; forestEnvironment=null;EnvironmentRoot=null;
        }

        public void DisposeEntryVeil()
        {
            if (entryVeil != null) Destroy(entryVeil);
            if (entryVeilMaterial != null) Destroy(entryVeilMaterial);
            entryVeil = null; entryVeilMaterial = null;
        }

        public void PreloadEnvironment(CourseEntryTiming timing = null)
        {
            if (timing != null) entryTiming = timing;
            if (environmentLoad == null && !string.IsNullOrWhiteSpace(environmentSceneName))
                environmentLoad = ForestEnvironmentLoad.Begin(environmentSceneName, entryTiming);
        }

        System.Collections.IEnumerator BindAuthoredEnvironment(ForestEnvironmentLoad request)
        {
            while (request != null && request == environmentLoad && !request.IsReady) yield return null;
            if (request == null || request != environmentLoad || content == null) yield break;
            foreach (var root in request.Scene.GetRootGameObjects())
            {
                forestEnvironment = root.GetComponentInChildren<ForestClimbEnvironment>(true);
                if (forestEnvironment != null) break;
            }
            if (forestEnvironment == null)
            {
                Debug.LogError($"Forest scene '{environmentSceneName}' needs a ForestClimbEnvironment on ClimbEnvironmentAnchor.");
                yield break;
            }
#if UNITY_VISIONOS && !UNITY_EDITOR
            int vegetationFlags = RC_DevelopmentForestFlags();
            forestEnvironment.SetDebugVegetation((vegetationFlags & 1) != 0, (vegetationFlags & 2) != 0);
#endif

            // Locomotion lowers the world instead of moving the tracked camera. The
            // forest must share that frame in every course, or it rides up with the player.
            forestEnvironment.FollowCourse(Backdrop.transform.parent);
            EnvironmentRoot = forestEnvironment.transform;
            forestEnvironment.AnchorToCliff(Backdrop);
            forestEnvironment.SetFloorReveal(floorReveal);
            forestEnvironment.SetEnvironmentReveal(environmentReveal);
            if(Demo==DemoTerrain.Islands) forestEnvironment.BindSkyCourse(climbRun);
            entryTiming?.Mark("forest-bound-to-course");
#if !(UNITY_VISIONOS && !UNITY_EDITOR)
            if (camera != null && environmentReveal > .001f) camera.clearFlags = CameraClearFlags.Skybox;
#endif
        }

        void CreateEntryVeil()
        {
            if (camera == null || entryVeil != null) return;
            var shader = Resources.Load<Shader>("GameplayTransitionVeil");
            if (shader == null) return;
            entryVeil = GameObject.CreatePrimitive(PrimitiveType.Quad);
            entryVeil.name = "Forest entry veil";
            Destroy(entryVeil.GetComponent<Collider>());
            entryVeil.transform.SetParent(camera.transform, false);
            float distance = Mathf.Max(.3f, camera.nearClipPlane + .1f);
            entryVeil.transform.localPosition = new Vector3(0, 0, distance);
            // Match the camera's viewport exactly. UV 0.5 is therefore the centre of
            // each rendered eye, including in single-pass stereo.
            float height = camera.orthographic
                ? camera.orthographicSize * 2f
                : 2f * distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
            entryVeil.transform.localScale = new Vector3(height * camera.aspect, height, 1);
            entryVeilMaterial = new Material(shader);
            // A soft off-white reads as a spatial transition without the glare of pure
            // white. It also leaves the authored forest colours untouched underneath.
            entryVeilMaterial.SetColor("_Color", new Color(.95f, .96f, .94f, 1));
            entryVeilMaterial.SetFloat("_Opacity", 0);
            entryVeilMaterial.SetFloat("_WipeProgress", 0);
            entryVeilMaterial.SetFloat("_WipeDirection", 1);
            entryVeil.GetComponent<Renderer>().sharedMaterial = entryVeilMaterial;
        }

        void OnDestroy() { Clear(); }
    }
}
#endif
