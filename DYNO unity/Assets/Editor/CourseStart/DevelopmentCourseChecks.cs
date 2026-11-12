using System;
using System.Diagnostics;
using System.IO;
using SuperVision.CourseStart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

[InitializeOnLoad]
public static class DevelopmentCourseChecks
{
    const string Key = "DYNO.DevelopmentCourseChecks";
    static DevelopmentCourseController controller;
    static Stopwatch timeout, countdown;
    static int stage;
    static ClimbCourseReplay replay;
    static double replayTime;
    static float frozenHeight, frozenTime;
    static Vector3 backgroundPosition;
    static bool pauseChecked;
    static bool summitPauseChecked;
    static Vector3 frozenSummitOffset;
    static float frozenSummitTravel;
    static Vector3 frozenMapPosition;
    static Quaternion originalHeadRotation;
    static int geometrySeeds;
    static bool titleAcknowledged;
    static int titleRequestFrame;
    static GameObject removedCourse;
    static UnityEngine.Object[] removedPresentation;
    static SuperVision.ExperimentalClimb.ExperimentalClimbRun removedRun;
    static DevelopmentCourseChecks() { if (SessionState.GetBool(Key, false)) Attach(); }
    static void Attach() { stage = 0; timeout = Stopwatch.StartNew(); EditorApplication.update += Tick; }
    public static void Run()
    {
        Environment.SetEnvironmentVariable("DYNO_PERSONALIZED","0");
        MountainMapChecks.Verify();
        SummitTopOutChecks.Verify();
        SeededClimbLayoutChecks.Verify();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Test camera").AddComponent<Camera>();
        camera.tag = "MainCamera"; camera.backgroundColor = Color.magenta;
        camera.gameObject.AddComponent<AudioListener>();
        camera.transform.SetPositionAndRotation(new Vector3(1, 1.4f, -2), Quaternion.Euler(0, 25, 0));
        var root = new GameObject("Development flow test");
        var view = root.AddComponent<PlaceholderCourseView>();
        view.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        view.holdPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        GloveEditorAssets.Configure(view);
        var controller = root.AddComponent<DevelopmentCourseController>();
        controller.courseView = view;
        controller.LegacyCourseForChecks = true;
        SessionState.SetBool(Key, true); Attach(); EditorApplication.isPlaying = true;
    }
    static void Tick()
    {
        try
        {
            if (timeout.Elapsed.TotalSeconds > 240) throw new Exception("Timeout at stage " + stage + " hold=" + replay?.Target);
            if (!EditorApplication.isPlaying) return;
            if (stage == 0)
            {
                controller = UnityEngine.Object.FindFirstObjectByType<DevelopmentCourseController>();
                if (controller == null) return;
                controller.Begin(); stage = 1;
            }
            else if (stage == 1 && controller.CurrentPhase == DevelopmentCourseController.Phase.Error)
            {
                Check(!controller.courseView.IsPrepared, "Missing data must not generate a course");
                controller.ReturnToTitle();
                string repo = Directory.GetParent(Application.dataPath).Parent.FullName;
                controller.syntheticInput = new TextAsset(File.ReadAllText(Path.Combine(repo, "Docs/ReachWorkspaceExamples/partial/workspace.json")));
                controller.courseView.PersonalizedWorkspaceJSON="{stale-personalized-json}";
                controller.Begin();
                // A late native setting must not turn this already-started direct run
                // into a personalized session midway through preparation (#115).
                Environment.SetEnvironmentVariable("DYNO_PERSONALIZED","1");stage = 6;
            }
            else if (stage == 6 && controller.CurrentPhase == DevelopmentCourseController.Phase.Countdown)
            {
                Check(controller.courseView.ClimbRun.Layout is SuperVision.ExperimentalClimb.SeededClimbLayout,
                    "Direct run ignores partial fixture/stale JSON and retains its captured mode after a setting change");
                Check(controller.courseView.ClimbRun.VisualsFitted && controller.courseView.Backdrop.IsBuilt,
                    "Hold fitting completes before the cliff can finish preparation");
                Check(controller.courseView.Backdrop.Opacity==0 && !controller.courseView.Backdrop.IsVisible,
                    "Completed direct preparation retains the transparent start");
                Environment.SetEnvironmentVariable("DYNO_PERSONALIZED","0");
                controller.ReturnToTitle();
                string repo = Directory.GetParent(Application.dataPath).Parent.FullName;
                controller.syntheticInput = new TextAsset(File.ReadAllText(Path.Combine(repo, "Docs/ReachWorkspaceExamples/bilateral/workspace.json")));
                controller.Begin(); controller.Begin(); stage = 2;
            }
            else if (stage == 2 && controller.CurrentPhase == DevelopmentCourseController.Phase.Countdown)
            {
                Check(Camera.main.backgroundColor == Color.black && controller.Countdown == 3 && controller.courseView.IsPrepared && controller.courseView.RevealProgress == 1, "Preparation before countdown");
                Check(controller.courseView.ClimbRun != null && controller.courseView.ClimbRun.Count == 32 && controller.courseView.ClimbRun.IsPaused, "Team holds registered and paused during countdown");
                for (int i = 0; i < 32; i++) {
                    var hold = controller.courseView.ClimbRun.Holds[i];
                    Check(hold != null && hold.HoldId == $"Climb_{controller.courseView.courseSeed}_{i + 1:00}" && hold.RequiredHand == SuperVision.Climbing.HoldHand.Either, "Hold ID and unrestricted hands");
                }
                VirtualGloveChecks.Verify(controller.courseView);
                ChalkFeedbackChecks.Verify(controller.courseView.ClimbRun);
                controller.ReturnToTitle(); stage = 3;
            }
            else if (stage == 3)
            {
                Check(Camera.main.backgroundColor == Color.magenta && controller.CurrentPhase == DevelopmentCourseController.Phase.Title && !controller.courseView.IsPrepared, "Cancel/reset");
                Check(UnityEngine.Object.FindObjectsByType<SuperVision.VirtualGloves.VirtualGloveRig>(FindObjectsSortMode.None).Length == 0, "Title disposes gloves");
                Check(!controller.GetComponent<SuperVision.MountainMinimap.MountainMapPublisher>().Progress.valid, "Title clears minimap progress");
                // Same result-button command as the device. It must not read the bilateral fixture.
                controller.syntheticInput = null;
                controller.HandleCommand(9); stage = 4;
            }
            else if (stage == 4 && controller.CurrentPhase == DevelopmentCourseController.Phase.Countdown)
            { Check(UnityEngine.Object.FindObjectsByType<SuperVision.VirtualGloves.VirtualGloveRig>(FindObjectsSortMode.None).Length == 2, "Restart recreates exactly two gloves"); countdown = Stopwatch.StartNew(); stage = 5; }
            else if (stage == 5 && controller.CurrentPhase == DevelopmentCourseController.Phase.Playing)
            {
                Check(countdown.Elapsed.TotalSeconds >= 3.5 && countdown.Elapsed.TotalSeconds < 6, "Realtime countdown");
                Check(GameObject.Find("Countdown") == null, "Countdown disappears after start");
                Check(GameObject.Find("Pause button") == null, "Unity pause fixture removed");
                Check(controller.courseView.ClimbRun.enabled && controller.courseView.ClimbRun.Motor != null, "Experimental course has a hand follower");
                for (int i = 0; i < 32; i++)
                    Check(controller.courseView.ClimbRun.Holds[i].GetComponentInChildren<Renderer>() != null, "Team hold model rendered");
                var backdrop = controller.courseView.Backdrop;
                Check(backdrop.Opacity==0 && !backdrop.IsVisible,"New/restarted game starts transparent before menu changes");
                Check(backdrop.IsBuilt && backdrop.SurfaceMesh.vertexCount > 0, "Cliff generated after hold fitting");
                CheckCliff(backdrop);
                CheckFloorReference();
                backgroundPosition=controller.courseView.EnvironmentRoot.position;
                Check(controller.courseView.EnvironmentRoot.parent!=backdrop.transform.parent,"Distant scenery is separate from moving cliff");
                foreach(var hold in controller.courseView.ClimbRun.Holds) {
                    var contact=hold.GetComponent<SuperVision.ExperimentalClimb.OrientedHoldContact>();
                    Check(contact!=null,"Each rotated hold has a fitted contact region");
                    var p=contact.LocalBounds.center;p.x=contact.LocalBounds.max.x+.2f;
                    float expected=.2f*hold.transform.lossyScale.x;
                    Check(Mathf.Abs(contact.Distance(hold.transform.TransformPoint(p))-expected)<.0001f,"Distance follows the rotated local box");
                }
                float height = controller.courseView.ClimbRun.Motor.Height;
                backdrop.SetOpacity(.5f,true);
                Check(backdrop.IsVisible && backdrop.OutlineOpacity>0,"Half opacity retains silhouette");
                backdrop.SetVisible(false);
                Check(!backdrop.IsVisible && backdrop.OutlineOpacity>0 && controller.courseView.ClimbRun.Holds[31].gameObject.activeInHierarchy, "Zero opacity retains outlines and holds");
                Check(controller.courseView.ClimbRun.Motor.Height==height,"Appearance does not move gameplay");
                backdrop.SetVisible(true);
                Check(backdrop.OutlineOpacity==0,"Full cliff hides outlines");
                Check(backdrop.SummitHeight>=controller.courseView.ClimbRun.MinimumSummitHeight,"Summit clears actual normal hold contact bounds by 30cm");
                VirtualGloveChecks.VerifyMenuTransitions(controller);
                controller.Pause();
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Paused && controller.courseView.ClimbRun.IsPaused, "Pause state");
                controller.Resume();
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Playing && !controller.courseView.ClimbRun.IsPaused, "Resume state");
                Debug.Log("DEVELOPMENT_COUNTDOWN_CHECK_PASSED seconds=" + countdown.Elapsed.TotalSeconds.ToString("F2"));
                replay = new ClimbCourseReplay(controller.courseView.ClimbRun);
                replayTime = Time.realtimeSinceStartupAsDouble; stage = 7;
            }
            else if (stage == 7)
            {
                if (!pauseChecked && controller.courseView.ClimbRun.Motor.Height > .10f)
                {
                    var activeRun = controller.courseView.ClimbRun;
                    int ownerBeforeRepeat = activeRun.Motor.Owner;
                    int heldBeforeRepeat = activeRun.Motor.Grips.Held(ownerBeforeRepeat);
                    activeRun.SetPaused(false);
                    Check(activeRun.Motor.Owner == ownerBeforeRepeat && activeRun.Motor.Grips.Held(ownerBeforeRepeat) == heldBeforeRepeat,
                        "Repeated playing state does not reset active grip");
                    pauseChecked = true;
                    var map = controller.GetComponent<SuperVision.MountainMinimap.MountainMapPublisher>().MapRoot;
                    Check(map != null && map.parent == null, "Minimap independent of head and moving cliff");
                    frozenMapPosition = map.position; originalHeadRotation = Camera.main.transform.rotation;
                    Camera.main.transform.rotation *= Quaternion.Euler(0, 30, 0);
                    frozenHeight = controller.courseView.ClimbRun.Motor.Height; frozenTime = controller.RemainingSeconds;
                    controller.HandleCommand(4); controller.AdvanceSession(10);
                    Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Paused, "Pause command accepted");
                    controller.courseView.ClimbRun.SetSimulatedHands(new SuperVision.ExperimentalClimb.ClimbHandFrame {
                        tracked = true, wrist = Vector3.one * 5, contact = Vector3.one * 5,
                        sourceTime = Time.realtimeSinceStartupAsDouble }, default);
                    replayTime = Time.realtimeSinceStartupAsDouble; stage = 8; return;
                }
                CheckFloorReference();
                var minimap = controller.GetComponent<SuperVision.MountainMinimap.MountainMapPublisher>();
                Check(minimap.Progress.valid && Mathf.Abs(minimap.Progress.fraction - controller.courseView.ClimbRun.ProgressFraction) < .02f,
                    "Minimap observes actual motor progress");
                double now = Time.realtimeSinceStartupAsDouble;
                replay.Tick((float)(now - replayTime), now); replayTime = now;
                var run = controller.courseView.ClimbRun;
                Check(controller.CurrentPhase != DevelopmentCourseController.Phase.Paused, "Replay must not lose tracking");
                if (!summitPauseChecked && run.Summit != null && run.Summit.Travel > .3f)
                {
                    summitPauseChecked = true;
                    frozenSummitOffset = run.Summit.Offset; frozenSummitTravel = run.Summit.Travel;
                    frozenTime = controller.RemainingSeconds;
                    controller.Pause(); controller.AdvanceSession(10);
                    replayTime = now; stage = 17; return;
                }
                if (!run.IsCompleted) { Check(controller.EndReason!=3,"No success before landing"); return; }
                Check(run.Summit.Completed && run.Summit.Offset.z<-.5f,"Forward landing precedes completion");
                Check(replay.Acquired == 31, "Traverse a starting hold and all thirty climbing holds");
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Ending && controller.EndReason == 3 && controller.SimulatedEnd, "Full course enters ending with replay provenance");
                Check(Mathf.Abs(run.Motor.Height - run.Layout.GoalHeight) < .0001f, "Generated goal height reached");
                Check(Mathf.Abs(run.Holds[31].transform.localPosition.y - run.Motor.Height - run.Layout[0].position.y) < .0001f,
                    "Final hold pulled to initial row with translated/rotated game frame");
                Check(Vector3.Distance(controller.courseView.EnvironmentRoot.position,run.MovingRoot.position)<.015f,
                    "Forest and cliff share locomotion instead of the forest riding up with the player");
                Check(controller.courseView.EnvironmentRoot.position.y < backgroundPosition.y - .1f,
                    "Forest recedes below the tracked camera during ascent");
                Check(controller.courseView.Backdrop.transform.parent == run.Holds[0].transform.parent,"Cliff shares moving hold frame");
                foreach(var mount in controller.courseView.Backdrop.Mounts)
                    Check(Mathf.Abs(controller.courseView.Backdrop.DepthAt(mount.x,mount.y)-mount.z)<.0001f,"Mounts preserved after full ascent");
                Debug.Log($"DEVELOPMENT_COURSE_CHECKS_PASSED holds={run.Count} acquired={replay.Acquired} goal={run.Motor.Height:F3}");
                stage = 13;
            }
            else if (stage == 17)
            {
                var run = controller.courseView.ClimbRun;
                CheckFloorReference();
                Check(run.IsPaused && run.Summit.Offset == frozenSummitOffset && run.Summit.Travel == frozenSummitTravel,
                    "Pause freezes automatic ascent/landing");
                Check(controller.RemainingSeconds == frozenTime && controller.EndReason != 3 && run.ProgressFraction < 1,
                    "Paused landing cannot finish or consume session time");
                if (Time.realtimeSinceStartupAsDouble - replayTime < .5) return;
                controller.Resume(); replayTime = Time.realtimeSinceStartupAsDouble; stage = 7;
                Debug.Log("SUMMIT_PAUSE_RESUME_CHECK_PASSED");
            }
            else if (stage == 8)
            {
                CheckFloorReference();
                Check(controller.RemainingSeconds == frozenTime && controller.courseView.ClimbRun.Motor.Height == frozenHeight,
                    "Pause freezes both clock and climbing while input changes");
                Check(Mathf.Abs(controller.GetComponent<SuperVision.MountainMinimap.MountainMapPublisher>().Progress.height - frozenHeight*.9f) < .0001f, "Paused minimap stays fixed");
                Check(Vector3.Distance(controller.GetComponent<SuperVision.MountainMinimap.MountainMapPublisher>().MapRoot.position, frozenMapPosition) < .00001f, "Head rotation does not move mountain");
                if (Time.realtimeSinceStartupAsDouble - replayTime < .5) return;
                Camera.main.transform.rotation = originalHeadRotation;
                controller.HandleCommand(3);
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Playing, "Resume command accepted");
                controller.HandleCommand(6);
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Playing, "Restart ignored during playing");
                controller.courseView.ClimbRun.SetSimulatedHands(default, default);
                replayTime = Time.realtimeSinceStartupAsDouble; stage = 9;
            }
            else if (stage == 9)
            {
                Check(controller.courseView.ClimbRun.Motor.Height == frozenHeight, "Resume cannot reward stale paused input");
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Playing && !controller.courseView.ClimbRun.IsPaused,
                    "Missing both hands must not automatically pause the game");
                if (Time.realtimeSinceStartupAsDouble - replayTime < 1.5) return;
                Check(controller.RemainingSeconds < frozenTime - 1, "Clock continues while hands are missing");
                controller.HandleCommand(4); controller.HandleCommand(6); stage = 10;
            }
            else if ((stage == 10 || stage == 11 || stage == 12 || stage == 14) && controller.CurrentPhase == DevelopmentCourseController.Phase.Playing)
            {
                var run = controller.courseView.ClimbRun;
                CheckFloorReference();
                Check(controller.RemainingSeconds > 179 && run.Motor.Height == 0 && run.UsedHoldCount == 0 && !run.UsedSimulatedInput,
                    "Restart resets time, height, used holds and simulated input: " +
                    $"time={controller.RemainingSeconds}, height={run.Motor.Height}, used={run.UsedHoldCount}, simulated={run.UsedSimulatedInput}");
                if (stage == 10)
                {
                    controller.HandleCommand(4); controller.HandleCommand(5);
                    Check(controller.EndReason == 1 && controller.CurrentPhase == DevelopmentCourseController.Phase.Ending, "Quit from pause");
                    controller.EndSession(3);
                    Check(controller.EndReason == 1, "First terminal reason is preserved");
                    controller.AdvanceSession(1.3f);
                    Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Results, "Quit results");
                    controller.HandleCommand(6); stage = 11;
                }
                else if (stage == 11)
                {
                    controller.AdvanceSession(181);
                    Check(controller.RemainingSeconds == 0 && controller.EndReason == 2 && run.IsPaused, "Timeout stops climbing");
                    controller.AdvanceSession(1.3f);
                    Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Results, "Timeout results");
                    controller.HandleCommand(6); stage = 12;
                }
                else if (stage == 12)
                {
                    replay = new ClimbCourseReplay(run); replayTime = Time.realtimeSinceStartupAsDouble; stage = 7;
                }
                else
                {
                    controller.EndSession(1); controller.AdvanceSession(1.3f);
                    Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Results, "Return request starts from results");
                    removedRun = run; removedCourse = run.gameObject;
                    removedPresentation = new UnityEngine.Object[] {
                        controller.courseView.Backdrop, controller.courseView.Gloves, controller.courseView.EnvironmentRoot
                    };
                    Check(Array.TrueForAll(removedPresentation, item => item != null), "Cliff, gloves and environment exist before return");
                    titleRequestFrame = Time.frameCount;
                    controller.RequestReturnToTitle(() => {
                        Check(Time.frameCount > titleRequestFrame && removedCourse == null && removedRun == null,
                            "Ack waits for content and ClimbRun deferred destruction");
                        Check(Array.TrueForAll(removedPresentation, item => item == null),
                            "Ack waits for cliff, gloves and environment destruction");
                        titleAcknowledged = true;
                    });
                    Check(!titleAcknowledged && removedCourse != null && removedRun != null,
                        "Return request cannot acknowledge synchronously");
                    stage = 15;
                }
            }
            else if (stage == 15 && titleAcknowledged)
            {
                Check(controller.CurrentPhase == DevelopmentCourseController.Phase.Title && !controller.courseView.IsPrepared,
                    "Acknowledged title command clears course after repeated restart");
                Debug.Log("CLIMB_TITLE_ACK_CHECK_PASSED content/ClimbRun/deferred-destroy");
                Debug.Log("CLIMB_UI_INTEGRATION_CHECKS_PASSED pause/resume/restart/quit/timeout/full-course/results/title");
                controller.courseView.courseSeed = 1; controller.Begin(); stage = 16;
            }
            else if (stage == 16 && controller.courseView.Backdrop != null && controller.courseView.Backdrop.IsBuilt)
            {
                CheckCliff(controller.courseView.Backdrop);
                CheckFloorReference();
                controller.ReturnToTitle();
                if(++geometrySeeds==10) { Debug.Log("CLIFF_GEOMETRY_CHECKS_PASSED seeds=10 actual-mesh-mounts/grouped-facets/summit/world-aligned-scenery");Finish(0); }
                else { controller.courseView.courseSeed=geometrySeeds+1;controller.Begin(); }
            }
            else if (stage == 13 && controller.CurrentPhase == DevelopmentCourseController.Phase.Results)
            {
                Check(controller.courseView.ClimbRun.UsedHoldCount == 31 && controller.courseView.ClimbRun.Count == 32,
                    "Results report distinct pulled holds, not dwell completions");
                controller.HandleCommand(6); stage = 14;
            }
        }
        catch (Exception error) { Debug.LogException(error); Finish(1); }
    }
    static void CheckFloorReference()
    {
        var backdrop=controller.courseView.Backdrop;var run=controller.courseView.ClimbRun;
        Check(backdrop.SummitHeight>=run.MinimumSummitHeight-.0001f,"Natural cliff preserves the latest summit hold clearance");
        Check(backdrop.BaseRim!=null && backdrop.BaseRim.Length>=2,"Cliff exposes its lower rim for authored environment anchoring");
        float expectedBase=run.Layout.Bounds.min.y-controller.courseView.cliffStyle.bottomMargin;
        Check(Mathf.Abs(backdrop.FloorReference.y-expectedBase)<.0001f,"Floor reference is the actual lowest cliff edge, not an eye-height estimate");
        Check(Mathf.Abs(controller.courseView.CoursePose.position.y+backdrop.FloorReference.y-controller.courseView.GroundWorldY)<.0001f,"Cliff base and captured ground share one world height");
    }
    static void CheckCliff(SuperVision.ExperimentalClimb.ClimbBackdropView cliff)
    {
        var vertices=cliff.SurfaceMesh.vertices;
        bool cap=false;
        for(int i=0;i<vertices.Length;i+=3) {
            var a=vertices[i];var b=vertices[i+1];var c=vertices[i+2];
            float area=Vector3.Cross(b-a,c-a).magnitude;
            Check(!float.IsNaN(area) && !float.IsInfinity(area) && area>.000001f,"Cliff triangles must not degenerate");
            if(Mathf.Abs(a.y-cliff.SummitHeight)<.0001f && Mathf.Abs(b.y-a.y)<.0001f && Mathf.Abs(c.y-a.y)<.0001f) cap=true;
        }
        Check(cap,"Horizontal summit triangles exist");
        // Every geometric edge is shared by two triangles, including the cap/side junction.
        var edges=new System.Collections.Generic.Dictionary<(Vector3,Vector3),int>();
        void Edge(Vector3 a,Vector3 b) {
            int compare=a.x.CompareTo(b.x);if(compare==0)compare=a.y.CompareTo(b.y);if(compare==0)compare=a.z.CompareTo(b.z);
            var key=compare<0?(a,b):(b,a);edges.TryGetValue(key,out int count);edges[key]=count+1;
        }
        for(int i=0;i<vertices.Length;i+=3) {
            Edge(vertices[i],vertices[i+1]);Edge(vertices[i+1],vertices[i+2]);Edge(vertices[i+2],vertices[i]);
            if(Mathf.Abs(vertices[i].y-cliff.SummitHeight)<.0001f && Mathf.Abs(vertices[i+1].y-cliff.SummitHeight)<.0001f && Mathf.Abs(vertices[i+2].y-cliff.SummitHeight)<.0001f)
                Check(Vector3.Cross(vertices[i+1]-vertices[i],vertices[i+2]-vertices[i]).y>0,"Summit faces upwards");
        }
        foreach(var pair in edges)Check(pair.Value==2,"Cliff is closed without cap or side cracks");
        int silhouettes=0;
        foreach(var line in cliff.GetComponentsInChildren<LineRenderer>()) if(line.name=="Cliff silhouette") {
            silhouettes++;float min=float.PositiveInfinity,max=float.NegativeInfinity;
            for(int i=0;i<line.positionCount;i++) {float x=line.GetPosition(i).x;min=Mathf.Min(min,x);max=Mathf.Max(max,x);}
            for(int i=1;i<line.positionCount;i++) {
                var a=line.GetPosition(i-1);var b=line.GetPosition(i);float rise=b.y-a.y;
                Check(rise>0 && !float.IsNaN(b.z) && !float.IsInfinity(b.z) && b.z<=cliff.FrontDepth,
                    "Broken rock contour advances upwards within the solid depth");
            }
            Check(max-min>.08f,"Side silhouette varies with height");
        }
        Check(silhouettes==2,"Two continuous side contours, no rear wire cage");

        var run=controller.courseView.ClimbRun;
        for(int h=0;h<run.Count;h++)foreach(float dx in new[]{-.95f,0,.95f})foreach(float dy in new[]{-.95f,0,.95f}) {
            var contact=run.Holds[h].GetComponent<SuperVision.ExperimentalClimb.OrientedHoldContact>();
            var bounds=contact.LocalBounds;var local=bounds.center;
            local.x+=dx*bounds.extents.x;local.y+=dy*bounds.extents.y;local.z=bounds.max.z;
            // Probe the actual fitted back face, not a fixed 9cm height that can
            // extend outside a short model's footprint. Project out the mount overlap.
            var mount=cliff.transform.InverseTransformPoint(contact.transform.TransformPoint(local));
            var facet=run.Layout.FacetFor(h);mount.z=facet.Depth(mount.x,mount.y);
            bool onMesh=false;
            for(int i=0;i<vertices.Length;i+=3) {
                var a=vertices[i];var b=vertices[i+1];var c=vertices[i+2];
                float det=(b.y-c.y)*(a.x-c.x)+(c.x-b.x)*(a.y-c.y);
                if(Mathf.Abs(det)<.00000001f)continue;
                float u=((b.y-c.y)*(mount.x-c.x)+(c.x-b.x)*(mount.y-c.y))/det;
                float v=((c.y-a.y)*(mount.x-c.x)+(a.x-c.x)*(mount.y-c.y))/det;
                float w=1-u-v;
                if(u>=-.0001f && v>=-.0001f && w>=-.0001f && Mathf.Abs(u*a.z+v*b.z+w*c.z-mount.z)<.0001f &&
                    Vector3.Dot(Vector3.Cross(b-a,c-a).normalized,-facet.Inward)>.999f){onMesh=true;break;}
            }
            Check(onMesh,"Actual fitted back footprint/normal lies on cliff triangle hold="+h+" point="+mount.ToString("F6"));
        }
    }
    static void Check(bool condition, string reason) { if (!condition) throw new Exception(reason); }
    static void Finish(int code) { SessionState.EraseBool(Key); EditorApplication.update -= Tick; EditorApplication.Exit(code); }
}
