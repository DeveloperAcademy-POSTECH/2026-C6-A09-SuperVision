using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;
using SuperVision.ExperimentalClimb;
using SuperVision.VirtualGloves;
using UnityEngine.XR.Hands;

[InitializeOnLoad]
public static class FloatingDemoChecks
{
    const string Key = "DYNO.FloatingDemo.Check";
    static DevelopmentCourseController controller;
    static FloatingEnvironmentChecks environmentChecks;
    static ClimbCourseReplay replay,mainReplay,upperReplay,stoneReplay;
    static bool secondRest,mainJump,restoredIsland,sawCheckpointTouch;
    static int approachPhase;
    static double approachAt;
    static bool ApproachRegression(ExperimentalClimbRun run,double now)
    {
        if(approachPhase>=5)return false;
        if(approachAt==0)approachAt=now;
        var hold=run.Holds[3];
        var bounds=hold.GetComponent<OrientedHoldContact>().LocalBounds;
        var p=bounds.center;p.z=bounds.min.z;
        var point=run.transform.InverseTransformPoint(hold.transform.TransformPoint(p))-Vector3.forward*.09f;
        var near=Frame(point,now);
        run.SetSimulatedHands(approachPhase==2?near:default,
            approachPhase==1||approachPhase==2||approachPhase==3?near:default);
        if(now-approachAt<.65)return true;
        float want=approachPhase==2?1:approachPhase==1||approachPhase==3?.3f:.6f;
        var feedback=hold.GetComponent<SuperVision.Climbing.HoldFeedbackController>();
        if(Mathf.Abs(feedback.ApproachScale-want)>.015f)
            throw new Exception($"Approach size phase {approachPhase}, {feedback.ApproachScale}, wanted {want}");
        if(run.Motor.Grips.Held(0)>=0 || run.Motor.Grips.Held(1)>=0)
            throw new Exception("Proximity feedback acquired a distant hold");
        approachAt=now;approachPhase++;
        if(approachPhase==5)Debug.Log("COLOUR_APPROACH_PASS idle60 wrong30 both100 release60 fixed contacts");
        return true;
    }
    static int brushPhase;
    static double brushAt;
    static bool brushPassed;
    static bool BrushRegression(ExperimentalClimbRun run,double now)
    {
        if(brushPassed || (brushPhase==0 && !run.Motor.Completed))return false;
        if(brushAt==0)brushAt=now;
        var left=default(ClimbHandFrame);var right=default(ClimbHandFrame);
        var normal=run.Holds[run.Count-1];
        var contact=normal.GetComponent<OrientedHoldContact>();
        var ordinary=run.transform.InverseTransformPoint(normal.transform.TransformPoint(contact.LocalBounds.center));
        if(brushPhase==0 || brushPhase==2) {
            left=Frame(run.transform.InverseTransformPoint(run.Wall.SummitHold.FrontPoint(.2f)),now);
            if(brushPhase==2)right=Frame(run.transform.InverseTransformPoint(run.Wall.SummitHold.FrontPoint(.8f)),now);
        }
        else if(brushPhase==1 || brushPhase==4)left=Frame(ordinary,now);
        run.SetSimulatedHands(left,right);
        if(now-brushAt<.65)return true;
        if(brushPhase==0 && (run.AvailableSummit.Grips.Held(0)<0 || run.Summit!=null))
            throw new Exception("Single summit brush took ordinary hold ownership");
        if((brushPhase==1 || brushPhase==4) && (run.Summit!=null || run.Motor.Grips.Held(0)!=run.Count-1))
            throw new Exception("Cannot regrab ordinary final hold after summit contact");
        if(brushPhase==2 && run.Summit==null)throw new Exception("Two-hand summit entry failed");
        if(brushPhase==3 && run.Summit!=null)throw new Exception("Released summit did not return ownership");
        brushAt=now;brushPhase++;
        if(brushPhase==5) {brushPassed=true;Debug.Log("SUMMIT_BRUSH_REGRAB_PASS single brush, both release, goal-height regrab");}
        return true;
    }
    static float mainStroke, mainLaunchHeight;
    static int mainRetries;
    static int command = 12;
    static bool PersonalizedCommand => command == 1 || command == 9 || command == 10;
    static int jumps;
    static bool flying;
    static float stroke, peak, launchPull;
    static bool sawSettle, sawTutorialTouch, sawSummitTouch;
    static double restAt, pullAt;
    static int checkpointReadyID;
    static double checkpointReadyAt;
    static int testedKnot = -1;
    static bool returned, returnedSky, sawFade, sawGroundDrop;
    static float frozenTime, ropeStartTime;
    static bool heardRamp, heardFull;
    static double deadline, previous, diagnostic;
    static AudioSource ClipSource(string clip)
    {
        foreach(var source in controller.GetComponents<AudioSource>())
            if(source.clip != null && source.clip.name == clip) return source;
        return null;
    }
    static FloatingDemoChecks()
    {
        if (SessionState.GetBool(Key,false)) EditorApplication.update += Tick;
    }
    public static void RunPersonalized()
    {
        SessionState.SetBool("DYNO.Floating.PersonalizedReplay", true);
        Run();
    }

