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
        // Set only after the forest's entry veil has gone and a frame has elapsed.
        // Scene activation alone still leaves the player looking at the white cover.
        public bool EnvironmentPresented { get; private set; }
        public const int SessionSeconds = 180;
        public float RemainingSeconds { get; private set; } = SessionSeconds;
        public bool CheckpointTutorialBlocking { get; private set; }
        bool sessionClockStarted, checkpointTutorialResolved;
#if UNITY_EDITOR
        public Func<bool> CheckpointTutorialRequestOverride;
        public Func<bool> CheckpointTutorialCompleteOverride;
#endif
        bool RequestCheckpointTutorial() {
#if UNITY_VISIONOS && !UNITY_EDITOR
            return RC_DevelopmentBeginCheckpointTutorial()!=0;
#elif UNITY_EDITOR
            return CheckpointTutorialRequestOverride?.Invoke()==true;
#else
            return false;
#endif
        }
        bool CheckpointTutorialIsComplete() {
#if UNITY_VISIONOS && !UNITY_EDITOR
            return RC_DevelopmentCheckpointTutorialCompleted()!=0;
#elif UNITY_EDITOR
            return CheckpointTutorialCompleteOverride?.Invoke()==true;
#else
            return true;
#endif
        }
        // Star items only; holds and time do not score. Not shown in the HUD.
        public int Score { get; private set; }
        // A clock adds its seconds the moment it is touched, never above the session's
        // starting time; a star adds its points.
        void TakePickup(int kind, int amount)
        {
            if (CurrentPhase != Phase.Playing || CheckpointTutorialBlocking || SystemSuspended || amount <= 0) return;
            if (kind == 0)
            {
                float sessionSeconds = SessionSeconds;
                RemainingSeconds = Mathf.Min(sessionSeconds, RemainingSeconds + amount);
                if (RemainingSeconds > 10f) timeWarningPlayed = false;
            }
            else Score += amount;
        }
        public int EndReason { get; private set; } // 1=quit, 2=timeout, 3=completed
        public bool SimulatedEnd { get; private set; }
        float endingSeconds;
        ClimbingAudioDirector courseAudio;
        float effectsVolume = 1;
        bool countdownCuePlayed, timeWarningPlayed;
        public TextAsset syntheticInput;
        public PlaceholderCourseView courseView;
        [Tooltip("Initial horizontal view offset for the forest, in degrees to the right.")]
        public float forestInitialViewYaw = 70f;
        XROrigin yawAdjustedOrigin;
        float appliedForestYaw;
        [Tooltip("Disable to restore the pre-intro floating demo start without changing its course.")]
        public bool dioramaEntryEnabled = true;
        public DioramaEntrySequence EntrySequence { get; private set; }
        void ClearEntrySequence() {
            if(EntrySequence!=null){EntrySequence.Dispose();Destroy(EntrySequence.gameObject);EntrySequence=null;}
        }
        int measuredHand = -1; // 0 left, 1 right; -1 uses the direct-game fixture.
        public int MovementRecordingHand {
            get {
                var run = courseView?.ClimbRun;
                if (measuredHand >= 0) return measuredHand;
                if (run?.Layout is FloatingDemoCourse route && route.ReachPlan != null) return route.ReachPlan.Hand;
                if (run != null && run.AffectedHand >= 0) return run.AffectedHand;
                return 1; // Legacy direct-game launch defaults to the right hand.
            }
        }
#if UNITY_EDITOR
        // Explicit legacy fixture for the old 32-hold regression suite only.
        public bool LegacyCourseForChecks;
#endif
        bool personalizeIslands;
        System.Threading.CancellationTokenSource planningCancellation;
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
        bool preparingRun;
        Phase pausedFrom = Phase.Playing;
        double preparationPauseAt, preparationPausedSeconds;
        bool PreparationPaused => CurrentPhase == Phase.Paused && pausedFrom != Phase.Playing;
        double PreparationNow => Time.realtimeSinceStartupAsDouble - preparationPausedSeconds -
            (PreparationPaused ? Time.realtimeSinceStartupAsDouble - preparationPauseAt : 0);
        IEnumerator RunPreparation(IEnumerator flow)
        {
            preparingRun=true;
            try {
                while (true) {
                    if (PreparationPaused) { yield return null; continue; }
                    if (!flow.MoveNext()) yield break;
                    yield return flow.Current;
                }
            } finally { preparingRun=false; (flow as IDisposable)?.Dispose(); }
        }
        CourseEntryTiming entryTiming;
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_DevelopmentForestFlags();
        readonly System.Collections.Generic.List<float> forestFrameTimes = new System.Collections.Generic.List<float>();
        int forestFlags = -1;
        double forestPollAt, forestWindowAt;
        void MeasureForestPerformance()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now >= forestPollAt) {
                forestPollAt = now + .5;
                int flags = RC_DevelopmentForestFlags();
                if (flags != forestFlags) {
                    forestFlags = flags; forestFrameTimes.Clear(); forestWindowAt = now;
                    Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "[ForestPerf] settings grass={0} trees={1}", (flags & 1) == 0, (flags & 2) == 0);
                }
                courseView?.SetDebugVegetation((flags & 1) != 0, (flags & 2) != 0);
            }
