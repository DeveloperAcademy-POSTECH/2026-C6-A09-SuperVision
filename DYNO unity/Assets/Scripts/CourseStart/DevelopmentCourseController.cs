#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections;
using SuperVision.ReachData;
using SuperVision.ExperimentalClimb;
using UnityEngine;
using Unity.XR.CoreUtils;
namespace SuperVision.CourseStart
{
    // Coordinates preparation and countdown; visuals and measurement are separate dependencies.
    [DefaultExecutionOrder(100)]
    public sealed class DevelopmentCourseController : MonoBehaviour
    {
        public enum Phase { Title, Preparing, Countdown, Playing, Error, Dissolving, Paused, Ending, Results, Starting, Calibrating }
        public Phase CurrentPhase { get; private set; }
        public int Countdown { get; private set; }
        public float RemainingSeconds { get; private set; } = 180;
        public int EndReason { get; private set; } // 1=quit, 2=timeout, 3=completed
        public bool SimulatedEnd { get; private set; }
        float endingSeconds;
        ClimbingAudioDirector courseAudio;
        float effectsVolume = 1;
        bool countdownCuePlayed, timeWarningPlayed;
        public TextAsset syntheticInput;
        public PlaceholderCourseView courseView;
        [Tooltip("Disable to restore the pre-intro floating demo start without changing its course.")]
        public bool dioramaEntryEnabled = true;
        public DioramaEntrySequence EntrySequence { get; private set; }
        void ClearEntrySequence() {
            if(EntrySequence!=null){EntrySequence.Dispose();Destroy(EntrySequence.gameObject);EntrySequence=null;}
        }
        int measuredHand = -1; // 0 left, 1 right; -1 uses the direct-game fixture.
#if UNITY_EDITOR
        // Explicit legacy fixture for the old 32-hold regression suite only.
        public bool LegacyCourseForChecks;
#endif
        bool UseGeneratedCourse {
            get {
#if UNITY_EDITOR
                if (LegacyCourseForChecks) return false;
#endif
                return measuredHand < 0 && courseView.Demo == DemoTerrain.None;
            }
        }
        // Capture the input source; every direct game still uses the generated course.
        Coroutine preparation;
        bool referenceConfigured;
        string workspaceSnapshot;
        CourseHeadSample placement;
        public bool SystemSuspended { get; private set; }
        public bool SystemResumeReady => resumeReady && ResumeEvidenceReady();
        public int RetainedSessionID => CanRetainSession ? courseView.ClimbRun.GetInstanceID() : 0;
        public int InterruptionGeneration => interruptionGeneration;
        bool CanRetainSession => courseView != null && courseView.ClimbRun != null &&
            (CurrentPhase == Phase.Playing || CurrentPhase == Phase.Paused || CurrentPhase == Phase.Ending || CurrentPhase == Phase.Results);
        int interruptionGeneration;
        bool resumeReady, hasResumeAnchor, cameraHidden;
        Pose resumeAnchor;
        CourseHeadSample resumeEvidence;
        Coroutine resumePreparation;
        int retainedMask;
        CameraClearFlags retainedFlags;
        Color retainedBackground;

