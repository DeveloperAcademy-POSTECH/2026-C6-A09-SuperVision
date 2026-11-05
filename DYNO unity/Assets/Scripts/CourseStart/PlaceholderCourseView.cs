#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using UnityEngine.SceneManagement;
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
        public Material material;
        public Material gloveMaterial;
        public GameObject holdPrefab;
        public GameObject leftGlovePrefab, rightGlovePrefab;
        public VirtualGlovePresenter Gloves { get; private set; }
        public SuperVision.ReachAmplification.ReachAmplificationLink Amplification { get; private set; }
        public string PersonalizedWorkspaceJSON;
        public float PersonalizedEndHeight;
        public GeneratedCourseSettings generatedSettings = new GeneratedCourseSettings();
        public int courseSeed = 20261031;
        public ClimbLayoutSettings courseSettings = new ClimbLayoutSettings();
        public bool showDevelopmentWall = true;
        public CliffStyle cliffStyle = new CliffStyle();
        public ClimbGroundStyle groundStyle = new ClimbGroundStyle();
        public ClimbBackdropView Backdrop { get; private set; }
        [Tooltip("Designer-authored forest scene loaded additively for each climbing course.")]
        public string environmentSceneName = ForestEnvironmentScene.Name;
        public Transform EnvironmentRoot { get; private set; }
        ForestClimbEnvironment forestEnvironment;
        Scene forestEnvironmentScene;
        int environmentLoadVersion;
        ExperimentalClimbRun climbRun;
        readonly List<GameObject> spawnedHolds = new List<GameObject>();
        public ExperimentalClimbRun ClimbRun => climbRun;
        GameObject content;
        readonly List<(Material material, Color color)> colors = new List<(Material, Color)>();
        Camera camera;
        CameraClearFlags previousFlags;
        Color previousBackground;
        public float RevealProgress { get; private set; }
        public bool IsPrepared => content != null;
        public Pose PlacementPose { get; private set; }
        public void Prepare(Pose placement)
        {
            Clear();
            camera = Camera.main;
            if (camera != null) {
                previousFlags = camera.clearFlags; previousBackground = camera.backgroundColor;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            }
            content = new GameObject("Development placeholder course");
            content.transform.SetParent(transform, false);
            if (holdPrefab == null) throw new InvalidOperationException("Hold_Base prefab missing");
            IClimbLayout layout = PersonalizedWorkspaceJSON==null ? (IClimbLayout)new SeededClimbLayout(courseSeed, courseSettings) :
                new PersonalizedCourse(SuperVision.ReachData.ReachWorkspaceReader.Read(PersonalizedWorkspaceJSON),courseSeed,generatedSettings);
            if(layout is PersonalizedCourse mapped)PersonalizedExperiment.ValidateMapping(PersonalizedWorkspaceJSON,mapped);
            var scenery = new GameObject("Climb moving scenery").transform;
            scenery.SetParent(content.transform, false);
            var wall = new GameObject("Procedural cliff");
            wall.transform.SetParent(scenery, false);
            Backdrop = wall.AddComponent<ClimbBackdropView>();
            climbRun = content.AddComponent<ExperimentalClimbRun>();
            climbRun.Initialize(holdPrefab, scenery, layout, cliffStyle.mountOverlap);
            if(layout is PersonalizedCourse personalized)content.AddComponent<ChallengePresentation>().Initialize(climbRun,personalized,material);
            // The additive forest has no camera, AR session or XR Origin.
            if (string.IsNullOrWhiteSpace(environmentSceneName))
                throw new InvalidOperationException("Forest environment scene name is missing.");
            Backdrop.Configure(climbRun, cliffStyle, showDevelopmentWall, groundStyle);
            climbRun.EnableSummit(Backdrop);
            foreach(var hold in climbRun.Holds) { spawnedHolds.Add(hold.gameObject); hold.gameObject.SetActive(false); }
            if (leftGlovePrefab != null && rightGlovePrefab != null)
            {
                Gloves = content.AddComponent<VirtualGlovePresenter>();
                Gloves.Initialize(leftGlovePrefab, rightGlovePrefab, gloveMaterial != null ? gloveMaterial : material);
                // #44: paretic glove amplified toward the measured reach boundary (device only).
                Amplification = content.AddComponent<SuperVision.ReachAmplification.ReachAmplificationLink>();
                Amplification.Initialize(content.transform, climbRun, material, PersonalizedWorkspaceJSON);
                Gloves.SetMapping(Amplification);
            }
            SetReveal(0);
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
            PlacementDiagnostics.Mark("course-before-placement");
#endif
            PlacementPose = placement;
            content.transform.SetPositionAndRotation(placement.position, placement.rotation);
            if (!string.IsNullOrWhiteSpace(environmentSceneName))
                StartCoroutine(LoadAuthoredEnvironment(++environmentLoadVersion));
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
        // Fade the game from black after the system has opened the full space.
        public void SetReveal(float value)
        {
            RevealProgress = Mathf.Clamp01(value);
            // The forest profile is a skybox, so keep the pre-game black screen until the course begins.
            if (camera != null && forestEnvironment != null)
                camera.clearFlags = RevealProgress > .001f ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            forestEnvironment?.SetReveal(RevealProgress);
            Backdrop?.SetReveal(RevealProgress);
            foreach (var item in colors) if (item.material != null) item.material.color = Color.Lerp(Color.black, item.color, RevealProgress);
            foreach (var hold in spawnedHolds) if (hold != null && hold.activeSelf != (RevealProgress >= 1f)) hold.SetActive(RevealProgress >= 1f);
        }
        public void SetPaused(bool paused) { if (climbRun != null) climbRun.SetPaused(paused); }
        public void Clear()
        {
            if (content == null) return;
            environmentLoadVersion++;
            if (camera != null) { camera.clearFlags = previousFlags; camera.backgroundColor = previousBackground; camera = null; }
            forestEnvironment?.Restore();
            if (forestEnvironmentScene.IsValid() && forestEnvironmentScene.isLoaded)
                SceneManager.UnloadSceneAsync(forestEnvironmentScene);
            foreach (var item in colors) if (item.material != null) Destroy(item.material);
            colors.Clear(); spawnedHolds.Clear(); if (climbRun != null) { climbRun.SetPaused(true); climbRun.enabled = false; climbRun = null; } RevealProgress = 0;
            if (Gloves != null) { Gloves.enabled = false; Gloves = null; }
            Amplification = null; // destroyed with content; OnDestroy resets the Swift amplifier
            Destroy(content); content = null; Backdrop = null; forestEnvironment=null;EnvironmentRoot=null;
        }

        System.Collections.IEnumerator LoadAuthoredEnvironment(int requestVersion)
        {
            var loadedScene = SceneManager.GetSceneByName(environmentSceneName);
            if (!loadedScene.IsValid() || !loadedScene.isLoaded)
            {
                var operation = SceneManager.LoadSceneAsync(environmentSceneName, LoadSceneMode.Additive);
                if (operation == null)
                {
                    Debug.LogError($"Forest environment scene '{environmentSceneName}' is not in the build settings.");
                    yield break;
                }
                yield return operation;
                loadedScene = SceneManager.GetSceneByName(environmentSceneName);
            }

            if (requestVersion != environmentLoadVersion || content == null)
            {
                if (loadedScene.IsValid() && loadedScene.isLoaded) SceneManager.UnloadSceneAsync(loadedScene);
                yield break;
            }

            forestEnvironmentScene = loadedScene;
            foreach (var root in loadedScene.GetRootGameObjects())
            {
                forestEnvironment = root.GetComponentInChildren<ForestClimbEnvironment>(true);
                if (forestEnvironment != null) break;
            }
            if (forestEnvironment == null)
            {
                Debug.LogError($"Forest scene '{environmentSceneName}' needs a ForestClimbEnvironment on ClimbEnvironmentAnchor.");
                yield break;
            }

            forestEnvironment.PlaceAt(content.transform.position, content.transform.rotation);
            EnvironmentRoot = forestEnvironment.transform;
            forestEnvironment.AnchorToCliff(Backdrop);
            forestEnvironment.SetReveal(RevealProgress);
            if (camera != null && RevealProgress > .001f) camera.clearFlags = CameraClearFlags.Skybox;
        }
        void OnDestroy() { Clear(); }
    }
}
#endif
