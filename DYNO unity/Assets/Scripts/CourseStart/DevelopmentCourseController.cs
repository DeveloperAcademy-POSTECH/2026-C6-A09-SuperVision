#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using System.Collections;
using SuperVision.ReachData;
using SuperVision.ExperimentalClimb;
using UnityEngine;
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
        int measuredHand = -1; // 0 left, 1 right; -1 uses the direct-game fixture.
        // Capture the mode at the start of a run. Native settings can finish
        // initializing after the title command, so reading them again midway
        // through preparation could mix a direct game with stale workspace data.
        bool usePersonalizedSession;
        bool UsePersonalizedCourse => measuredHand < 0 && usePersonalizedSession;
        Coroutine preparation;
        bool referenceConfigured;
        string workspaceSnapshot;
        CourseHeadSample placement;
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
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentPublishSession(float remaining, int reason, int completed, int total, int simulated);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern float RC_DevelopmentVolume(int channel);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentAcknowledgeTitleReturn();
        void Start() { RC_DevelopmentPublish(0, 0); }
        void ReadNativeCommands()
        {
            if (CurrentPhase != Phase.Title && CurrentPhase != Phase.Error && !UnityEngine.XR.VisionOS.VisionOS.IsImmersiveSpaceReady())
                ReturnToTitle();
            int command = RC_DevelopmentPopCommand();
            if (command == 2) RequestReturnToTitle(RC_DevelopmentAcknowledgeTitleReturn);
            else HandleCommand(command);
            effectsVolume = RC_DevelopmentVolume(1);
            courseAudio?.SetVolumes(RC_DevelopmentVolume(0), effectsVolume);
        }
#endif
        void Awake()
        {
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
                source.volume = effectsVolume;
        }
        // Run after the climb motor so a final pull and timeout in one frame have a stable order.
        void LateUpdate()
        {
            AdvanceSession(Time.unscaledDeltaTime);
            RefreshHandPresentation();
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_DevelopmentPublishSession(RemainingSeconds, EndReason, courseView?.ClimbRun?.UsedHoldCount ?? 0,
                courseView?.ClimbRun?.Count ?? 0, SimulatedEnd ? 1 : 0);
            RC_DevelopmentPublish((int)CurrentPhase, Countdown);
#endif
        }
        // The same command path is used by SwiftUI and the development flow checks.
        public void HandleCommand(int command)
        {
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
            if(command!=0)PlacementDiagnostics.Mark("command", command);
#endif
            if (command == 1 || command == 9 || command == 10) {
                ReturnToTitle();
                measuredHand = command == 1 ? -1 : command - 9;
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
        }
        public void AdvanceSession(float delta)
        {
            if (CurrentPhase == Phase.Playing) {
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
        void OnApplicationPause(bool paused) { if (paused) Pause(); }
        public void Begin()
        {
            if (CurrentPhase != Phase.Title) return;
            if(Camera.main!=null)Camera.main.GetComponent<CoursePoseReadiness>()?.BeginPlacementVisit();
            RemainingSeconds = 180; EndReason = 0; SimulatedEnd = false;
            countdownCuePlayed = false; timeWarningPlayed = false;
            preparation = StartCoroutine(Prepare());
        }
        IEnumerator Prepare()
        {
            CurrentPhase = Phase.Preparing;
            usePersonalizedSession = measuredHand < 0 && PersonalizedExperiment.Enabled;
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
            PlacementDiagnostics.Mark("prepare-begin");
#endif
            yield return null;
            try
            {
                if (courseView == null) throw new InvalidOperationException("Course view missing");
                if (UsePersonalizedCourse)
                {
                    if (workspaceSnapshot == null)
                        workspaceSnapshot = PersonalizedExperiment.UseSyntheticExample
                            ? PersonalizedExperiment.ReadSyntheticFixture() : PersonalizedExperiment.ReadWorkspace();
                    if (ReachWorkspaceReader.Read(workspaceSnapshot).workflowStatus != "completed")
                        throw new InvalidOperationException("측정이 완료되지 않았습니다. 양손 측정을 재확인해 주세요.");
                }
                else if (measuredHand < 0)
                {
                    if (syntheticInput == null) throw new InvalidOperationException("Development input missing");
                    // Direct game uses a seeded development course and does not
                    // consume fixture geometry. Do not let stale parser data
                    // block a normal launch or leak a previous personalized run.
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
                if(UsePersonalizedCourse && !referenceConfigured) {
                    courseView.PersonalizedWorkspaceJSON=workspaceSnapshot;
                    courseView.generatedSettings.upper=PersonalizedExperiment.UpperDifficulty;
                    courseView.courseSeed=PersonalizedExperiment.CourseSeed;
                    referenceConfigured=true;
                    deadline=Time.realtimeSinceStartupAsDouble+20;
                }
                bool built=false;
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
                CurrentPhase=Phase.Dissolving;
                controls=gameObject.AddComponent<SpatialGameControls>();controls.Initialize(this,courseView.material);controls.SetDimmed(true);
                float elapsed=0;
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
                while(elapsed<3.6f && PlacementStillValid()) {
                    if(elapsed<3){
                        if(!countdownCuePlayed) { countdownCuePlayed = true; courseAudio?.PlayStartCountdown(); }
                        CurrentPhase=Phase.Countdown;Countdown=Mathf.CeilToInt(3-elapsed);controls.ShowCountdown(Countdown);
                    }
                    else {Countdown=0;CurrentPhase=Phase.Starting;}
                    elapsed+=Time.unscaledDeltaTime;
                    yield return null;
                }
                if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                if(UsePersonalizedCourse&&!courseView.ClimbRun.VisualsFitted){PreparationFailed("홀드 접점 준비를 완료하지 못했습니다. 다시 시작해 주세요.");yield break;}
                Countdown=0;
                courseAudio?.BeginClimb();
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
        public void Resume() { if (CurrentPhase == Phase.Paused) { if(UsePersonalizedCourse)courseView.Amplification?.SetRequestedEnabled(PersonalizedExperiment.AmplificationEnabled); courseAudio?.ResumeClimb(); courseView.SetPaused(false); controls?.SetDimmed(false); CurrentPhase = Phase.Playing; RefreshHandPresentation(); } }
        public void RequestReturnToTitle(Action acknowledgment)
        {
            titleReturnObjects = new UnityEngine.Object[] { courseView?.ClimbRun?.gameObject, controls };
            ReturnToTitle();
            titleReturnAcknowledgment = acknowledgment;
            titleReturnFrame = Time.frameCount;
        }
        public void ReturnToTitle()
        {
            if (preparation != null) StopCoroutine(preparation);
            courseAudio?.StopClimb();
            preparation = null; if (controls != null) { controls.Dispose(); Destroy(controls); controls = null; } courseView?.Clear(); Countdown = 0; CurrentPhase = Phase.Title;
        }
    }
}
#endif