        // Freeze before the climb motor's Update can consume a frame from a reopened space.
        [DefaultExecutionOrder(-10000)]
        sealed class SystemInterruptionObserver : MonoBehaviour {
            public DevelopmentCourseController owner;
            void Update() {
#if UNITY_VISIONOS && !UNITY_EDITOR
                owner.ObserveSystemInterruption(UnityEngine.XR.VisionOS.VisionOS.IsImmersiveSpaceReady(), RC_DevelopmentInterruptionGeneration());
#endif
            }
        }

#if UNITY_EDITOR
        public Func<CourseHeadSample> PlacementSampleOverride;
#endif
        CourseHeadSample ReadPlacementSample() {
#if UNITY_EDITOR
            if(PlacementSampleOverride!=null)return PlacementSampleOverride();
#endif
            return CourseHeadSample.Read();
        }
        bool PlacementStillValid()=>placement.StillUsable(ReadPlacementSample());
        void ClearPreparationAttempt() {
            ClearEntrySequence();
            courseAudio?.StopClimb();
            if(controls!=null){controls.Dispose();Destroy(controls);controls=null;}
            courseView?.Clear();Countdown=0;CurrentPhase=Phase.Preparing;
        }
        void PreparationFailed(string reason) {
            ClearPreparationAttempt();CurrentPhase=Phase.Error;preparation=null;
            PersonalizedExperiment.Status(reason);
            Debug.LogWarning("[DevelopmentCourse] "+reason);
        }
        SpatialGameControls controls;
        Action titleReturnAcknowledgment;
        int titleReturnFrame;
        UnityEngine.Object[] titleReturnObjects;
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_DevelopmentPopCommand();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentPublish(int phase, int countdown);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentPublishSessionV2(float remaining, int reason, int completed, int total, int simulated, int ropePhase, int seconds, int checkpointFlag);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern float RC_DevelopmentVolume(int channel);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentAcknowledgeTitleReturn();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_DevelopmentInterruptionGeneration();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentPublishRetention(int session, int generation, int ready, int suspended);
        void Start() { RC_DevelopmentPublish(0, 0); }
        void ReadNativeCommands()
        {
            ObserveSystemInterruption(UnityEngine.XR.VisionOS.VisionOS.IsImmersiveSpaceReady(), RC_DevelopmentInterruptionGeneration());
            int command = RC_DevelopmentPopCommand();
            if (command == 2) RequestReturnToTitle(RC_DevelopmentAcknowledgeTitleReturn);
            else HandleCommand(command);
            effectsVolume = RC_DevelopmentVolume(1);
            courseAudio?.SetVolumes(RC_DevelopmentVolume(0), effectsVolume);
        }
#endif
        void Awake()
        {
            gameObject.AddComponent<SystemInterruptionObserver>().owner = this;
            gameObject.AddComponent<SuperVision.MountainMinimap.MountainMapPublisher>();
            courseAudio = gameObject.AddComponent<ClimbingAudioDirector>();
        }
        void Update()
        {
            // Deferred Destroy has finished. Complete the consumed request before reading another.
            if (titleReturnAcknowledgment != null && Time.frameCount > titleReturnFrame &&
                Array.TrueForAll(titleReturnObjects, item => item == null)) {
                var acknowledgment = titleReturnAcknowledgment;
                titleReturnAcknowledgment = null;
                titleReturnObjects = null;
                acknowledgment();
            }
#if UNITY_VISIONOS && !UNITY_EDITOR
            if (titleReturnAcknowledgment == null) ReadNativeCommands();
#endif
            if (courseView != null) foreach (var source in courseView.GetComponentsInChildren<AudioSource>())
                if (source.gameObject != gameObject) source.volume = effectsVolume;
        }
        // Run after the climb motor so a final pull and timeout in one frame have a stable order.
        void LateUpdate()
        {
            if (!SystemSuspended && CanRetainSession) CaptureResumeAnchor();
            AdvanceSession(Time.unscaledDeltaTime);
            RefreshHandPresentation();
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_DevelopmentPublishRetention(RetainedSessionID, interruptionGeneration, SystemResumeReady ? 1 : 0, SystemSuspended ? 1 : 0);
            RC_DevelopmentPublishSessionV2(RemainingSeconds, EndReason, courseView?.ClimbRun?.CourseUsed ?? 0,
                courseView?.ClimbRun?.CourseCount ?? 0, SimulatedEnd ? 1 : 0,
                courseView?.ClimbRun?.CurrentTraverse is DemoRopeTraverse rope ? (rope.Resting ? 1 : (int)rope.Phase + 1) : 0, courseView?.Demo == DemoTerrain.None ? 180 : 300, courseView?.ClimbRun?.CurrentTraverse?.ShowCheckpointFlag==true ? 1 : 0);
            RC_DevelopmentPublish((int)CurrentPhase, Countdown);
#endif
        }
        // The same command path is used by SwiftUI and the development flow checks.
        public void HandleCommand(int command)
        {
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
            if(command!=0)PlacementDiagnostics.Mark("command", command);
#endif
            if (command == 1 || command == 9 || command == 10 || command == 12 || command == 13 || command == 15) {
                ReturnToTitle();
                courseView.LongDemoReach = command == 15;
                courseView.Demo = command == 12 || command == 15 ? DemoTerrain.Islands : command == 13 ? DemoTerrain.Cliff : DemoTerrain.None;
                measuredHand = command == 9 || command == 10 ? command - 9 : -1;
                workspaceSnapshot = null;
                referenceConfigured = false;
                if (courseView != null) courseView.PersonalizedWorkspaceJSON = null;
                Begin();
            }
            else if (command == 2) ReturnToTitle();
            else if (command == 3) Resume();
            else if (command == 4) Pause();
            else if (command == 5) EndSession(1);
            else if (command == 6 && (CurrentPhase == Phase.Paused || CurrentPhase == Phase.Results)) { ReturnToTitle(); Begin(); }
            else if (command == 7 && CurrentPhase == Phase.Paused) EndSession(3, true);
            else if (command == 8 && CurrentPhase == Phase.Paused) EndSession(2, true);
            else if (command == 14 && CurrentPhase == Phase.Paused && courseView.ClimbRun?.Rope != null)
            {
                courseView.ClimbRun.Rope.ReturnToCheckpoint();
                Resume();
            }
            else if (command == 11) PrepareSystemResume();
        }
        public void AdvanceSession(float delta)
        {
            if (SystemSuspended) return;
            if (CurrentPhase == Phase.Playing) {
                var rope=courseView?.ClimbRun?.Rope;
                if (rope != null) courseAudio?.SetRopeAscent(rope.Ascent);
                if (courseView?.ClimbRun?.CurrentTraverse?.Resting == true) return;
                if(courseView?.ClimbRun?.Layout is FloatingDemoCourse && rope == null && !courseView.ClimbRun.HasGrabbed) return;
                float previousRemaining = RemainingSeconds;
                RemainingSeconds = Mathf.Max(0, RemainingSeconds - Mathf.Max(0, delta));
                if (!timeWarningPlayed && previousRemaining > 10f && RemainingSeconds <= 10f)
                {
                    timeWarningPlayed = true;
                    courseAudio?.PlayTimeWarning();
                }
                // A completed course wins if both terminal conditions arrive in this frame.
                if (courseView.ClimbRun != null && courseView.ClimbRun.IsCompleted) EndSession(3);
                else if (RemainingSeconds <= 0) EndSession(2);
            } else if (CurrentPhase == Phase.Ending) {
                endingSeconds += Mathf.Max(0, delta);
                if (endingSeconds >= 1.2f) CurrentPhase = Phase.Results;
            }
        }
        public void EndSession(int reason, bool simulated = false)
        {
            if (CurrentPhase != Phase.Playing && CurrentPhase != Phase.Paused) return;
            if (reason < 1 || reason > 3) return;
            EndReason = reason; SimulatedEnd = simulated || (courseView?.ClimbRun?.UsedSimulatedInput ?? false) || (courseView?.ClimbRun?.Layout is PersonalizedCourse plan && plan.Input.isSynthetic); endingSeconds = 0;
            courseAudio?.StopClimb();
            courseAudio?.PlayOutcome(reason == 3);
            courseView.SetPaused(true); controls?.SetDimmed(true); CurrentPhase = Phase.Ending;
        }
        void OnApplicationPause(bool paused) {
            // A focus-only interruption may pause Unity while its space remains
            // alive. Only the early observer/native generation owns space loss.
            if (paused) Pause();
        }
        public void Begin()
        {
            if (CurrentPhase != Phase.Title) return;
            if(Camera.main!=null)Camera.main.GetComponent<CoursePoseReadiness>()?.BeginPlacementVisit();
            RemainingSeconds = courseView.Demo == DemoTerrain.None ? 180 : 300; EndReason = 0; SimulatedEnd = false;
            countdownCuePlayed = false; timeWarningPlayed = false;
            preparation = StartCoroutine(Prepare());
        }
        IEnumerator Prepare()
        {
            CurrentPhase = Phase.Preparing;
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
            PlacementDiagnostics.Mark("prepare-begin");
#endif
            yield return null;
            try
            {
                if (courseView == null) throw new InvalidOperationException("Course view missing");
                if (UseGeneratedCourse)
                {
                    if (workspaceSnapshot == null)
                        workspaceSnapshot = PersonalizedExperiment.ReadDefaultFixture();
                    if (ReachWorkspaceReader.Read(workspaceSnapshot).workflowStatus != "completed")
                        throw new InvalidOperationException("측정이 완료되지 않았습니다. 양손 측정을 재확인해 주세요.");
                }
                else if (measuredHand < 0 && courseView.Demo == DemoTerrain.None)
                {
                    if (syntheticInput == null) throw new InvalidOperationException("Development input missing");
                    // Only the legacy Editor regression uses this seeded layout.
                    // Do not leak data from a previous generated course.
                    courseView.PersonalizedWorkspaceJSON = null;
                }

            }
            catch (Exception error)
            {
                Debug.LogWarning("[DevelopmentCourse] " + error.Message);
                PersonalizedExperiment.Status(error.Message);
                courseView?.Clear(); CurrentPhase = Phase.Error; preparation = null; yield break;
            }
            double deadline=Time.realtimeSinceStartupAsDouble+20;
            while(Time.realtimeSinceStartupAsDouble<deadline)
            {
                var gate=new CoursePlacementGate();
                bool ready=false;
                while(Time.realtimeSinceStartupAsDouble<deadline) {
                    if(gate.Observe(ReadPlacementSample(),out placement)){ready=true;break;}
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
                    var driver=Camera.main!=null?Camera.main.GetComponent<CoursePoseReadiness>():null;
                    string reason=driver!=null?driver.CaptureEvidence().reason:"no-pose-driver";
                    if(reason!=lastPlacementWaitReason){PlacementDiagnostics.Mark("placement-wait:"+reason);lastPlacementWaitReason=reason;}
#endif
                    yield return null;
                }
                if(!ready)break;
                if(UseGeneratedCourse && !referenceConfigured) {
                    courseView.PersonalizedWorkspaceJSON=workspaceSnapshot;
                    courseView.generatedSettings.upper=PersonalizedExperiment.UpperDifficulty;
                    courseView.courseSeed=PersonalizedExperiment.CourseSeed;
                    referenceConfigured=true;
                    deadline=Time.realtimeSinceStartupAsDouble+20;
                }
                bool built=false;
                // Terrain footprints need fitted contacts. Prime models while camera-hidden,
                // then reveal them later with the existing independent hold wave.
                try { courseView.Prepare(placement, measuredHand);courseView.PrimeHoldReveal();courseView.ClimbRun.Completed+=()=>EndSession(3);built=true; }
                catch(Exception error){PreparationFailed(error.Message);}
                if(!built)yield break;
                // Start the reveal clock only after both independent visual systems exist.
                // This prevents a slow additive load from receiving an already-finished
                // reveal value and popping in at a different moment on each launch.
                double visualReadyDeadline = Time.realtimeSinceStartupAsDouble + 8;
                while (Time.realtimeSinceStartupAsDouble < visualReadyDeadline &&
                    (!courseView.IsEnvironmentReady || courseView.Backdrop == null || !courseView.Backdrop.IsBuilt))
                    yield return null;
                if (!courseView.IsEnvironmentReady || courseView.Backdrop == null || !courseView.Backdrop.IsBuilt)
                {
                    PreparationFailed("클라이밍 환경을 준비하지 못했어요. 잠시 후 다시 시작해 주세요.");
                    yield break;
                }
                courseView.ClimbRun.PrepareRopeTraverse();
                CurrentPhase=Phase.Dissolving;
                controls=gameObject.AddComponent<SpatialGameControls>();controls.Initialize(this,courseView.material);controls.SetDimmed(true);
                float elapsed=0;
                if (courseView.Demo == DemoTerrain.Islands && dioramaEntryEnabled)
                {
                    // Preparation already fitted all contacts; only presentation changes here.
                    controls.SetDimmed(false);
                    var maps=GetComponent<SuperVision.MountainMinimap.MountainMapPublisher>();
                    var sceneMap=maps.BeginIntro();
                    double mapDeadline=Time.realtimeSinceStartupAsDouble+3;
                    while(sceneMap==null && Time.realtimeSinceStartupAsDouble<mapDeadline) {
                        yield return null;sceneMap=maps.BeginIntro();
                    }
                    if(sceneMap==null){PreparationFailed("디오라마를 준비하지 못했어요. 다시 시작해 주세요.");yield break;}
                    var introRoot=new GameObject("Diorama entry sequence");
                    introRoot.transform.SetParent(transform,false);
                    EntrySequence=introRoot.AddComponent<DioramaEntrySequence>();
                    bool introReady=false;
                    try{EntrySequence.Initialize(courseView,maps,sceneMap);introReady=true;}
                    catch(Exception error){PreparationFailed(error.Message);}
                    if(!introReady)yield break;
                    courseAudio?.BeginClimb(forestOnly:true);
                    while(!EntrySequence.Complete && PlacementStillValid()) {
                        EntrySequence.Step(courseView.ClimbRun.ReadPresentationHand(0),courseView.ClimbRun.ReadPresentationHand(1),
                            Time.realtimeSinceStartupAsDouble,Time.unscaledDeltaTime);
                        yield return null;
                    }
                    if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                    ClearEntrySequence();
                    courseView.ClimbRun.ResetTrackedHands();
                }
                else if (courseView.Demo != DemoTerrain.None)
                {
                    while (elapsed < .8f && PlacementStillValid())
                    {
                        elapsed += Time.unscaledDeltaTime;
                        courseView.SetReveal(Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/.8f)));
                        yield return null;
                    }
                    if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                    courseView.SetReveal(1);
                }
                else
                {
                    // 1. Ground establishes the user's footing before any vertical object.
                    courseView.SetCliffReveal(0); courseView.SetHoldReveal(0); courseView.SetEnvironmentReveal(0);
                    while(elapsed<2.4f && PlacementStillValid()) {
                        elapsed+=Time.unscaledDeltaTime;
                        courseView.SetFloorReveal(Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/2.4f)));
                        courseView.SetHoldReveal(0);
                        yield return null;
                    }
                    if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}

                    // 2. The forest/sky may begin after the ground, but is independent from
                    // the vertical climbing reveal so it never forces a black handoff.
                    elapsed=0;
                    while(elapsed<4.2f && PlacementStillValid()) {
                        elapsed+=Time.unscaledDeltaTime;
                        courseView.SetEnvironmentReveal(Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/3.8f)));
                        // 3. Sweep the cliff from its floor edge to the summit.
                        courseView.SetCliffReveal(Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/4.2f)));
                        courseView.SetHoldReveal(0);
                        yield return null;
                    }
                    if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                    courseView.SetFloorReveal(1); courseView.SetCliffReveal(1); courseView.SetEnvironmentReveal(1);

                    // 4. Only after the complete cliff is visible, reveal holds in a separate
                    // overlapping wave from the starting holds toward the summit. Hold models
                    // are allowed to fit while camera-hidden first; starting the wave before
                    // that completes caused launch-to-launch timing differences on device.
                    courseView.PrimeHoldReveal();
                    double holdVisualReadyDeadline = Time.realtimeSinceStartupAsDouble + 8;
                    while (Time.realtimeSinceStartupAsDouble < holdVisualReadyDeadline &&
                        !courseView.AreHoldVisualsReady)
                        yield return null;
                    if (!courseView.AreHoldVisualsReady)
                    {
                        PreparationFailed("홀드 모델을 준비하지 못했어요. 잠시 후 다시 시작해 주세요.");
                        yield break;
                    }
                    elapsed=0;
                    while(elapsed<2.4f && PlacementStillValid()) {
                        elapsed+=Time.unscaledDeltaTime;
                        courseView.SetHoldReveal(Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/2.4f)));
                        yield return null;
                    }
                    if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                    courseView.SetHoldReveal(1);
                    elapsed=0;
                    while(courseView.Demo == DemoTerrain.None && elapsed<3.6f && PlacementStillValid()) {
                        if(elapsed<3){
                            if(!countdownCuePlayed) { countdownCuePlayed = true; courseAudio?.PlayStartCountdown(); }
                            CurrentPhase=Phase.Countdown;Countdown=Mathf.CeilToInt(3-elapsed);controls.ShowCountdown(Countdown);
                        }
                        else {Countdown=0;CurrentPhase=Phase.Starting;}
                        elapsed+=Time.unscaledDeltaTime;
                        yield return null;
                    }
                    if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                    if(UseGeneratedCourse&&!courseView.ClimbRun.VisualsFitted){PreparationFailed("홀드 접점 준비를 완료하지 못했습니다. 다시 시작해 주세요.");yield break;}
                }
                Countdown=0;
                courseAudio?.BeginClimb(forestOnly: courseView.Demo != DemoTerrain.None);
                controls.BeginPlaying();courseView.SetPaused(false);CurrentPhase=Phase.Playing;preparation=null;
                yield break;
            }
            PreparationFailed("정면을 바라보고 공간 추적이 준비된 뒤 다시 시작해 주세요.");
        }
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
        string lastPlacementWaitReason;