#if DEVELOPMENT_BUILD
            if (CurrentPhase != Phase.Playing || SystemSuspended || courseView == null || !courseView.IsEnvironmentReady) {
                forestFrameTimes.Clear(); forestWindowAt = now; return;
            }
            forestFrameTimes.Add(Time.unscaledDeltaTime * 1000f);
            if (now - forestWindowAt < 10 || forestFrameTimes.Count == 0) return;
            float sum = 0;
            foreach (float ms in forestFrameTimes) sum += ms;
            forestFrameTimes.Sort();
            int p95 = Mathf.Clamp(Mathf.CeilToInt(forestFrameTimes.Count * .95f) - 1, 0, forestFrameTimes.Count - 1);
            var grassStats = courseView.GrassRenderStats;
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null,
                "[ForestPerf] grass={0} trees={1} frames={2} avgFps={3:F1} avgFrameMs={4:F1} p95FrameMs={5:F1} windowSec={6:F1} grassClustersLast={7} grassInstancesLast={8} grassDrawsLast={9}",
                (forestFlags & 1) == 0, (forestFlags & 2) == 0, forestFrameTimes.Count,
                sum > 0 ? 1000f * forestFrameTimes.Count / sum : 0, sum / forestFrameTimes.Count, forestFrameTimes[p95], now - forestWindowAt,
                grassStats.clusters, grassStats.instances, grassStats.draws);
            forestFrameTimes.Clear(); forestWindowAt = now;
#endif
        }
#endif
        bool referenceConfigured;
        string workspaceSnapshot;
        float? challengeExtraRiseSnapshot;
        CourseHeadSample placement;
        public bool SystemSuspended { get; private set; }
        public bool SystemResumeReady => resumeReady && ResumeEvidenceReady();
        public int RetainedSessionID => CanRetainSession ? courseView.ClimbRun.GetInstanceID() : 0;
        public int InterruptionGeneration => interruptionGeneration;
        bool CanRetainSession => !PreparationPaused && courseView != null && courseView.ClimbRun != null &&
            (CurrentPhase == Phase.Playing || CurrentPhase == Phase.Paused || CurrentPhase == Phase.Ending || CurrentPhase == Phase.Results);
        int interruptionGeneration;
        bool resumeReady, cameraHidden;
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
            EnvironmentPresented = false;
            CheckpointTutorialBlocking=false; sessionClockStarted=false; checkpointTutorialResolved=false;
            ClearEntrySequence();
            courseAudio?.StopClimb();
            if(controls!=null){controls.Dispose();Destroy(controls);controls=null;}
            courseView?.Clear();Countdown=0;CurrentPhase=Phase.Preparing;
        }
        void PreparationFailed(string code, string message, Exception error = null) {
            entryTiming?.Mark("failed:" + code);
            ClearPreparationAttempt();CurrentPhase=Phase.Error;preparation=null;
            PersonalizedExperiment.Status(message);
            Debug.LogWarning("[DevelopmentCourse] preparation-failed code="+code+" message="+message+(error==null ? "" : " error="+error));
        }
        SpatialGameControls controls;
        Coroutine returnTransition;
        Action titleReturnAcknowledgment;
        int titleReturnFrame;
        UnityEngine.Object[] titleReturnObjects;
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_DevelopmentPopCommand();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_DevelopmentBeginCheckpointTutorial();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_DevelopmentCheckpointTutorialCompleted();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentPublish(int phase, int countdown);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentPublishEnvironmentReady(int ready);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentTutorialSkipAvailable(int available);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentPublishMovementHand(int hand);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentPublishSessionV2(float remaining, int reason, int completed, int total, int simulated, int ropePhase, int seconds, int checkpointFlag);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_PlayerFootplateVisible();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern float RC_DevelopmentVolume(int channel);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentAcknowledgeTitleReturn();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_DevelopmentInterruptionGeneration();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_DevelopmentPublishRetention(int session, int generation, int ready, int suspended);
        void Start() { RC_DevelopmentPublishEnvironmentReady(0); RC_DevelopmentPublish(0, 0); }
        void ReadNativeCommands()
        {
            ObserveSystemInterruption(UnityEngine.XR.VisionOS.VisionOS.IsImmersiveSpaceReady(), RC_DevelopmentInterruptionGeneration());
            int command = RC_DevelopmentPopCommand();
            // 16 is the native recovery cleanup of a game the player already left.
            if (command == 2 || command == 16) RequestReturnToTitle(RC_DevelopmentAcknowledgeTitleReturn, command == 16);
            else HandleCommand(command);
            courseView?.SetFootplatePreference(RC_PlayerFootplateVisible() != 0);
            effectsVolume = RC_DevelopmentVolume(1);
            courseAudio?.SetVolumes(RC_DevelopmentVolume(0), effectsVolume);
        }
