#if UNITY_EDITOR
using System;
using System.Linq;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using SuperVision.VirtualGloves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Hands;

// Synthetic sensor data, not a device recording. Runs through the production XR adapters.
[InitializeOnLoad]
public static class TrackedInputReplayChecks
{
    const string Key = "DYNO.TrackedInputReplay";
    const string ScenesKey = Key + ".Scenes";
    const string DirectKey = Key + ".Direct";
    [Serializable] sealed class SavedScene { public string path; public bool loaded, active; }
    [Serializable] sealed class SavedScenes { public SavedScene[] scenes; }
    static XRHandSubsystem subsystem;
    static PlaceholderCourseView view;
    static DevelopmentCourseController controller;
    static ExperimentalClimbRun run;
    static ClimbXRInput input;
    static Camera camera;
    static Transform origin;
    static ClimbCourseReplay replay;
    static Pose head;
    static Vector3 initialForest;
    static double started, nextSample, lastSample, interruptionStart;
    static int stage, samples, checks;
    static float interruptedHeight;
    static bool interrupted;
    static GeneratedXRReplay generatedReplay;
    static bool Direct => SessionState.GetBool(DirectKey, false);
    static readonly System.Collections.Generic.HashSet<int> chalkedHolds = new System.Collections.Generic.HashSet<int>();
    static readonly ClimbHandFrame[] expected = new ClimbHandFrame[2];

