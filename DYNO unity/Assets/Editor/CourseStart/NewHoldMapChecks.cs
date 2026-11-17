using System;
using System.Linq;
using SuperVision.Climbing;
using SuperVision.ExperimentalClimb;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NewHoldMapChecks
{
    const string Key = "NewHoldMapChecks";
    static ExperimentalClimbRun run;
    static ExperimentalClimbRun[] extraRuns;
    static int phase, cross, previousFrame = -1;
    static double deadline;
    static NewHoldMapChecks() { if (SessionState.GetBool(Key,false)) Attach(); }
    static void Attach() { deadline=EditorApplication.timeSinceStartup+100; EditorApplication.update+=Tick; }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var camera=new GameObject("Camera").AddComponent<Camera>();
        camera.tag="MainCamera";
        camera.gameObject.AddComponent<AudioListener>();
        SessionState.SetBool(Key,true);
        Attach();
        EditorApplication.isPlaying=true;
    }
    static ClimbHandFrame Frame(Vector3 point, double now, float drop=0) => new ClimbHandFrame {
        tracked=true, wristKnown=true, wrist=point-Vector3.up*drop,
        contact=point-Vector3.up*drop, sourceTime=now
    };
    static void Check(bool ok,string why) { if (!ok) throw new Exception(why); }
    static ExperimentalClimbRun BuildStage(FloatingDemoCourse layout)
    {
        var root = new GameObject("Additional stage sizing check");
        root.transform.rotation = Quaternion.Euler(0,37,0);
        var moving = new GameObject("Moving rock").transform;
        moving.SetParent(root.transform,false);
        var stage = root.AddComponent<ExperimentalClimbRun>();
        stage.Initialize(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab"),moving,layout);
        return stage;
    }

    static void CheckVideoHandAssignments()
    {
        foreach (var entry in new[] {
            (Stage:extraRuns[0], Index:8, Hand:1), (Stage:extraRuns[0], Index:9, Hand:0),
            (Stage:extraRuns[0], Index:10, Hand:1), (Stage:run, Index:12, Hand:1),
            (Stage:extraRuns[1], Index:15, Hand:0), (Stage:extraRuns[1], Index:27, Hand:1)
        }) {
            var hold=entry.Stage.Holds[entry.Index];
            Check(hold.RequiredHand==(entry.Hand==0 ? HoldHand.Left : HoldHand.Right),"Video hold hand assignment");
            Check(entry.Stage.AcceptsHand(entry.Index,entry.Hand) && !entry.Stage.AcceptsHand(entry.Index,1-entry.Hand),"Opposite hand must not grab video hold");
            var accent=(Color?)typeof(HoldFeedbackController).GetField("courseAccent",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(hold.GetComponent<HoldFeedbackController>());
            Check(accent.HasValue && accent.Value==FloatingDemoCourse.HoldColor(entry.Hand),"Video hold color must match accepted hand");
        }
        foreach(var stage in new[]{run,extraRuns[0],extraRuns[1]})
            Check(stage.Holds[0].RequiredHand==HoldHand.Either,"First hold stays unrestricted");
        var departure=new FloatingDemoCourse(mainCourse:true,approachStone:true);
        for(int i=0;i<departure.Count;i++) {
            float expected=.085f*Mathf.Sin(i*1.81f)+(i==2 ? FloatingDemoCourse.DepartureGripOffset.x : 0);
            Check(Mathf.Abs(departure[i].position.x-expected)<.00001f,"Departure stone coordinates stay unchanged");
        }
        RopeTwoStepEditorChecks.Run();
        Debug.Log("VIDEO_HOLD_HANDS_PASS six colors/restrictions, opposite-hand rejection, first holds unchanged");
    }

    static void CheckRockExposure(ExperimentalClimbRun run)
    {
        var route=(FloatingDemoCourse)run.Layout;
        var mesh=route.BuildIslands(route[route.Count-1].position.y+.33f);
        var rock=new GameObject("Rock visibility probe").AddComponent<MeshCollider>();
        rock.transform.SetParent(run.MovingRoot,false);
        rock.sharedMesh=mesh;
        float smallest=float.PositiveInfinity;
        try
        {
            foreach (var hold in run.Holds)
            {
                if (!hold.UsesAuthoredVariant) continue;
                var dimensions = Vector3.Scale(hold.GetComponent<OrientedHoldContact>().LocalBounds.size,hold.transform.lossyScale);
                float actualSize = Mathf.Max(dimensions.x,Mathf.Max(dimensions.y,dimensions.z));
                Check(Mathf.Abs(actualSize-(hold.IsCrossHold ? ExperimentalClimbRun.CrossHoldSize : ExperimentalClimbRun.NewBasicHoldSize))<.001f,"Size must be independent of course heading");
                if (hold.IsCrossHold) continue;
                var contact=hold.GetComponent<OrientedHoldContact>();
                float depth=contact.LocalBounds.size.z*Mathf.Abs(hold.transform.lossyScale.z);
                Check(depth>=.034f,"Minimum new hold depth");
                var p=contact.LocalBounds.center;
                p.z=contact.LocalBounds.min.z;
                var world=contact.transform.TransformPoint(p);
                if (!rock.Raycast(new Ray(world-run.transform.forward,run.transform.forward),out var hit,2))
                    throw new Exception("No supporting rock for "+hold.HoldId);
                float exposed=Vector3.Dot(hit.point-world,run.transform.forward);
                Check(exposed>.012f,"Buried new hold "+hold.HoldId+" clearance="+exposed);
                smallest=Mathf.Min(smallest,exposed);
            }
            Debug.Log("NEW_BASIC_EXPOSURE_PASS minimumVisibleDepth="+smallest);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rock.gameObject);
            UnityEngine.Object.DestroyImmediate(mesh);
        }
    }

    static void CheckLimitedJump(Vector3 point,float limit,bool full)
    {
        var settings=new ClimbPrototypeSettings();
        var action=new SummitTopOut(point,point+Vector3.right*.001f,Vector3.zero,settings,new PrototypeGripProvider(settings));
        action.SurfaceDistance=p=>Vector3.Distance(p,point);
        action.JumpEnabled=true;action.JumpOnly=true;action.LaunchPastHolds=true;
        action.MaximumJumpHeight=limit;action.HeadHeight=point.y+.15f;
        float peak=0;bool jumped=false;
        int charge=full?120:35;
        for(int n=0;n<charge+120;n++) {
            double time=100+n*.02;
            float drop=n<charge?0:Mathf.Min((n-charge)*.016f,.24f);
            var hand=Frame(point,time,drop);
            action.Step(hand,hand,time,.02f);
            peak=Mathf.Max(peak,-action.Offset.y);
            jumped|=action.Phase==SummitTopOut.Stage.Jumping;
        }
        Check(jumped,"Limited/weak jump was not triggered");
        if(full) {
            Check(Mathf.Abs(action.Offset.y+limit)<.001f,"Capped full jump must keep progress");
            Check(peak<=limit+SummitTopOut.JumpOvershoot+.001f,"Capped apex crossed ceiling");
        } else {
            Check(Mathf.Abs(action.Offset.y)<.001f,"Weak jump must return to origin");
            Check(peak<=limit+.001f,"Weak apex crossed ceiling");
        }
        Debug.Log("CROSS_LIMITED_JUMP_PASS full="+full+" peak="+peak+" final="+action.Offset.y);
    }

    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup>deadline) throw new Exception("Map hold test timeout phase "+phase);
            if (!EditorApplication.isPlaying || Time.frameCount == previousFrame) return;
            previousFrame = Time.frameCount;
            double now=Time.realtimeSinceStartupAsDouble;
            if (run==null)
            {
                var root=new GameObject("Map test");
                var moving=new GameObject("Moving").transform;
                moving.SetParent(root.transform,false);
                run=root.AddComponent<ExperimentalClimbRun>();
                run.Initialize(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab"),moving,new FloatingDemoCourse(mainCourse:true));
                extraRuns = new[] {
                    BuildStage(new FloatingDemoCourse()),
                    BuildStage(new FloatingDemoCourse(mainCourse:true,finalIsland:true))
                };
                return;
            }
            if (!run.VisualsFitted || extraRuns.Any(stage => !stage.VisualsFitted)) return;
            if (phase==0)
            {
                CheckVideoHandAssignments();
                var names=run.Holds.SelectMany(h=>h.GetComponentsInChildren<HoldModelVariant>()).Select(v=>v.name).Distinct().ToArray();
                Debug.Log("MAP_NEW_MODELS "+string.Join(",",names));
                Check(names.Any(n=>n!="Hold06_Cross"),"New basic models must appear in real map");
                cross=run.Holds.FindIndex(h=>h.IsCrossHold);
                Check(cross>=0,"Occasional cross must appear");
                Check(FloatingDemoCourse.HoldColor(-1)==new Color32(145,133,116,255),"Darker beige basic holds");
                run.SetPaused(false);
                phase=1;
            }
            run.SetPaused(true);
            var hold=run.Holds[cross];
            var contact=hold.GetComponent<OrientedHoldContact>();
            var point=run.transform.InverseTransformPoint(contact.Surface.FrontPoint(.5f));
            var corner = contact.LocalBounds.max;
            corner.z = contact.LocalBounds.min.z;
            float emptyCorner = contact.Distance(contact.transform.TransformPoint(corner));
            Check(emptyCorner > ExperimentalClimbRun.CrossContactPadding,"Cross empty corner must not be grabbable");
            float crossWidth = contact.LocalBounds.size.x * Mathf.Abs(hold.transform.lossyScale.x);
            Check(crossWidth < .39f,"Cross width reduced");
            Debug.Log("CROSS_MESH_BOUNDS_PASS width="+crossWidth+" emptyCorner="+emptyCorner);
            var toleranceSettings = new ClimbPrototypeSettings();
            var grip = new PrototypeGripProvider(toleranceSettings);
            var stable = new ClimbMotion { valid=true };
            grip.Step(0,Frame(point,5),stable,run);
            Check(grip.Held(0)==cross,"Visible cross surface must acquire");
            grip.Step(0,Frame(point-run.transform.InverseTransformDirection(hold.transform.forward)*.02f,5.02),stable,run);
            Check(grip.Held(0)==cross,"Small contact jitter retains cross");
            grip.Step(0,Frame(point-run.transform.InverseTransformDirection(hold.transform.forward)*.045f,5.04),stable,run);
            Check(grip.Held(0)!=cross,"Cross must release after 4.5cm separation");
            grip = new PrototypeGripProvider(toleranceSettings);
            grip.Step(0,Frame(point-run.transform.InverseTransformDirection(hold.transform.forward)*.015f,6),stable,run);
            Check(grip.Held(0)!=cross,"Cross must not acquire from 1.5cm outside");
            Debug.Log("CROSS_CONTACT_TOLERANCE_PASS surface acquire / 2cm retain / 4.5cm release / 1.5cm outside rejection");
            var tip=contact.Surface.FrontPoint(1);
            Check(contact.Distance(tip+hold.transform.right*.017f)<=ExperimentalClimbRun.CrossContactPadding,"Cross horizontal tip assistance");
            Check(contact.Distance(tip+hold.transform.right*.030f)>ExperimentalClimbRun.CrossContactPadding,"Horizontal extension must remain bounded");
            Debug.Log("CROSS_HORIZONTAL_ASSIST_PASS 1.7cm accepted / 3cm rejected");
            CheckRockExposure(run);
            foreach (var stage in extraRuns) CheckRockExposure(stage);
            for (int n=0;n<60;n++)
            {
                double time=10+n*.02;
                var hand=Frame(point,time,Mathf.Max(0,n-10)*.002f);
                run.Motor.Step(hand,default,time);
                run.MovingRoot.localPosition=Vector3.down*run.Motor.Height;
            }
            Check(run.Motor.Height>.03f,"Single hand cross climbing height="+run.Motor.Height);
            Debug.Log("CROSS_SINGLE_HAND_PASS height="+run.Motor.Height);
            run.Motor.ResumeFromLauncher(0);
            run.MovingRoot.localPosition=Vector3.zero;
            var jumps=run.GetComponent<CrossHoldJumps>();
            for (int n=0;n<220;n++)
            {
                double time=20+n*.02;
                float drop=n<120 ? 0 : Mathf.Min((n-120)*.016f,.24f);
                var hand=Frame(point,time,drop);
                jumps.Step(hand,hand,time,point.y+.15f,.02f);
            }
            Check(run.Motor.Height>.8f,"Two hands charge and jump must advance motor height="+run.Motor.Height);
            Check(run.Summit==null,"Cross cannot start summit top-out");
            Debug.Log("CROSS_TWO_HAND_JUMP_PASS height="+run.Motor.Height);
            Check(run.MovingRoot.localPosition.z==0,"No forward ledge landing");
            // Reset the real run's hand history while a cross is fully charged.
            var resetPoint=run.transform.InverseTransformPoint(contact.Surface.FrontPoint(.5f));
            for(int n=0;n<110;n++) {
                double time=30+n*.02;
                var hand=Frame(resetPoint,time);
                jumps.Step(hand,hand,time,resetPoint.y+.15f,.02f);
            }
            Check(jumps.ActiveAction!=null && jumps.ActiveAction.GaugeVisible,
                "Cross must charge before testing input reset");
            float beforeReset=run.Motor.Height;
            run.ResetTrackedHands();
            Check(jumps.ActiveAction==null,"Input reset must discard cross charge and stroke history");
            Check(Mathf.Abs(run.Motor.Height-beforeReset)<.001f,"Input reset must preserve earned height");
            Debug.Log("CROSS_INPUT_RESET_PASS");
            CheckLimitedJump(point,.22f,true);
            CheckLimitedJump(point,.22f,false);
            SessionState.EraseBool(Key);
            Debug.Log("NEW_HOLD_MAP_ALL_PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); SessionState.EraseBool(Key); EditorApplication.Exit(1); }
    }
}