#endif
        void Awake()
        {
            gameObject.AddComponent<SystemInterruptionObserver>().owner = this;
            gameObject.AddComponent<WristPauseHUD>().owner = this;
            gameObject.AddComponent<SuperVision.MountainMinimap.MountainMapPublisher>();
            courseAudio = gameObject.AddComponent<ClimbingAudioDirector>();
        }
        void Update()
        {
            // Deferred Destroy has finished. Complete the consumed request before reading another.
            if (titleReturnAcknowledgment != null && CurrentPhase == Phase.Title && Time.frameCount > titleReturnFrame &&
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
#if UNITY_VISIONOS && !UNITY_EDITOR
            MeasureForestPerformance();
#endif
            if (!SystemSuspended && CanRetainSession) CaptureResumeAnchor();
            AdvanceSession(Time.unscaledDeltaTime);
            RefreshHandPresentation();
#if UNITY_VISIONOS && !UNITY_EDITOR
            RC_DevelopmentPublishRetention(RetainedSessionID, interruptionGeneration, SystemResumeReady ? 1 : 0, SystemSuspended ? 1 : 0);
            RC_DevelopmentTutorialSkipAvailable(CanSkipTutorial ? 1 : 0);
            RC_DevelopmentPublishMovementHand(MovementRecordingHand);
            RC_DevelopmentPublishSessionV2(RemainingSeconds, EndReason, courseView?.ClimbRun?.CourseUsed ?? 0,
                courseView?.ClimbRun?.CourseCount ?? 0, SimulatedEnd ? 1 : 0,
                courseView?.ClimbRun?.CurrentTraverse is DemoRopeTraverse rope ? (rope.Resting ? 1 : (int)rope.Phase + 1) : 0, SessionSeconds, courseView?.ClimbRun?.CurrentTraverse?.ShowCheckpointFlag==true ? 1 : 0);
            RC_DevelopmentPublishEnvironmentReady(EnvironmentPresented && courseView != null && courseView.IsEnvironmentReady &&
                UnityEngine.XR.VisionOS.VisionOS.IsImmersiveSpaceReady() ? 1 : 0);
            RC_DevelopmentPublish((int)CurrentPhase, Countdown);
#endif
        }
        // The same command path is used by SwiftUI and the development flow checks.
        bool CanSkipTutorial => CurrentPhase == Phase.Paused && !PreparationPaused &&
            !SystemSuspended && courseView?.ClimbRun?.CanSkipToFirstCheckpoint == true;

        public void HandleCommand(int command)
        {
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
            if(command!=0)PlacementDiagnostics.Mark("command", command);
#endif
            if (command == 1 || command == 9 || command == 10 || command == 12 || command == 13 || command == 15) {
                ReturnToTitle();
                personalizeIslands = command == 1 || command == 9 || command == 10;
#if UNITY_EDITOR
                if (LegacyCourseForChecks) personalizeIslands = false;
#endif
                courseView.LongDemoReach = command == 15;
                courseView.Demo = command == 12 || command == 15 || personalizeIslands ? DemoTerrain.Islands : command == 13 ? DemoTerrain.Cliff : DemoTerrain.None;
                measuredHand = command == 9 || command == 10 ? command - 9 : -1;
                workspaceSnapshot = null;
                challengeExtraRiseSnapshot = null;
                referenceConfigured = false;
                if (courseView != null) courseView.PersonalizedWorkspaceJSON = null;
                Begin();
            }
            else if (command == 2) ReturnToTitleWithTransition();
            else if (command == 3) Resume();
            else if (command == 4) Pause();
            else if (command == 5) { if (PreparationPaused) ReturnToTitleWithTransition(); else EndSession(1); }
            else if (command == 6 && (CurrentPhase == Phase.Paused || CurrentPhase == Phase.Results)) { ReturnToTitle(); Begin(); }
            else if (command == 7 && CurrentPhase == Phase.Paused) EndSession(3, true);
            else if (command == 8 && CurrentPhase == Phase.Paused) EndSession(2, true);
            else if (command == 14 && CurrentPhase == Phase.Paused && courseView.ClimbRun != null)
            {
                if (courseView.ClimbRun.Rope != null) courseView.ClimbRun.Rope.ReturnToCheckpoint();
                else courseView.ClimbRun.ResetStageStart();
                Resume();
            }
            else if (command == 17 && CanSkipTutorial)
            {
                courseView.ClimbRun.SkipToFirstCheckpoint();
                Resume();
            }
            else if (command == 11) PrepareSystemResume();
        }
        bool UpdateCheckpointClock()
        {
            bool tutorialCourse = courseView?.ClimbRun?.Layout is FloatingDemoCourse;
            var firstCheckpoint = courseView?.ClimbRun?.Rope;
            if (tutorialCourse && firstCheckpoint == null) return false;

            // Rope is assigned by top-out, before its first Rest update can
            // show or accept the summit diorama.
            if (tutorialCourse && !checkpointTutorialResolved && !CheckpointTutorialBlocking) {
                CheckpointTutorialBlocking = RequestCheckpointTutorial();
                checkpointTutorialResolved = !CheckpointTutorialBlocking;
                if (CheckpointTutorialBlocking) {
                    courseView.SetPaused(true);
                    courseAudio?.PauseClimb();
                    return false;
                }
            }
            if (CheckpointTutorialBlocking) {
                if (!CheckpointTutorialIsComplete()) {
                    // Recover the instruction window after system suspension without
                    // accepting it or releasing another pause owner.
                    if(CurrentPhase==Phase.Playing) RequestCheckpointTutorial();
                    return false;
                }
                CheckpointTutorialBlocking=false;
                checkpointTutorialResolved=true;
                // Closing an instruction must not undo a manual/system pause.
                if(CurrentPhase==Phase.Playing && !SystemSuspended) {
                    courseView.SetPaused(false); courseAudio?.ResumeClimb();
                }
            }
            if (!sessionClockStarted)
                sessionClockStarted = !tutorialCourse || firstCheckpoint.CheckpointDiorama?.Accepted == true;
            return sessionClockStarted;
        }
        public void AdvanceSession(float delta)
        {
            if (SystemSuspended) return;
            if (CheckpointTutorialBlocking || CurrentPhase == Phase.Playing) {
                if (!UpdateCheckpointClock()) return;
            }
            if (CurrentPhase == Phase.Playing) {
                var rope=courseView?.ClimbRun?.Rope;
                if (rope != null) courseAudio?.SetRopeAscent(rope.TransitionAscent);
                // The first checkpoint starts the clock at touch, including its departure.
                // Later checkpoint rests retain their existing timer pause.
                if (courseView?.ClimbRun?.CurrentTraverse is DemoRopeTraverse current && current != rope && current.Resting) return;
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
            CheckpointTutorialBlocking=false;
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
            entryTiming = new CourseEntryTiming();
            entryTiming.Mark("start-command");
            // A cold visionOS install can otherwise compile the first Metal program
            // while the entry veil is already covering the display. Publish Preparing
            // before waiting so the native title keeps its preparation surface visible.
            CurrentPhase = Phase.Preparing;
            ApplyForestInitialYaw();
            if(Camera.main!=null)Camera.main.GetComponent<CoursePoseReadiness>()?.BeginPlacementVisit();
            PersonalizedExperiment.Status("");
            sessionClockStarted=false; checkpointTutorialResolved=false; CheckpointTutorialBlocking=false;
            RemainingSeconds = SessionSeconds; Score = 0; EndReason = 0; SimulatedEnd = false;
            countdownCuePlayed = false; timeWarningPlayed = false;
            pausedFrom=Phase.Playing; preparationPausedSeconds=0;
            EnvironmentPresented = false;
            preparation = StartCoroutine(RunPreparation(Prepare()));
        }
        void ApplyForestInitialYaw()
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            if (yawAdjustedOrigin != null || courseView == null) return;
            var camera = Camera.main;
            var origin = camera != null ? camera.GetComponentInParent<XROrigin>() : null;
            if (origin == null || origin.Camera != camera) {
                Debug.LogWarning("[DevelopmentCourse] Cannot apply initial forest view yaw: XR Origin unavailable.");
                return;
            }
            appliedForestYaw = forestInitialViewYaw;
            origin.transform.RotateAround(camera.transform.position, Vector3.up, appliedForestYaw);
            yawAdjustedOrigin = origin;
#endif
        }
        void RestoreForestInitialYaw()
        {
            if (yawAdjustedOrigin == null) return;
            var camera = yawAdjustedOrigin.Camera;
            if (camera != null)
                yawAdjustedOrigin.transform.RotateAround(camera.transform.position, Vector3.up, -appliedForestYaw);
            yawAdjustedOrigin = null;
            appliedForestYaw = 0;
        }
        IEnumerator Prepare()
        {
            // Headset re-entry can report a tracked head before the package pose
            // driver has received the first pose from its new origin. Keep the
            // title's preparation surface up through that settling period rather
            // than turning a normal re-entry delay into an Error/title fallback.
            const double placementTimeoutSeconds = 40;
            CurrentPhase = Phase.Preparing;
            PersonalizedExperiment.Status(SuperVision.CourseStart.DynoInterfaceLanguage.Text("게임 그래픽을 준비하고 있어요.", "Preparing game graphics."));
            entryTiming.Mark("shader-warmup-wait-start");
            yield return GameplayShaderWarmup.WaitForCompletion();
            entryTiming.Mark("shader-warmup-ready");
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
            PlacementDiagnostics.Mark("prepare-begin");
#endif
            yield return null;
            FloatingReachInput floatingReach = null;
            try
            {
                if (courseView == null) throw new InvalidOperationException("Course view missing");
                if (personalizeIslands)
                {
                    workspaceSnapshot ??= measuredHand < 0 ? PersonalizedExperiment.ReadBundledMeasurement() : PersonalizedExperiment.ReadSelectedMeasurement();
                    courseView.PersonalizedWorkspaceJSON = workspaceSnapshot;
                }
                else if (UseGeneratedCourse)
                {
                    if (workspaceSnapshot == null)
                        workspaceSnapshot = PersonalizedExperiment.ReadDefaultFixture();
                    if (ReachWorkspaceReader.Read(workspaceSnapshot).workflowStatus != "completed")
                        throw new InvalidOperationException(SuperVision.CourseStart.DynoInterfaceLanguage.Text("측정이 완료되지 않았습니다. 양손 측정을 재확인해 주세요.", "Please complete the measurement for both hands."));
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
                string code = courseView == null ? "course-view-missing" : "measurement-input";
                string message = courseView == null
                    ? SuperVision.CourseStart.DynoInterfaceLanguage.Text("게임 화면을 준비하지 못했어요. 앱을 다시 시작한 뒤 다시 시도해 주세요.", "The game graphics couldn’t load. Restart DYNO and try again.")
                    : SuperVision.CourseStart.DynoInterfaceLanguage.Text("측정 결과를 게임에 적용하지 못했어요. 측정 결과를 다시 확인해 주세요.", "The measurement couldn’t be applied. Please check your results.");
                PreparationFailed(code, message, error); yield break;
            }
            PersonalizedCourse preparedPlan = null;
            if (UseGeneratedCourse || personalizeIslands)
            {
                if (!referenceConfigured)
                {
                    courseView.PersonalizedWorkspaceJSON = workspaceSnapshot;
                    courseView.generatedSettings.upper = PersonalizedExperiment.UpperDifficulty;
                    courseView.courseSeed = PersonalizedExperiment.CourseSeed;
                    referenceConfigured = true;
                }
                bool floating = personalizeIslands;
                bool longReach = courseView.LongDemoReach;
                var workspace = workspaceSnapshot;
                var seed = courseView.courseSeed;
                var settings = new GeneratedCourseSettings {
                    upper = courseView.generatedSettings.upper,
                    lowerGoal = courseView.generatedSettings.lowerGoal,
                    upperGoal = courseView.generatedSettings.upperGoal
                };
                var cancellation = new System.Threading.CancellationTokenSource();
                planningCancellation = cancellation;
                var token = cancellation.Token;
                var readExample = PersonalizedExperiment.BundledMeasurementReader();
                int selectedHand = measuredHand;
                challengeExtraRiseSnapshot ??= floating && selectedHand < 0
                    ? PersonalizedExperiment.DemoChallengeExtraRise : FloatingDemoCourse.DefaultChallengeExtraRise;
                float demoExtraRise = challengeExtraRiseSnapshot.Value;
                var planning = DynoInterfaceLanguage.RunInBackground(() => {
                    try {
                        var input = ReachWorkspaceReader.Read(workspace);
                        if (floating)
                        {
                            var reach = FloatingReachInput.PrepareMeasuredCourse(input, selectedHand, longReach, readExample, token, demoExtraRise);
                            return (plan: (PersonalizedCourse)null, reach, error: (Exception)null);
                        }
                        var plan = new PersonalizedCourse(input, seed, settings, token);
                        token.ThrowIfCancellationRequested();
                        PersonalizedExperiment.ValidateMapping(workspace, plan);
                        return (plan, reach: (FloatingReachInput)null, error: (Exception)null);
                    } catch (Exception error) { return (plan: (PersonalizedCourse)null, reach: (FloatingReachInput)null, error); }
                });
                while (!planning.IsCompleted) yield return null;
                planningCancellation = null;
                cancellation.Dispose();
                var result = planning.Result;
                if (result.error != null)
                {
                    PreparationFailed("course-planning", SuperVision.CourseStart.DynoInterfaceLanguage.Text("도달 범위에 맞는 코스를 준비하지 못했어요.", "A course couldn’t be prepared for this reach range."), result.error);
                    yield break;
                }
                preparedPlan = result.plan;
                floatingReach = result.reach;
                if (floatingReach?.UsesExampleLayout == true)
                    PersonalizedExperiment.Status(SuperVision.CourseStart.DynoInterfaceLanguage.Text("이번 측정 범위가 부족해 예시 배치로 부유섬을 준비하고 있어요.", "Preparing the sample island layout for this session."));
            }
            for (int attempt = 0; attempt < 2; attempt++)
            {
                double deadline = PreparationNow + placementTimeoutSeconds;
                // Read forest data while floor/head evidence settles. Activation and
                // all placement-dependent work still wait for the existing safety gate.
                courseView.PreloadEnvironment(entryTiming);
                var gate=new CoursePlacementGate();
                bool ready=false;
                while(PreparationNow<deadline) {
                    if(gate.Observe(ReadPlacementSample(),out placement)){ready=true;break;}
                    if (PreparationNow >= deadline - placementTimeoutSeconds + 8)
                        PersonalizedExperiment.Status(SuperVision.CourseStart.DynoInterfaceLanguage.Text("머리 위치와 정면 방향을 확인하고 있어요. 편안히 앉아 주변을 천천히 둘러봐 주세요.", "Checking your head position and direction. Sit comfortably and slowly look around."));
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
                    var driver=Camera.main!=null?Camera.main.GetComponent<CoursePoseReadiness>():null;
                    string reason=driver!=null?driver.CaptureEvidence().reason:"no-pose-driver";
                    if(reason!=lastPlacementWaitReason){PlacementDiagnostics.Mark("placement-wait:"+reason);lastPlacementWaitReason=reason;}
#endif
                    yield return null;
                }
                if (!ready)
                {
                    // Give a Floor classification the final sampling opportunity. If it is
                    // still unavailable but head tracking is sound, use the documented
                    // eye-to-floor fallback rather than failing the whole course start.
                    var fallbackSample = ReadPlacementSample();
                    if (gate.Observe(fallbackSample, out placement)) ready = true;
                    else if (gate.CanPlaceWithFallback(fallbackSample))
                    {
                        placement = fallbackSample;
                        ready = true;
                        entryTiming.Mark("placement-floor-fallback");
                        int centimeters = Mathf.RoundToInt(Mathf.Clamp(courseView.groundStyle.eyeClearance, .8f, 1.4f) * 100f);
                        PersonalizedExperiment.Status(SuperVision.CourseStart.DynoInterfaceLanguage.Text($"바닥을 찾지 못해 기본 설정으로 공간을 배치합니다 · 바닥 높이: 머리에서 {centimeters}cm 아래", $"Floor not detected. Using the default floor height, {centimeters} cm below your head."));
#if UNITY_EDITOR || DYNO_PLACEMENT_DIAGNOSTICS
                        PlacementDiagnostics.Mark("placement-floor-fallback");
#endif
                    }
                }
                if(!ready)break;
                if (CourseRuntimePlatform.IsSimulator && !placement.hasFloor)
                    entryTiming.Mark("placement-simulator-default-floor");
                entryTiming.Mark("placement-ready");
                PersonalizedExperiment.Status(SuperVision.CourseStart.DynoInterfaceLanguage.Text("클라이밍 환경을 만들고 있어요.", "Building the climbing environment."));
                bool built=false;
                // Terrain footprints need fitted contacts. Prime models while camera-hidden;
                // the finished world is revealed only after the transition cover is opaque.
                try { courseView.Prepare(placement, measuredHand, preparedPlan, floatingReach);courseView.PrimeHoldReveal();courseView.ClimbRun.Completed+=()=>EndSession(3);courseView.ClimbRun.PickupTaken+=TakePickup;built=true; }
                catch(Exception error){PreparationFailed("course-build", SuperVision.CourseStart.DynoInterfaceLanguage.Text("클라이밍 환경을 만들지 못했어요. 앱을 다시 시작한 뒤 다시 시도해 주세요.", "The climbing environment couldn’t be built. Restart DYNO and try again."), error);}
                if(!built)yield break;
                entryTiming.Mark("course-created");
                // Start the reveal clock only after both independent visual systems exist.
                // This prevents a slow additive load from receiving an already-finished
                // reveal value and popping in at a different moment on each launch.
                double visualReadyDeadline = PreparationNow + 8;
                bool backdropReadyLogged = false;
                while (PreparationNow < visualReadyDeadline)
                {
                    if (!backdropReadyLogged && courseView.Backdrop != null && courseView.Backdrop.IsBuilt) {
                        backdropReadyLogged = true;
                        entryTiming.Mark("backdrop-ready");
                    }
                    if (courseView.IsEnvironmentReady && backdropReadyLogged) break;
                    yield return null;
                }
                if (!courseView.IsEnvironmentReady || courseView.Backdrop == null || !courseView.Backdrop.IsBuilt)
                {
                    string code;
                    string message;
                    if (!courseView.IsEnvironmentReady)
                    {
                        code = "environment-not-ready";
                        message = SuperVision.CourseStart.DynoInterfaceLanguage.Text("주변 공간과 배경을 만드는 데 시간이 더 필요해요. 정면을 바라보고 주변을 천천히 둘러본 뒤 다시 시작해 주세요.", "The surroundings are taking a while to load. Face forward, slowly look around, and try again.");
                    }
                    else if (courseView.Backdrop == null)
                    {
                        code = "backdrop-missing";
                        message = SuperVision.CourseStart.DynoInterfaceLanguage.Text("클라이밍 벽을 만들지 못했어요. 주변 공간 인식이 안정된 뒤 다시 시작해 주세요.", "The climbing wall couldn’t load. Wait for surroundings tracking and try again.");
                    }
                    else
                    {
                        code = "backdrop-not-built";
                        message = SuperVision.CourseStart.DynoInterfaceLanguage.Text("클라이밍 벽 모델 준비가 지연되고 있어요. 잠시 후 다시 시작해 주세요.", "The wall model is taking a while to load. Try again in a moment.");
                    }
                    PreparationFailed(code, message);
                    yield break;
                }
                // Fit every hold while it is still excluded from the camera. The veil is
                // intentionally not shown during this potentially slow preparation.
                PersonalizedExperiment.Status(SuperVision.CourseStart.DynoInterfaceLanguage.Text("홀드 위치를 준비하고 있어요.", "Preparing hold positions."));
                entryTiming.Mark("environment-and-backdrop-ready");
                courseView.PrimeHoldReveal();
                double holdVisualReadyDeadline = PreparationNow + 8;
                while (PreparationNow < holdVisualReadyDeadline &&
                    !courseView.AreHoldVisualsReady)
                    yield return null;
                if (!courseView.AreHoldVisualsReady)
                {
                    PreparationFailed("hold-visual-timeout", SuperVision.CourseStart.DynoInterfaceLanguage.Text("홀드 위치는 계산됐지만 화면 준비가 지연되고 있어요. 잠시 후 다시 시작해 주세요.", "Hold positions are ready, but the graphics are taking a while. Try again in a moment."));
                    yield break;
                }

                CurrentPhase=Phase.Dissolving;
                entryTiming.Mark("holds-ready-cover-start");
                entryTiming.Mark("controls-initialize-start");
                controls=gameObject.AddComponent<SpatialGameControls>();controls.Initialize(this,courseView.material);controls.SetDimmed(true);
                entryTiming.Mark("controls-initialize-complete");
                // Replace per-asset growth with a single centre-out white cover. At full
                // coverage, no generated mesh, terrain, skybox, or hold can be seen while
                // its visibility flips to the final state.
                float elapsed=0;
                // Linger on the first white centre before it reaches the edge. This reads
                // as the room gently whitening rather than a full-screen white flash.
                const float coverSeconds=2.2f;
                courseView.SetFloorReveal(0); courseView.SetCliffReveal(0); courseView.SetHoldReveal(0); courseView.SetEnvironmentReveal(0);
                entryTiming.Mark("cover-animation-start");
                double coverStarted = PreparationNow;
                while(elapsed<coverSeconds && PlacementStillValid()) {
                    elapsed=(float)(PreparationNow-coverStarted);
                    courseView.CoverWithEntryVeil(Mathf.Clamp01(elapsed/coverSeconds));
                    yield return null;
                }
                if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                entryTiming.Mark("cover-animation-complete");

                // Commit only the environment while the cover is opaque. The cliff and
                // holds deliberately remain hidden so their familiar build-up starts in
                // the already-settled forest, not behind the white transition veil.
                entryTiming.Mark("environment-visibility-start");
                courseView.SetCliffReveal(0); courseView.SetHoldReveal(0);
                // Terrain, scenery, grass and the grade warm in bounded batches while
                // the cover is opaque. Do not turn the reveal animation into a cold
                // device's first full forest render.
                yield return courseView.PrewarmEnvironmentPresentation();
                entryTiming.Mark("environment-visibility-complete");
                yield return null;
                // This measures the next Unity frame, not GPU/display completion.
                entryTiming.Mark("environment-next-frame");

                elapsed=0;
                const float revealSeconds=1.15f;
                entryTiming.Mark("forest-reveal-start");
                // The previous frame can include expensive first-use rendering. Never
                // charge its delta to an animation that is only starting now.
                double revealStarted = PreparationNow;
                while(elapsed<revealSeconds && PlacementStillValid()) {
                    elapsed=(float)(PreparationNow-revealStarted);
                    courseView.RevealThroughEntryVeil(Mathf.Clamp01(elapsed/revealSeconds));
                    yield return null;
                }
                if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                courseView.HideEntryVeil();
                entryTiming.Mark("forest-reveal-complete");
                // Give the uncovered forest a render opportunity before opening native HUD windows.
                // This is an engine-frame barrier, not a GPU/display completion fence.
                yield return null;
                if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                EnvironmentPresented = true;
                entryTiming.Mark("pause-hud-ready");

                var segment = courseView.ClimbRun;
                while (segment != null)
                {
                    try { segment = segment.PrepareRopeTraverse(); }
                    catch (Exception error)
                    {
                        PreparationFailed("floating-route", SuperVision.CourseStart.DynoInterfaceLanguage.Text("도달 범위에 맞는 부유섬 연결을 준비하지 못했어요.", "The islands couldn’t be connected with this reach range."), error);
                        yield break;
                    }
                    yield return null;
                }
                if (courseView.Demo == DemoTerrain.Islands && dioramaEntryEnabled)
                {
                    // Preparation already fitted all contacts; only presentation changes here.
                    controls.SetDimmed(false);
                    while (EntrySequence == null && PlacementStillValid())
                    {
                        var maps = GetComponent<SuperVision.MountainMinimap.MountainMapPublisher>();
                        if (maps == null)
                            maps = gameObject.AddComponent<SuperVision.MountainMinimap.MountainMapPublisher>();
                        try
                        {
                            var sceneMap = maps.BeginIntro();
                            if (sceneMap != null)
                            {
                                var root = new GameObject("Diorama entry sequence");
                                root.transform.SetParent(transform, false);
                                EntrySequence = root.AddComponent<DioramaEntrySequence>();
                                EntrySequence.Initialize(courseView, maps, sceneMap);
                            }
                        }
                        catch (Exception error)
                        {
                            ClearEntrySequence();
                            maps.EndIntro();
                            Debug.LogWarning("[DevelopmentCourse] Retrying diorama preparation: " + error);
                        }
                        if (EntrySequence == null)
                            yield return new WaitForSecondsRealtime(.5f);
                    }
                    if (!PlacementStillValid()) { ClearPreparationAttempt(); yield return null; continue; }
                    courseAudio?.BeginClimb(forestOnly:true);
                    entryTiming.Mark("diorama-interaction-start");
                    while(EntrySequence!=null && !EntrySequence.Complete && PlacementStillValid()) {
                        EntrySequence.Step(courseView.ClimbRun.ReadPresentationHand(0),courseView.ClimbRun.ReadPresentationHand(1),
                            Time.realtimeSinceStartupAsDouble,Time.unscaledDeltaTime);
                        yield return null;
                    }
                    if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                    ClearEntrySequence();
                    courseView.SetReveal(1);
                    courseView.ClimbRun.ResetTrackedHands();
                    entryTiming.Mark("diorama-interaction-complete");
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
                    courseView.ClimbRun.GetComponent<DemoRopeTraverse>()?.ShowCheckpointCharacter();
                }
                else
                {
                // The procedural rock has a height-based reveal shader, so this restores
                // the original floor-to-summit sweep without reintroducing per-asset
                // animation into the forest itself.
                elapsed=0;
                const float cliffRevealSeconds=4.2f;
                entryTiming.Mark("cliff-reveal-start");
                while(elapsed<cliffRevealSeconds && PlacementStillValid()) {
                    elapsed+=Time.unscaledDeltaTime;
                    courseView.SetCliffReveal(Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/cliffRevealSeconds)));
                    courseView.SetHoldReveal(0);
                    yield return null;
                }
                if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                courseView.SetCliffReveal(1);
                entryTiming.Mark("cliff-reveal-complete");

                // Holds are already fitted but camera-hidden. Reveal them only after the
                // whole rock face is visible, in the existing bottom-to-top overlap wave.
                elapsed=0;
                const float holdRevealSeconds=2.4f;
                entryTiming.Mark("holds-reveal-start");
                while(elapsed<holdRevealSeconds && PlacementStillValid()) {
                    elapsed+=Time.unscaledDeltaTime;
                    courseView.SetHoldReveal(Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/holdRevealSeconds)));
                    yield return null;
                }
                if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                courseView.SetHoldReveal(1);
                entryTiming.Mark("holds-reveal-complete");

                elapsed=0;
                entryTiming.Mark("countdown-start");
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
                }
                if(!PlacementStillValid()){ClearPreparationAttempt();yield return null;continue;}
                if(UseGeneratedCourse&&!courseView.ClimbRun.VisualsFitted){PreparationFailed("hold-contact-missing", SuperVision.CourseStart.DynoInterfaceLanguage.Text("홀드 접점 준비를 완료하지 못했어요. 다시 시작해 주세요.", "Hold contacts couldn’t be prepared. Try again."));yield break;}
                Countdown=0;
                courseAudio?.BeginClimb(forestOnly: courseView.Demo != DemoTerrain.None);
                controls.BeginPlaying();courseView.SetPaused(false);CurrentPhase=Phase.Playing;preparation=null;
                entryTiming.Mark("game-playing");
                yield break;
            }
            PreparationFailed("placement-tracking-timeout", SuperVision.CourseStart.DynoInterfaceLanguage.Text("머리 위치와 정면 방향을 안정적으로 확인하지 못했어요. 편안히 앉은 뒤 고개를 천천히 움직여 주변을 인식시킨 다음 다시 시작해 주세요.", "Head tracking isn’t steady. Sit comfortably, slowly look around, and try again."));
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
            bool preparing = preparingRun && (CurrentPhase == Phase.Preparing || CurrentPhase == Phase.Dissolving ||
                CurrentPhase == Phase.Calibrating || CurrentPhase == Phase.Countdown || CurrentPhase == Phase.Starting);
            if (CurrentPhase != Phase.Playing && !preparing) return;
            pausedFrom=CurrentPhase;
            if (preparing) preparationPauseAt=Time.realtimeSinceStartupAsDouble;
            courseAudio?.PauseClimb();
            courseView.SetPaused(true);
            if (!preparing) controls?.SetDimmed(true);
            CurrentPhase = Phase.Paused;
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
            if (CurrentPhase == Phase.Paused) {
                if (PreparationPaused) {
                    preparationPausedSeconds+=Time.realtimeSinceStartupAsDouble-preparationPauseAt;
                    CurrentPhase=pausedFrom;
                    // Preparation owns its reveal/countdown and keeps the climb motor paused.
                    courseAudio?.ResumeClimb();
                    RefreshHandPresentation();
                    return;
                }
                if(UseGeneratedCourse)courseView.Amplification?.SetRequestedEnabled(PersonalizedExperiment.AmplificationEnabled);
                if(!CheckpointTutorialBlocking) courseAudio?.ResumeClimb();
                courseView.SetPaused(CheckpointTutorialBlocking);controls?.SetDimmed(false);
                CurrentPhase=Phase.Playing;RefreshHandPresentation();
            }
        }
        public void ObserveSystemInterruption(bool spaceReady, int generation)
        {
            if (!CanRetainSession) {
                if (!spaceReady && CurrentPhase != Phase.Title && CurrentPhase != Phase.Error) ReturnToTitle();
                return;
            }
            if (!spaceReady && !SystemSuspended || generation > 0 && generation != interruptionGeneration)
                SuspendForSystem(generation > 0 ? generation : interruptionGeneration);
        }
        void CaptureResumeAnchor() // 필요 X? 
        {
            var sample = ReadPlacementSample();
            if (!sample.valid || !sample.hasHorizontalForward || sample.requiresFreshPose && !sample.freshPose) return;
            resumeAnchor = sample.pose;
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
            if (!SystemSuspended || !CanRetainSession) return;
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
            var evidence = observer != null ? JsonUtility.ToJson(observer.CaptureEvidence()) : "no-pose-observer";
            Debug.LogWarning("[DevelopmentCourse] retained-resume-pose-timeout evidence=" + evidence);
            resumePreparation = null;
        }
        // immediate: native recovery after the player left the game (for example a
        // measurement is starting). Skip the ten-second exit sequence: the course is
        // cleared and the camera hidden by SuspendForSystem is restored in this frame.
        public void RequestReturnToTitle(Action acknowledgment, bool immediate = false)
        {
            titleReturnObjects = new UnityEngine.Object[] { courseView?.ClimbRun?.gameObject, controls };
            titleReturnAcknowledgment = acknowledgment;
            titleReturnFrame = Time.frameCount;
            if (immediate) ReturnToTitle(); else ReturnToTitleWithTransition();
        }

        bool CanAnimateReturn => courseView != null && courseView.IsPrepared && courseView.IsEnvironmentReady &&
            (CurrentPhase == Phase.Playing || CurrentPhase == Phase.Paused || CurrentPhase == Phase.Ending ||
             CurrentPhase == Phase.Results || CurrentPhase == Phase.Countdown || CurrentPhase == Phase.Starting);

        void ReturnToTitleWithTransition()
        {
            if (returnTransition != null) return;
            if (!CanAnimateReturn) { ReturnToTitle(); return; }
            returnTransition = StartCoroutine(ReturnToTitleSequence());
        }

        IEnumerator ReturnToTitleSequence()
        {
            if (preparation != null) { StopCoroutine(preparation); preparation = null; }
            CancelPlanning();
            ClearEntrySequence();
            CurrentPhase = Phase.Dissolving;
            courseAudio?.StopClimb();
            courseView.SetPaused(true);
            controls?.SetDimmed(true);

            // Reverse the visible course in the opposite order from entry: the upper
            // holds retire first, then the summit of the rock face lowers to the floor.
            float elapsed = 0;
            const float holdRetireSeconds = 2.4f;
            while (elapsed < holdRetireSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                courseView.SetHoldReveal(1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / holdRetireSeconds)));
                yield return null;
            }
            courseView.SetHoldReveal(0);

            elapsed = 0;
            const float cliffRetireSeconds = 4.2f;
            while (elapsed < cliffRetireSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                courseView.SetCliffReveal(1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / cliffRetireSeconds)));
                yield return null;
            }
            courseView.SetCliffReveal(0);

            // Keep the forest in place until the same centre-out white cover is opaque.
            // Behind it we restore the camera and unload the additive environment.
            elapsed = 0;
            const float coverSeconds = 2.2f;
            while (elapsed < coverSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                courseView.CoverWithEntryVeil(Mathf.Clamp01(elapsed / coverSeconds));
                yield return null;
            }
            courseView.CoverWithEntryVeil(1);
            if (controls != null) { controls.Dispose(); Destroy(controls); controls = null; }
            courseView.Clear(preserveEntryVeil: true);
            yield return null;

            // The actual room is now behind an opaque veil. Open it from the centre just
            // as the climbing environment was opened on entry.
            elapsed = 0;
            const float roomRevealSeconds = 1.15f;
            while (elapsed < roomRevealSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                courseView.RevealThroughEntryVeil(Mathf.Clamp01(elapsed / roomRevealSeconds));
                yield return null;
            }
            courseView.HideEntryVeil();
            courseView.DisposeEntryVeil();
            returnTransition = null;
            CompleteReturnToTitle(environmentAlreadyCleared: true);
        }
        public void ReturnToTitle()
        {
            if (returnTransition != null) { StopCoroutine(returnTransition); returnTransition = null; }
            CompleteReturnToTitle();
        }
        void CompleteReturnToTitle(bool environmentAlreadyCleared = false)
        {
            EnvironmentPresented = false;
            CheckpointTutorialBlocking=false; sessionClockStarted=false; checkpointTutorialResolved=false;
            ClearEntrySequence();
            if (resumePreparation != null) StopCoroutine(resumePreparation);
            resumePreparation = null; resumeReady = false; SystemSuspended = false;
            RestoreRetainedRendering();
            if (preparation != null) StopCoroutine(preparation);
            CancelPlanning();
            courseAudio?.StopClimb();
            preparation = null; if (controls != null) { controls.Dispose(); Destroy(controls); controls = null; }
            if (environmentAlreadyCleared) courseView?.DisposeEntryVeil(); else courseView?.Clear();
            RestoreForestInitialYaw();
            Countdown = 0; CurrentPhase = Phase.Title;
        }
        void CancelPlanning()
        {
            planningCancellation?.Cancel();
            planningCancellation?.Dispose();
            planningCancellation = null;
        }

        void OnDestroy()
        {
            RestoreForestInitialYaw();
            CancelPlanning();
            ClearEntrySequence();
        }
    }
}
#endif