    static TrackedInputReplayChecks()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick;
    }

    [MenuItem("DYNO/Checks/Legacy 32-Hold XR Hands and Head Replay")]
    public static void RunFromMenu() => StartFromMenu(Run);

    [MenuItem("DYNO/Checks/Direct Game XR Hands and Head Preview")]
    public static void RunDirectFromMenu() => StartFromMenu(RunDirect);

    static void StartFromMenu(Action start)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        SessionState.SetString(ScenesKey, JsonUtility.ToJson(new SavedScenes {
            scenes = EditorSceneManager.GetSceneManagerSetup().Select(s => new SavedScene {
                path = s.path, loaded = s.isLoaded, active = s.isActive
            }).ToArray()
        }));
        start();
    }

    public static void Run()
    {
        SessionState.SetBool(DirectKey, false); Begin();
    }

    public static void RunDirect()
    {
        SessionState.SetBool(DirectKey, true); Begin();
    }

    static void Begin()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Start this replay outside Play Mode.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Key, true);
        stage = samples = checks = 0; interrupted = false; started = interruptionStart = 0;
        chalkedHolds.Clear();
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }

    static void OnPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode)
        {
            DisposeProvider(); EditorApplication.update -= Tick; SessionState.EraseBool(Key);
        }
        if (change == PlayModeStateChange.EnteredEditMode)
        {
            string saved = SessionState.GetString(ScenesKey, ""); SessionState.EraseString(ScenesKey);
            if (!string.IsNullOrEmpty(saved))
            {
                var scenes = JsonUtility.FromJson<SavedScenes>(saved).scenes;
                var setup = scenes.Where(s => !string.IsNullOrEmpty(s.path)).Select(s => new SceneSetup {
                    path = s.path, isLoaded = s.loaded, isActive = s.active
                }).ToArray();
                if (setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying || !SessionState.GetBool(Key, false)) return;
        if (EditorApplication.isPaused)
        {
            // Leave a paused preview still for visual inspection. Ignore the editor
            // pause interval when measuring the harness timeout and sample movement.
            double pausedNow = Time.realtimeSinceStartupAsDouble;
            if (lastSample > 0 && started > 0) started += Math.Max(0, pausedNow - lastSample);
            lastSample = pausedNow;
            return;
        }
        try
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (started == 0) started = now;
            Check(now - started < (Direct ? 240 : 160), "Replay timeout at stage " + stage);
            if (stage == 0) { SetUp(); stage = 1; return; }
            if (stage == 1)
            {
                if (Direct)
                {
                    Check(controller.CurrentPhase != DevelopmentCourseController.Phase.Error, "Direct game preparation failed");
                    if (controller.CurrentPhase != DevelopmentCourseController.Phase.Playing) return;
                    run = view.ClimbRun;
                }
                else view.SetReveal(1);
                if (!view.IsEnvironmentReady || !view.AreHoldVisualsReady || !view.Backdrop.IsBuilt) return;
                input = run.GetComponent<ClimbXRInput>();
                input.SendMessage("Update"); view.Gloves.GetComponent<GloveTrackingSource>().SendMessage("Update");
                initialForest = view.EnvironmentRoot.position;
                LogEnvironment();
                VerifySensorContracts();
                if (Direct) generatedReplay = new GeneratedXRReplay(run, Submit);
                else replay = new ClimbCourseReplay(run, submit: Submit);
                run.SetPaused(false); lastSample = now; nextSample = now; stage = 2;
                Debug.Log("TRACKED_REPLAY_SENSOR_CHECKS_PASSED origin/head/joints/fist/open/loss/missing-joint/before-render");
            }
            if (stage == 4)
            {
                Check(controller.EndReason == 3, "Generated replay finishes by summit landing, not timeout");
                if (controller.CurrentPhase == DevelopmentCourseController.Phase.Results)
                {
                    Debug.Log($"DIRECT_GAME_XR_REPLAY_CHECKS_PASSED seed={run.Layout.Seed} steps={generatedReplay.Steps}/{generatedReplay.RouteLength} samples={samples} chalked={chalkedHolds.Count} height={run.Motor.Height:F3} all-challenges/summit/landing/results/head-motion/stale-recovery");
                    Finish(0);
                }
                return;
            }
            if (stage != 2 || now < nextSample) return;
            for (int h = 0; h < 2; h++)
            {
                int held = run.Motor.Grips.Held(h);
                if (held >= 0 && !chalkedHolds.Contains(held))
                {
                    ChalkGrabRenderingChecks.Verify(run, held, chalkedHolds.Count == 0);
                    chalkedHolds.Add(held);
                }
            }
            // Exercise both common input cadences without changing the application's clock.
            int hz = ((int)(now - started) / 5) % 2 == 0 ? 60 : 90;
            nextSample = now + 1.0 / hz;
            camera.transform.localPosition = head.position + new Vector3(.025f * Mathf.Sin((float)now), .012f * Mathf.Sin((float)now * .7f), 0);
            camera.transform.localRotation = head.rotation * Quaternion.Euler(4 * Mathf.Sin((float)now * .6f), 12 * Mathf.Sin((float)now * .4f), 0);
            Check(CourseHeadSample.Read().valid, "Head samples remain usable");
            if (!interrupted && (Direct ? chalkedHolds.Count >= 2 : replay.Acquired >= 2))
            {
                interrupted = true; interruptionStart = now; interruptedHeight = run.Motor.Height;
                Debug.Log("TRACKED_REPLAY_STALL_BEGIN height=" + interruptedHeight);
            }
            if (interruptionStart > 0)
            {
                double age = now - interruptionStart;
                if (age < .3)
                {
                    if (age > .2)
                    {
                        Check(!view.Gloves.IsVisible(0) && !view.Gloves.IsVisible(1), "Stale joints hide gloves");
                        Check(Mathf.Abs(run.Motor.Height - interruptedHeight) < .01f, "Stale samples cannot generate ascent");
                    }
                    lastSample = now; return;
                }
                if (age < .45)
                {
                    ReplayHandProvider.Tracked[0] = ReplayHandProvider.Tracked[1] = false;
                    subsystem.TryUpdateHands(XRHandSubsystem.UpdateType.Dynamic);
                    Check(!input.Read(0).tracked && !input.Read(1).tracked, "Explicit loss reaches gameplay");
                    lastSample = now; return;
                }
                interruptionStart = 0;
                Debug.Log("TRACKED_REPLAY_STALE_AND_LOSS_PASSED; recovering through normal input");
            }
            int previousSamples = samples;
            if (Direct)
            {
                Check(controller.EndReason == 0 || controller.EndReason == 3, "Generated replay must finish within the game timer");
                generatedReplay.Tick((float)(now - lastSample), now);
            }
            else replay.Tick((float)(now - lastSample), now);
            lastSample = now;
            Check(!run.UsedSimulatedInput && !view.Gloves.UsesSimulatedInput, "Never bypass XR adapters");
            // The trajectory driver may spend one tick resetting a lost grip before
            // publishing its next sample. Recovery starts when fresh joints actually arrive.
            if (samples > previousSamples)
                Check(view.Gloves.IsVisible(0) && view.Gloves.IsVisible(1), "Both tracked gloves render after recovery");
            Check(Vector3.Distance(view.EnvironmentRoot.position, run.MovingRoot.position) < .015f,
                "Scenery follows climbing world rather than head motion");
            if (!run.IsCompleted) return;
            if (Direct)
            {
                Check(generatedReplay.Steps == generatedReplay.RouteLength && run.Motor.Challenge.Complete && run.Summit.Completed,
                    "Generated route completes all challenges and the actual summit landing");
                Check(Mathf.Abs(run.Motor.Height - run.Layout.GoalHeight) < .0001f, "Current generated goal height reached");
                stage = 4; return;
            }
            Check(replay.Acquired == 31 && run.Summit.Completed, "Both hands traverse the full course and summit");
            Check(chalkedHolds.Count == 31, "Every acquired ordinary hold receives chalk through real grip feedback");
            Check(view.EnvironmentRoot.position.y < initialForest.y - .1f, "Scenery descends relative to tracked head");
            Debug.Log($"TRACKED_INPUT_REPLAY_CHECKS_PASSED samples={samples} checks={checks} acquired={replay.Acquired} chalked={chalkedHolds.Count} height={run.Motor.Height:F3} synthetic-XR-joints/head-motion/60-90Hz/stale/loss/recovery/world-alignment");
            Finish(0);
        }
        catch (Exception error) { Debug.LogException(error); Finish(1); }
    }

    static void SetUp()
    {
        subsystem = ReplayHandProvider.Create(); subsystem.Start();
        origin = new GameObject("Synthetic XR origin").transform;
        origin.SetPositionAndRotation(new Vector3(1, .25f, -2), Quaternion.Euler(0, 25, 0));
        camera = new GameObject("Synthetic tracked head").AddComponent<Camera>(); camera.tag = "MainCamera";
        camera.transform.SetParent(origin, false); camera.transform.localPosition = new Vector3(0, 1.4f, 0);
        head = new Pose(camera.transform.localPosition, camera.transform.localRotation);
        camera.gameObject.AddComponent<AudioListener>();
        camera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        if (Direct)
        {
            TitleSceneBuildProcessor.Configure(camera.gameObject.scene);
            controller = UnityEngine.Object.FindFirstObjectByType<DevelopmentCourseController>();
            view = controller.courseView;
            // Same command as the native "바로 게임하러 가기" button. Do not invent a floor:
            // the simulator's no-AR-plane case uses the normal eye-height fallback.
            controller.HandleCommand(1);
            return;
        }
        view = new GameObject("Tracked input replay").AddComponent<PlaceholderCourseView>();
        view.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        view.holdPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        GloveEditorAssets.Configure(view);
        var placement = CourseHeadSample.Read(); placement.hasFloor = true; placement.floorY = origin.position.y;
        view.Prepare(placement); run = view.ClimbRun;
        view.SetReveal(1);
    }

    static void LogEnvironment()
    {
        var terrain = view.EnvironmentRoot.GetComponentInChildren<Terrain>(true);
        var grass = view.EnvironmentRoot.GetComponentInChildren<DYNOCameraGrassInstances>(true);
        string digest;
        using (var bytes = new System.IO.MemoryStream())
        {
            using (var writer = new System.IO.BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
                foreach (var c in grass.clusters) foreach (var m in c.matrices) for (int i = 0; i < 16; i++) writer.Write(m[i]);
            using (var sha = System.Security.Cryptography.SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(bytes.ToArray())).Replace("-", "");
        }
        Debug.Log($"XR_REPLAY_ENVIRONMENT mode={(Direct ? "DirectGenerated" : "Legacy32")} layout={run.Layout.GetType().Name} seed={run.Layout.Seed} holds={run.Count} goal={run.Layout.GoalHeight:F3} eyeToFloor={camera.transform.position.y-view.GroundWorldY:F3} terrain={AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(terrain.terrainData))} terrainY={terrain.transform.position.y:F4} grassClusters={grass.clusters.Length} grassInstances={grass.clusters.Sum(c=>c.matrices.Length)} grassMatrixHash={digest}");
    }

    static void VerifySensorContracts()
    {
        var frame = new ClimbHandFrame { tracked = true, squeezed = true, wrist = new Vector3(-.3f, -.3f, .2f), contact = new Vector3(-.3f, -.22f, .2f) };
        Submit(frame, frame);
        Check(input.Read(0).gripKnown && input.Read(0).squeezed, "Joint geometry produces a fist");
        double stamp = input.Read(0).sourceTime;
        subsystem.TryUpdateHands(XRHandSubsystem.UpdateType.BeforeRender);
        Check(input.Read(0).sourceTime == stamp, "BeforeRender never advances gameplay input");
        frame.squeezed = false; Submit(frame, frame);
        Check(input.Read(0).gripKnown && !input.Read(0).squeezed, "Open fingers release fist classification");
        ReplayHandProvider.Tracked[0] = false; subsystem.TryUpdateHands(XRHandSubsystem.UpdateType.Dynamic);
        Check(!input.Read(0).tracked && input.Read(1).tracked && !view.Gloves.IsVisible(0) && view.Gloves.IsVisible(1), "Hands lose tracking independently");
        ReplayHandProvider.Tracked[0] = true; ReplayHandProvider.MissingJoint = XRHandJointID.MiddleDistal.ToIndex();
        subsystem.TryUpdateHands(XRHandSubsystem.UpdateType.Dynamic);
        Check(!input.Read(0).tracked && !view.Gloves.IsVisible(0), "Missing contact joint cannot grab or render");
        ReplayHandProvider.MissingJoint = -1;
        var before = view.EnvironmentRoot.position;
        camera.transform.localPosition += new Vector3(.2f, .1f, -.15f); camera.transform.localRotation = Quaternion.Euler(15, 40, 0);
        Submit(frame, frame);
        Check(view.EnvironmentRoot.position == before && run.Motor.Height == 0, "Head-only motion cannot move scenery or climb");
        camera.transform.SetLocalPositionAndRotation(head.position, head.rotation);
    }

    static void Submit(ClimbHandFrame left, ClimbHandFrame right)
    {
        expected[0] = left; expected[1] = right;
        for (int h = 0; h < 2; h++)
        {
            var frame = expected[h]; ReplayHandProvider.Tracked[h] = frame.tracked;
            // Synthetic articulated skeleton in tracking-origin space. Contact and wrist
            // match the replay trajectory; intermediate joints are approximate, not measured.
            for (int j = 0; j < ReplayHandProvider.Poses[h].Length; j++)
            {
                var id = XRHandJointIDUtility.FromIndex(j);
                Vector3 offset = JointOffset(id, h, frame.squeezed);
                Vector3 game = frame.wrist + offset;
                if (id == XRHandJointID.MiddleDistal) game = frame.contact;
                ReplayHandProvider.Poses[h][j] = new Pose(origin.InverseTransformPoint(run.transform.TransformPoint(game)),
                    Quaternion.Inverse(origin.rotation) * run.transform.rotation);
            }
        }
        subsystem.TryUpdateHands(XRHandSubsystem.UpdateType.Dynamic);
        for (int h = 0; h < 2; h++)
        {
            var actual = input.Read(h);
            Check(actual.tracked && Vector3.Distance(actual.wrist, expected[h].wrist) < .00001f &&
                Vector3.Distance(actual.contact, expected[h].contact) < .00001f, "Origin-to-game wrist/contact conversion");
        }
        subsystem.TryUpdateHands(XRHandSubsystem.UpdateType.BeforeRender);
        samples++;
    }

    static Vector3 JointOffset(XRHandJointID id, int hand, bool fist)
    {
        if (id == XRHandJointID.Wrist) return Vector3.zero;
        if (id == XRHandJointID.Palm) return Vector3.up * .04f;
        string name = id.ToString();
        float spread = name.StartsWith("Thumb") ? -.04f : name.StartsWith("Index") ? -.022f : name.StartsWith("Ring") ? .018f : name.StartsWith("Little") ? .034f : 0;
        float length = name.EndsWith("Metacarpal") ? .035f : name.EndsWith("Proximal") ? .08f : name.EndsWith("Intermediate") ? .1f : name.EndsWith("Distal") ? .12f : .15f;
        if (fist && (name.EndsWith("Tip") || name.EndsWith("Distal"))) length = .06f;
        return new Vector3(spread * (hand == 0 ? 1 : -1), length, 0);
    }

    static void Check(bool pass, string message) { if (!pass) throw new Exception(message); checks++; }
    static void DisposeProvider() { if (subsystem != null) { subsystem.Stop(); subsystem.Destroy(); subsystem = null; } }
    static void Finish(int code)
    {
        SessionState.EraseBool(Key); EditorApplication.update -= Tick; DisposeProvider();
        if (Application.isBatchMode) EditorApplication.Exit(code);
        else EditorApplication.isPlaying = false;
    }
}
#endif