#endif

        void RefreshHandPresentation()
        {
            courseView?.Gloves?.SetPresentationEnabled(CurrentPhase != Phase.Paused && CurrentPhase != Phase.Results);
        }
        public void Pause()
        {
            if (CurrentPhase != Phase.Playing) return;
            courseAudio?.PauseClimb();
            courseView.SetPaused(true); controls?.SetDimmed(true); CurrentPhase = Phase.Paused;
            RefreshHandPresentation();
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_DevelopmentPublish((int)CurrentPhase, Countdown);
#endif
        }
        public void Resume() {
            if (SystemSuspended) {
                if (!SystemResumeReady) return;
                SystemSuspended = false; resumeReady = false;
                RestoreRetainedRendering();
            }
            if (CurrentPhase == Phase.Paused) { if(UseGeneratedCourse)courseView.Amplification?.SetRequestedEnabled(PersonalizedExperiment.AmplificationEnabled); courseAudio?.ResumeClimb(); courseView.SetPaused(false); controls?.SetDimmed(false); CurrentPhase = Phase.Playing; RefreshHandPresentation(); } }
        public void ObserveSystemInterruption(bool spaceReady, int generation)
        {
            if (!CanRetainSession) {
                if (!spaceReady && CurrentPhase != Phase.Title && CurrentPhase != Phase.Error) ReturnToTitle();
                return;
            }
            if (!spaceReady && !SystemSuspended || generation > 0 && generation != interruptionGeneration)
                SuspendForSystem(generation > 0 ? generation : interruptionGeneration);
        }
        void CaptureResumeAnchor()
        {
            var sample = ReadPlacementSample();
            if (!sample.valid || !sample.hasHorizontalForward || sample.requiresFreshPose && !sample.freshPose) return;
            resumeAnchor = sample.pose; hasResumeAnchor = true;
        }
        void SuspendForSystem(int generation)
        {
            if (!SystemSuspended) CaptureResumeAnchor();
            if (!SystemSuspended || interruptionGeneration != generation) {
                if (resumePreparation != null) StopCoroutine(resumePreparation);
                resumePreparation = null; resumeReady = false;
            }
            interruptionGeneration = generation;
            Pause();
            if (CurrentPhase == Phase.Ending) CurrentPhase = Phase.Results;
            SystemSuspended = true;
            var camera = Camera.main;
            if (!cameraHidden && camera != null) {
                retainedMask = camera.cullingMask; retainedFlags = camera.clearFlags; retainedBackground = camera.backgroundColor;
                cameraHidden = true;
            }
            if (camera != null) {
                camera.cullingMask = 0; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
            }
        }
        void RestoreRetainedRendering()
        {
            if (cameraHidden && Camera.main != null) {
                Camera.main.cullingMask = retainedMask; Camera.main.clearFlags = retainedFlags; Camera.main.backgroundColor = retainedBackground;
            }
            cameraHidden = false;
        }
        bool ResumeEvidenceReady()
        {
            if (!resumeReady || !SystemSuspended) return false;
            var current = ReadPlacementSample();
            return resumeEvidence.StillUsable(current) && (!current.requiresFreshPose || current.freshPose);
        }
        public void PrepareSystemResume()
        {
            if (!SystemSuspended || !CanRetainSession || !hasResumeAnchor) return;
            if (resumePreparation != null) StopCoroutine(resumePreparation);
            resumeReady = false;
            resumePreparation = StartCoroutine(PrepareRetainedResume());
        }
        IEnumerator PrepareRetainedResume()
        {
            var camera = Camera.main;
            var origin = camera != null ? camera.GetComponentInParent<XROrigin>() : null;
            if (origin == null || origin.Camera != camera) yield break;
            var observer = camera.GetComponent<CoursePoseReadiness>();
            observer?.BeginPlacementVisit();
            double deadline = Time.realtimeSinceStartupAsDouble + 8;
            bool aligned = false;
            while (SystemSuspended && Time.realtimeSinceStartupAsDouble < deadline) {
                var sample = ReadPlacementSample();
                if (sample.valid && sample.hasHorizontalForward && (!sample.requiresFreshPose || sample.freshPose)) {
                    if (!aligned) {
                        // Adjust the tracking origin once, preserving the retained world,
                        // hold identities, progress and camera's package-owned pose driver.
                        if (!origin.MatchOriginUpCameraForward(Vector3.up, resumeAnchor.rotation * Vector3.forward) ||
                            !origin.MoveCameraToWorldLocation(resumeAnchor.position)) yield break;
                        aligned = true;
                        courseView.ClimbRun.ResetTrackedHands();
                        observer?.BeginPlacementVisit();
                        yield return null;
                        continue;
                    }
                    resumeEvidence = sample; resumeReady = true; resumePreparation = null;
                    yield break;
                }
                yield return null;
            }
            resumePreparation = null;
        }
        public void RequestReturnToTitle(Action acknowledgment)
        {
            titleReturnObjects = new UnityEngine.Object[] { courseView?.ClimbRun?.gameObject, controls };
            ReturnToTitle();
            titleReturnAcknowledgment = acknowledgment;
            titleReturnFrame = Time.frameCount;
        }
        public void ReturnToTitle()
        {
            ClearEntrySequence();
            if (resumePreparation != null) StopCoroutine(resumePreparation);
            resumePreparation = null; resumeReady = false; SystemSuspended = false; hasResumeAnchor = false;
            RestoreRetainedRendering();
            if (preparation != null) StopCoroutine(preparation);
            courseAudio?.StopClimb();
            preparation = null; if (controls != null) { controls.Dispose(); Destroy(controls); controls = null; } courseView?.Clear(); Countdown = 0; CurrentPhase = Phase.Title;
        }
        void OnDestroy() { ClearEntrySequence(); }
    }
}
#endif