    public static void Run()
    {
        Application.logMessageReceived += (message,trace,type) => {
            if(type==LogType.Exception && Application.isPlaying && !trace.Contains("UnityEditor.Search"))
                EditorApplication.Exit(1);
        };
        UnityEditor.Build.Profile.BuildProfile.SetActiveBuildProfile(null);
        EditorBuildSettings.scenes=ForestEnvironmentSceneSetup.MainAndForestScenes;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var camera = new GameObject("Replay camera").AddComponent<Camera>();
        camera.gameObject.AddComponent<AudioListener>();
        camera.tag = "MainCamera";
        camera.transform.SetPositionAndRotation(new Vector3(1, 1.4f, -2), Quaternion.Euler(0, 25, 0));
        camera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        var root = new GameObject("Demo");
        var view = root.AddComponent<PlaceholderCourseView>();
        view.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
        view.holdPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
        GloveEditorAssets.Configure(view);
        root.AddComponent<DevelopmentCourseController>().courseView = view;
        SessionState.SetBool(Key,true);
        EditorApplication.isPlaying = true;
    }
    static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (controller == null)
            {
                controller = UnityEngine.Object.FindFirstObjectByType<DevelopmentCourseController>();
                if (controller == null) return;
                if (SessionState.GetBool("DYNO.Floating.PersonalizedReplay", false))
                {
                    command = 1;
                    if (int.TryParse(Environment.GetEnvironmentVariable("DYNO_FLOATING_CHECK_COMMAND"), out int requested) && (requested == 9 || requested == 10)) command = requested;
                    SessionState.EraseBool("DYNO.Floating.PersonalizedReplay");
                }
                controller.HandleCommand(command);
                var workspace = Environment.GetEnvironmentVariable("DYNO_FLOATING_CHECK_WORKSPACE");
                if (PersonalizedCommand && !string.IsNullOrEmpty(workspace))
                {
                    // Replay a stored Release profile through the normal planning coroutine.
                    typeof(DevelopmentCourseController).GetField("workspaceSnapshot",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .SetValue(controller, System.IO.File.ReadAllText(workspace));
                    Debug.Log("FLOATING_REPLAY_WORKSPACE " + workspace);
                }
                deadline = now+580;
            }
            if (now > deadline || controller.CurrentPhase == DevelopmentCourseController.Phase.Error)
                throw new Exception($"Course {command}, phase {controller.CurrentPhase}, hold {replay?.Target}");
            if(controller.CurrentPhase == DevelopmentCourseController.Phase.Countdown ||
                controller.CurrentPhase == DevelopmentCourseController.Phase.Starting)
                throw new Exception("Demo entered countdown");
            var view = controller.courseView;
            if(controller.EntrySequence!=null && controller.EntrySequence.CurrentStage==DioramaEntrySequence.Stage.WaitingForTouch) {
                var point=view.ClimbRun.transform.InverseTransformPoint(controller.EntrySequence.TouchPoint);
                view.ClimbRun.SetSimulatedHands(Frame(point,now),default);
            }
            if (controller.CurrentPhase == DevelopmentCourseController.Phase.Playing)
            {
                environmentChecks ??= new FloatingEnvironmentChecks(view, command);
                environmentChecks.Verify();
                VerticalFloatingChecks.VerifyRun(view.ClimbRun);
                if(RopeArrivalChecks.Drive(view.ClimbRun,now)){previous=now;return;}
                if (replay == null)
                {
                    if (view.ClimbRun.Count != 13 || view.Backdrop.SummitHold == null ||
                        !view.Backdrop.IsVisible ||
                        (view.Backdrop.GetComponentInChildren<SummitEdgeView>() != null) != (command == 13))
                        throw new Exception("Unexpected demo geometry");
                    var mount = view.Backdrop.SummitHold;
                    var bounds = mount.GetComponent<OrientedHoldContact>().LocalBounds;
                    var top = view.Backdrop.transform.InverseTransformPoint(mount.transform.TransformPoint(bounds.max));
                    var front = view.Backdrop.transform.InverseTransformPoint(mount.FrontPoint(.5f));
                    if (top.y >= view.Backdrop.SummitHeight || front.z >= FloatingDemoCourse.Depth ||
                        Mathf.Abs(top.z - FloatingDemoCourse.Depth - view.cliffStyle.mountOverlap) > .001f)
                        throw new Exception("Summit hold must sit below the lip, with its back on the approach wall");
                    var prepared=view.ClimbRun.GetComponent<DemoRopeTraverse>();
                    if(prepared==null || prepared.DestinationOpacity!=0 || view.ClimbRun.Rope!=null)
                        throw new Exception("Hidden rope route must be ready before climbing");
                    foreach(var node in prepared.GetComponentsInChildren<Transform>(true))
                        if(node.name=="Two palm departure panels")throw new Exception("Removed checkpoint palm panels returned");
                    var layout=(FloatingDemoCourse)view.ClimbRun.Layout;
                    if(controller.RemainingSeconds!=180 || layout.HandFor(0)!=-1 || layout.HandFor(2)!=-1 ||
                        layout.HandFor(3)!=0 || layout.HandFor(4)!=1 || layout.HandFor(5)!=0 || layout.HandFor(6)!=1 ||
                        prepared.MainRun.Count != 30 || (!PersonalizedCommand && Mathf.Abs(prepared.MainRun.Layout.GoalHeight-(8.2f+2*FloatingDemoCourse.DefaultChallengeExtraRise))>.001f))
                        throw new Exception("Tutorial sequence or main course length mismatch");
                    if (PersonalizedCommand &&
                        (!(prepared.MainRun.Layout is FloatingDemoCourse personalized) ||
                         personalized.PersonalizedTransitions.Count == 0 || view.Amplification == null))
                        throw new Exception("Personalized route or shared amplification link missing");

                    var replayWorkspace = Environment.GetEnvironmentVariable("DYNO_FLOATING_CHECK_WORKSPACE");
                    if (PersonalizedCommand && !string.IsNullOrEmpty(replayWorkspace))
                    {
                        var expected = SuperVision.ReachData.ReachWorkspaceReader.Read(System.IO.File.ReadAllText(replayWorkspace));
                        var actual = ((FloatingDemoCourse)prepared.MainRun.Layout).ReachPlan;
                        float wantedRise = command == 1 ? PersonalizedExperiment.DemoChallengeExtraRise : .20f;
                        if (Mathf.Abs(actual.ChallengeExtraRise-wantedRise) > .00001f)
                            throw new Exception("Title/direct measurement rise selection mismatch");
                        Debug.Log($"CHALLENGE_INPUT_RISE_PASS command={command} extraRise={actual.ChallengeExtraRise:F2}");
                        if (actual.UsesExampleLayout || actual.Input.attemptID != expected.attemptID)
                            throw new Exception("Profile replay was replaced or not loaded");
                    }
                    if(ClipSource("Forest")==null || ClipSource("CottageCore")!=null)
                        throw new Exception("Course must start with forest only");
                    VerifyHandPresentation(view);
                    AuthoredRockChecks.Verify(view);
                    if (Environment.GetEnvironmentVariable("DYNO_CHECK_TUTORIAL_SKIP") == "1")
                    {
                        controller.Pause();
                        controller.HandleCommand(17);
                        var skipped = view.ClimbRun;
                        if (controller.CurrentPhase != DevelopmentCourseController.Phase.Playing ||
                            skipped.Rope?.Phase != DemoRopeTraverse.Stage.Rest || skipped.InTutorial ||
                            skipped.CanSkipToFirstCheckpoint)
                            throw new Exception("Tutorial skip did not resume at the first checkpoint");
                        Debug.Log("TUTORIAL_SKIP_CHECKPOINT_PASS");
                        Finish(0);
                        return;
                    }
                    var run = view.ClimbRun;
                    replay = new ClimbCourseReplay(run, hand => run.transform.InverseTransformPoint(
                        view.Backdrop.SummitHold.FrontPoint(hand == 0 ? .2f : .8f)), firstHold: 0);
                    previous = now;
                }
                if(ApproachRegression(view.ClimbRun,now)) {previous=now;return;}
                if(view.ClimbRun.Rope==null && view.ClimbRun.Motor.Height>.3f)
                {
                    if(Vector3.Distance(view.EnvironmentRoot.position,view.Backdrop.transform.parent.position)>.015f)
                        throw new Exception("Ground and stones separated during climb");
                    sawGroundDrop=true;
                }
                if (now > diagnostic)
                {
                    diagnostic = now+8;
                    var run = view.ClimbRun;
                    var summit = run.AvailableSummit;
                    Debug.Log($"DEMO_STEP t={replay.Target} height={run.Motor.Height} goal={run.Motor.Completed} summit={summit?.Phase} grips={summit?.Grips.Held(0)}/{summit?.Grips.Held(1)} hand={replay.HandPosition(0)} dist={summit?.Distance(0,replay.HandPosition(0))}");
                }
                if(view.ClimbRun.Summit!=null && !sawSummitTouch)
                    sawSummitTouch=TouchesShown(view.Backdrop.SummitHold);
                if(view.ClimbRun.Summit!=null && Mathf.Abs(view.ClimbRun.Summit.ChestHeight+.20f)>.001f)
                    throw new Exception("Demo ledge pull threshold");
                if((view.ClimbRun.InTutorial && replay.Target>=7 && jumps<3) || flying) ReplayTutorial(view,now);
                else if (view.ClimbRun.Rope == null) { if(!BrushRegression(view.ClimbRun,now)) replay.Tick((float)(now-previous),now); }
                else if(view.ClimbRun.Rope.Phase==DemoRopeTraverse.Stage.Main)
                {
                    if(mainReplay==null && (view.ClimbRun.Rope.Progress!=1 ||
                        Vector3.Distance(view.ClimbRun.transform.InverseTransformPoint(view.ClimbRun.Rope.MainRun.transform.position),Vector3.up*(view.ClimbRun.Rope.Length-view.ClimbRun.Rope.Ascent))>.002f))
                        throw new Exception("Rope end must align the main holds without an automatic landing move");
                    var lower=view.ClimbRun.Rope.MainRun;
                    if(lower.Rope==null)
                    {
                        if(mainReplay==null) VerifyVisibleBars(lower);
                        mainReplay ??= IslandReplay(lower,0);
                        if(!mainJump && mainReplay.Target>=5)
                        {
                            var cross=lower.GetComponent<CrossHoldJumps>().ActiveAction;
                            if(mainStroke>0 && lower.Motor.Height-mainLaunchHeight>.90f)
                            {
                                mainJump=true; mainReplay=IslandReplay(lower,8);
                                Debug.Log("MAIN_ISLAND_FULL_JUMP_PASS");
                            }
                            else
                            {
                                if(cross==null && mainStroke>0) {
                                    if(++mainRetries>3)throw new Exception("Cross jump repeatedly cancelled");
                                    mainStroke=0;
                                }
                                if(mainStroke==0)mainLaunchHeight=lower.Motor.Height;
                                if((cross?.ChargeSeconds ?? 0)>=SummitTopOut.FullCharge || mainStroke>0)
                                    mainStroke=Mathf.Min(.23f,mainStroke+(float)(now-previous)*.80f);
                                var bar=lower.Holds[5].GetComponent<OrientedHoldContact>().Surface;
                                var l=Frame(lower.transform.InverseTransformPoint(bar.FrontPoint(.2f)),now);
                                var r=Frame(lower.transform.InverseTransformPoint(bar.FrontPoint(.8f)),now);
                                l.contact.y-=mainStroke;r.contact.y-=mainStroke;
                                float reference=cross?.ChargeReferenceHeight ?? lower.transform.InverseTransformPoint(Camera.main.transform.position).y-lower.estimatedShoulderDrop;
                                l.wrist.y=r.wrist.y=reference+.04f-mainStroke;
                                lower.SetSimulatedHands(l,r);
                            }
                        }
                        else mainReplay.Tick((float)(now-previous),now);
                    }
                    else if(lower.Rope.Phase==DemoRopeTraverse.Stage.Main)
                    {
                        if(upperReplay==null) VerifyVisibleBars(lower.Rope.MainRun);
                        upperReplay ??= IslandReplay(lower.Rope.MainRun,0);
                        upperReplay.Tick((float)(now-previous),now);
                    }
                    else
                    {
                        if(!secondRest){ secondRest=true; if(!lower.Rope.ShowCheckpointFlag) throw new Exception("Missing checkpoint flag at island landing"); restAt=now; frozenTime=controller.RemainingSeconds; testedKnot=-1; }
                        if(lower.Rope.Phase==DemoRopeTraverse.Stage.ApproachStone)
                        {
                            if(Quaternion.Angle(lower.transform.rotation,view.ClimbRun.transform.rotation)>.1f)
                                throw new Exception("Main route must face the initial heading");
                            if(now-restAt<.6)
                            {
                                if(!lower.Rope.Resting || Mathf.Abs(frozenTime-controller.RemainingSeconds)>.01f)
                                    throw new Exception("Timer must stay paused until the first stone grip");
                                return;
                            }
                            if(!restoredIsland && lower.Rope.StoneRun.Motor.Height>.1f)
                            {
                                controller.Pause();controller.HandleCommand(14);
                                if(!lower.Rope.Resting || lower.Rope.StoneRun.Motor.Height!=0 ||
                                    lower.Rope.StoneRun.MovingRoot.localPosition!=Vector3.zero)
                                    throw new Exception("Flagged island checkpoint failed to restore");
                                restoredIsland=true;stoneReplay=null;
                                // Returning now enters a new diorama rest after active climbing.
                                // Freeze the current timer, not the previous rest's value.
                                restAt=now;frozenTime=controller.RemainingSeconds;
                                previous=now;
                                return;
                            }
                            stoneReplay ??= new ClimbCourseReplay(lower.Rope.StoneRun,firstHold:0);
                            stoneReplay.Tick((float)(now-previous),now);
                        }
                        else ReplayTraverse(lower,now);
                    }
                }
                else ReplayTraverse(view.ClimbRun, now);
                previous = now;
            }
            if (controller.CurrentPhase != DevelopmentCourseController.Phase.Results) return;
            if (!view.ClimbRun.IsCompleted || view.ClimbRun.Summit?.Completed != true || !mainJump || !secondRest || !restoredIsland || !sawCheckpointTouch || stoneReplay?.Acquired!=3 || upperReplay?.Acquired != 34 || jumps!=3 || !sawSettle || !sawTutorialTouch || !sawSummitTouch || !heardRamp || !heardFull || !returned || !returnedSky || !sawFade || !sawGroundDrop || view.ClimbRun.Rope?.Phase != DemoRopeTraverse.Stage.Finished || controller.RemainingSeconds>=ropeStartTime)
                throw new Exception($"Incomplete replay: main holds {mainReplay?.Acquired}, jumps {jumps}, rope {view.ClimbRun.Rope?.Phase}, remaining {controller.RemainingSeconds}");
            Debug.Log($"FLOATING_DEMO_LANDED mode={command} height={view.ClimbRun.Motor.Height}");
            environmentChecks.Complete();
            RopeArrivalChecks.Complete();
            Debug.Log($"VERTICAL_MOTION_REPLAY_PASS samples={VerticalFloatingChecks.MotionSamples} purpleGripSamples={VerticalFloatingChecks.PurpleGripSamples}");
            if (command == 12)
            {
                command = 15; approachPhase=0;approachAt=0;brushPassed=false;brushPhase=0;brushAt=0; jumps=0; sawSettle=false; sawTutorialTouch=false; sawSummitTouch=false; stroke=0; flying=false;
                environmentChecks = null;
                Camera.main.transform.SetPositionAndRotation(new Vector3(1, 1.4f, -2), Quaternion.Euler(0, 67, 0));
                replay = null; mainReplay=null; upperReplay=null; stoneReplay=null; mainJump=false; mainStroke=0; mainRetries=0; secondRest=false; restoredIsland=false; sawCheckpointTouch=false; restAt=0; testedKnot=-1; returned=false; returnedSky=false; heardRamp=false; heardFull=false; sawFade=false; sawGroundDrop=false;
                controller.HandleCommand(command);
                deadline = now+580;
            }
            else Finish(0);
        }
        catch (Exception e) { Debug.LogException(e); Finish(1); }
    }
    static ClimbHandFrame Frame(Vector3 point,double now) => new ClimbHandFrame {
        tracked=true, sourceTime=now, wrist=point, contact=point,measurementPalm=point,measurementPalmKnown=true
    };
    static bool TouchesShown(WideHoldSurface surface)
    {
        var dust=surface.GetComponentInChildren<ParticleSystem>();
        if(dust==null || dust.particleCount==0) return false;
        var body=surface.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        return body.GetVector("_LeftTouch").w>=0 && body.GetVector("_RightTouch").w>=0;
    }
    static void ReplayTutorial(PlaceholderCourseView view,double now)
    {
        var run=view.ClimbRun;
        var action=run.Tutorial;
        if(!sawTutorialTouch) sawTutorialTouch=TouchesShown(view.Backdrop.TutorialHold);
        if(action.Phase==SummitTopOut.Stage.Jumping)
        {
            if(!flying)
            {
                float expected=jumps==2?1f:.3f;
                if(Mathf.Abs(action.JumpHeight-expected)>.001f) throw new Exception("Wrong jump tier "+jumps);
                launchPull=run.Motor.Height+action.Pull; peak=0; flying=true;
            }
            float rise=run.Motor.Height-action.Offset.y-launchPull;
            peak=Mathf.Max(peak,rise);
            if(jumps==2 && peak>1.07f && peak-rise>.065f) sawSettle=true;
        }
        else if(flying)
        {
            if(jumps==2 && Mathf.Abs(run.Motor.Height-launchPull-1f)>.003f) throw new Exception("Full jump did not advance route height");
            if(peak < (jumps==2?.97f:.29f)) throw new Exception("Jump peak not reached");
            if(jumps<2 && Mathf.Abs(run.Motor.Height-action.Offset.y-launchPull)>.001f) throw new Exception("Weak jump did not return");
            jumps++;
            if(jumps==3) replay=new ClimbCourseReplay(run,h => run.transform.InverseTransformPoint(view.Backdrop.SummitHold.FrontPoint(h==0?.2f:.8f)),firstHold:10);
            flying=false; stroke=0;
            Debug.Log("TUTORIAL_JUMP_PASS attempt="+jumps+" peak="+peak);
        }
        if(!flying && jumps<3 && action.ChargeSeconds >= (jumps==0?.48f:jumps==1?1.02f:1.45f))
            stroke+=Mathf.Min((float)(now-previous),.04f)*.75f;
        var hold=view.Backdrop.TutorialHold;
        var left=Frame(run.transform.InverseTransformPoint(hold.FrontPoint(.24f)),now);
        var right=Frame(run.transform.InverseTransformPoint(hold.FrontPoint(.76f)),now);
        // Begin above the same shoulder reference used by the charged pull.
        stroke=Mathf.Min(.18f,stroke);
        left.contact.y-=stroke; right.contact.y-=Mathf.Max(0,stroke-.04f);
        left.wrist.y=action.ChargeReferenceHeight+.04f-stroke;
        right.wrist.y=action.ChargeReferenceHeight+.04f-Mathf.Max(0,stroke-.04f);
        run.SetSimulatedHands(left,right);
    }
    static void VerifyVisibleBars(ExperimentalClimbRun run)
    {
        foreach(var bar in new[]{run.Wall.TutorialHold,run.Wall.SummitHold})
        {
            if(bar==null)continue;
            var renderers=bar.GetComponentsInChildren<MeshRenderer>();
            if(renderers.Length==0) throw new Exception("Missing long hold mesh on the active course");
            foreach(var r in renderers)
                foreach(var mat in r.sharedMaterials)
                    if(!r.enabled || r.forceRenderingOff || mat.GetFloat("_Opacity")<.99f)
                        throw new Exception("Long hold has contact but is invisible");
        }
        Debug.Log("VISIBLE_STAGE_BARS "+run.Layout.GoalHeight);
    }
    static ClimbCourseReplay IslandReplay(ExperimentalClimbRun run,int first) =>
        new ClimbCourseReplay(run,h=>run.transform.InverseTransformPoint(run.Wall.SummitHold.FrontPoint(h==0?.2f:.8f)),first);
    static void ReplayTraverse(ExperimentalClimbRun run,double now)
    {
        var rope=run.Rope;
        ClimbHandFrame left=default,right=default;
        if(rope.Resting)
        {
            if(rope.Phase==DemoRopeTraverse.Stage.Rest && rope.DestinationOpacity!=0) throw new Exception("Premature reveal");
            if(rope.DestinationOpacity>.05f && rope.DestinationOpacity<.95f) sawFade=true;
            if(restAt==0) { restAt=now; frozenTime=controller.RemainingSeconds; }
            bool timerStarted = rope == controller.courseView.ClimbRun.Rope && rope.CheckpointDiorama?.Accepted == true;
            if (!timerStarted && Mathf.Abs(controller.RemainingSeconds-frozenTime) > .005f)
                throw new Exception("Checkpoint timer changed while waiting for touch");
            if (timerStarted && rope.Phase == DemoRopeTraverse.Stage.Approach && controller.RemainingSeconds >= frozenTime)
                throw new Exception("Timer did not start before the next arena reveal");
            var sequence=rope.CheckpointDiorama;
            if(sequence!=null && sequence.Phase==CheckpointDioramaTouch.Stage.WaitingForTouch)
            {
                // First show a fresh hand outside the model, then touch it with one hand only.
                var point=run.transform.InverseTransformPoint(sequence.TouchPoint);
                if(checkpointReadyID!=sequence.GetInstanceID()) { checkpointReadyID=sequence.GetInstanceID(); checkpointReadyAt=now; }
                if(now-checkpointReadyAt<.35) left=Frame(point+Vector3.up*.30f,now);
                else { left=Frame(point,now); sawCheckpointTouch=true; }
            }
            ropeStartTime=controller.RemainingSeconds;
        }
        else if(rope.Phase==DemoRopeTraverse.Stage.Climb)
        {
            var music=ClipSource("CottageCore");
            bool skyRope=rope==controller.courseView.ClimbRun.SkyTransitionRope;
            if(skyRope && (music==null || !music.isPlaying || Mathf.Abs(music.volume-.42f)>.001f))
                throw new Exception("First-rope music did not continue through second rope");
            if(!skyRope && rope.Ascent > .05f && rope.Ascent < .7f && music!=null && music.volume>0 && music.volume<.42f)
                heardRamp=true;
            if(skyRope && rope.Ascent>.05f && music!=null && Mathf.Abs(music.volume-.42f)<.001f) heardFull=true;
            if(!sawFade || rope.DestinationOpacity!=1) throw new Exception("Rope climb before fade completed");
            if(rope.Climbed==1 && (skyRope ? !returnedSky : !returned))
            {
                controller.Pause();
                controller.HandleCommand(14);
                if(rope.Phase!=DemoRopeTraverse.Stage.Climb || rope.Climbed!=0) throw new Exception("Checkpoint restore");
                if(skyRope)returnedSky=true;else returned=true;
                restAt=0; testedKnot=-1; return;
            }
            if(testedKnot!=rope.Climbed) {testedKnot=rope.Climbed; pullAt=now;}
            double age=now-pullAt;
            if(rope.Climbed==2 && age<.48)
            {
                var away=Frame(Vector3.back*.3f,now);
                run.SetSimulatedHands(away,away);
                return;
            }
            if(rope.Climbed==2 && rope.LastHand>=0) throw new Exception("Release did not reset hand order");
            int hand=(rope.Climbed+(rope.Climbed>=2 ? 1 : 0))%2;
            // Keep the previous hand on the next grip first. It must earn no rise.
            bool wrong=rope.LastHand>=0 && age<.30;
            if(wrong) hand=rope.LastHand;
            float startDelay=rope.LastHand<0?0:.30f;
            float travel=Mathf.Max(0,(float)age-(rope.Climbed==2 ? .48f : wrong ? 0 : startDelay))*.25f;
            var heading=Vector3.forward;
            var point=heading*.4f+Vector3.up*(.02f-travel);
            if(Vector3.Distance(Vector3.ProjectOnPlane(rope.ActiveKnot,Vector3.up),heading*.4f)>.007f)
                throw new Exception("Rope must be reachable straight ahead");
            if(hand==0) left=Frame(point,now); else right=Frame(point,now);
            if(wrong && Mathf.Abs(rope.ActiveKnot.y-.02f)>.005f) throw new Exception("Same hand earned rise");
        }
        run.SetSimulatedHands(left,right);
    }

    static void VerifyHandPresentation(PlaceholderCourseView view)
    {
        var partial = new GlovePose();
        partial.Reset(true,Time.realtimeSinceStartupAsDouble);
        partial.SetJoint(XRHandJointID.Wrist.ToIndex(),Pose.identity);
        partial.SetJoint(XRHandJointID.MiddleDistal.ToIndex(),new Pose(Vector3.forward*.1f,Quaternion.identity));
        for (int h = 0; h < 2; h++) view.Gloves.SubmitSimulatedPose(h,partial);
        if (!view.Gloves.IsVisible(0) || !view.Gloves.IsVisible(1))
            throw new Exception("Fresh touch anchors must show both gloves even with missing finger joints");
        partial.Reset(false,Time.realtimeSinceStartupAsDouble);
        view.Gloves.SubmitSimulatedPose(0,partial);
        if (view.Gloves.IsVisible(0) || !view.Gloves.IsVisible(1))
            throw new Exception("Losing one hand must hide only its own glove");
        Debug.Log("DEMO_HAND_VISIBILITY_PASS " + view.Demo);
    }
    static void Finish(int code)
    {
        SessionState.EraseBool(Key);
        EditorApplication.update -= Tick;
        EditorApplication.Exit(code);
    }
}
